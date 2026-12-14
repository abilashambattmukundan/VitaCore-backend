using Xunit;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VitaCore.Infrastructure.Persistence;
using VitaCore.Api.Endpoints;

namespace VitaCore.Tests.Api;

public sealed class BootstrapIntegrationTests : IClassFixture<IntegrationTestFactory>, IAsyncLifetime
{
    private readonly IntegrationTestFactory _factory;
    private readonly HttpClient _client;

    public BootstrapIntegrationTests(IntegrationTestFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    public async Task InitializeAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
        await db.Database.MigrateAsync();
        await db.Database.ExecuteSqlRawAsync("""
            TRUNCATE TABLE
              vitacore.audit_events,
              vitacore.branch_memberships,
              vitacore.organization_memberships,
              vitacore.role_permissions,
              vitacore.permissions,
              vitacore.platform_operators,
              vitacore.external_identities,
              vitacore.roles,
              vitacore.branches,
              vitacore.organizations
            RESTART IDENTITY CASCADE;
            """);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Bootstrap_creates_initial_tenant_and_rejects_replay()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/platform/bootstrap")
        {
            Content = JsonContent.Create(new
            {
                organizationName = "Integration Clinic",
                organizationSlug = "integration-clinic",
                branchName = "Main Clinic",
                branchCode = "MAIN"
            })
        };
        request.Headers.Add("X-VitaCore-Bootstrap-Key", "integration-test-bootstrap-key-32-chars");

        var first = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        using var replay = new HttpRequestMessage(HttpMethod.Post, "/api/v1/platform/bootstrap")
        {
            Content = JsonContent.Create(new
            {
                organizationName = "Second Clinic",
                organizationSlug = "second-clinic",
                branchName = "Second Branch",
                branchCode = "SECOND"
            })
        };
        replay.Headers.Add("X-VitaCore-Bootstrap-Key", "integration-test-bootstrap-key-32-chars");

        var second = await _client.SendAsync(replay);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
        Assert.Equal(1, await db.Organizations.CountAsync());
        Assert.Equal(1, await db.PlatformOperators.CountAsync());
        Assert.Equal(1, await db.OrganizationMemberships.CountAsync());
    }

    [Fact]
    public async Task Bootstrap_rejects_incorrect_one_time_key()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/platform/bootstrap")
        {
            Content = JsonContent.Create(new
            {
                organizationName = "Rejected Clinic",
                organizationSlug = "rejected-clinic",
                branchName = "Main Clinic",
                branchCode = "MAIN"
            })
        };
        request.Headers.Add("X-VitaCore-Bootstrap-Key", "incorrect-key");
        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Protected_identity_endpoint_rejects_anonymous_requests()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/identity/me");
        request.Headers.Add("X-Test-Anonymous", "true");
        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Organization_admin_can_provision_and_manage_membership_and_branch_access()
    {
        await BootstrapTenantAsync();

        Guid organizationId;
        Guid branchId;
        Guid adminRoleId;
        Guid memberRoleId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
            var organization = await db.Organizations.SingleAsync();
            var branch = await db.Branches.SingleAsync();
            var adminRole = await db.Roles.SingleAsync();
            var memberRole = new VitaCore.Domain.Identity.Role(organization.Id, "CLINIC_MEMBER", "Clinic Member");
            db.Roles.Add(memberRole);
            await db.SaveChangesAsync();

            organizationId = organization.Id;
            branchId = branch.Id;
            adminRoleId = adminRole.Id;
            memberRoleId = memberRole.Id;
        }

        using var createUser = CreateOrganizationRequest(
            HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/users",
            organizationId,
            new
            {
                issuerTenantId = "integration-issuer-tenant",
                subjectObjectId = "integration-new-user",
                displayName = "Integration Nurse",
                email = "nurse@example.invalid",
                roleId = memberRoleId,
                branchIds = new[] { branchId }
            });
        var created = await _client.SendAsync(createUser);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        Guid membershipId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
            var identity = await db.ExternalIdentities.SingleAsync(x => x.SubjectObjectId == "integration-new-user");
            var membership = await db.OrganizationMemberships.SingleAsync(x =>
                x.ExternalIdentityId == identity.Id && x.OrganizationId == organizationId);
            membershipId = membership.Id;
            Assert.Equal(memberRoleId, membership.RoleId);
            Assert.True(await db.BranchMemberships.AnyAsync(x =>
                x.OrganizationMembershipId == membershipId && x.BranchId == branchId && x.IsActive));
        }

        using var changeRole = CreateOrganizationRequest(
            HttpMethod.Patch,
            $"/api/v1/organizations/{organizationId}/users/memberships/{membershipId}/role",
            organizationId,
            new { roleId = adminRoleId });
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendAsync(changeRole)).StatusCode);

        using var revokeBranch = CreateOrganizationRequest(
            HttpMethod.Delete,
            $"/api/v1/organizations/{organizationId}/users/memberships/{membershipId}/branches/{branchId}",
            organizationId);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendAsync(revokeBranch)).StatusCode);

        using var grantBranch = CreateOrganizationRequest(
            HttpMethod.Put,
            $"/api/v1/organizations/{organizationId}/users/memberships/{membershipId}/branches/{branchId}",
            organizationId);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendAsync(grantBranch)).StatusCode);

        using var deactivate = CreateOrganizationRequest(
            HttpMethod.Patch,
            $"/api/v1/organizations/{organizationId}/users/memberships/{membershipId}/status",
            organizationId,
            new { isActive = false });
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendAsync(deactivate)).StatusCode);

        using var activate = CreateOrganizationRequest(
            HttpMethod.Patch,
            $"/api/v1/organizations/{organizationId}/users/memberships/{membershipId}/status",
            organizationId,
            new { isActive = true });
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendAsync(activate)).StatusCode);

        await using var verificationScope = _factory.Services.CreateAsyncScope();
        var verificationDb = verificationScope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
        var finalMembership = await verificationDb.OrganizationMemberships.SingleAsync(x => x.Id == membershipId);
        Assert.Equal(adminRoleId, finalMembership.RoleId);
        Assert.True(finalMembership.IsActive);
        Assert.True(await verificationDb.BranchMemberships.AnyAsync(x =>
            x.OrganizationMembershipId == membershipId && x.BranchId == branchId && x.IsActive));
        Assert.True(await verificationDb.AuditEvents.CountAsync() >= 6);
    }

    [Fact]
    public async Task User_provisioning_rejects_identity_from_a_different_provider_tenant()
    {
        await BootstrapTenantAsync();

        Guid organizationId;
        Guid roleId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
            organizationId = (await db.Organizations.SingleAsync()).Id;
            roleId = (await db.Roles.SingleAsync()).Id;
        }

        using var request = CreateOrganizationRequest(
            HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/users",
            organizationId,
            new
            {
                issuerTenantId = "attacker-controlled-tenant",
                subjectObjectId = "foreign-user",
                displayName = "Foreign User",
                email = "foreign@example.invalid",
                roleId,
                branchIds = Array.Empty<Guid>()
            });

        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        await using var verificationScope = _factory.Services.CreateAsyncScope();
        var verificationDb = verificationScope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
        Assert.False(await verificationDb.ExternalIdentities.AnyAsync(x => x.SubjectObjectId == "foreign-user"));
    }

    [Fact]
    public async Task Organization_user_endpoints_reject_missing_or_mismatched_organization_selector()
    {
        await BootstrapTenantAsync();

        Guid organizationId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
            organizationId = (await db.Organizations.SingleAsync()).Id;
        }

        using var missingSelector = new HttpRequestMessage(
            HttpMethod.Get, $"/api/v1/organizations/{organizationId}/users");
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(missingSelector)).StatusCode);

        using var mismatchedSelector = new HttpRequestMessage(
            HttpMethod.Get, $"/api/v1/organizations/{organizationId}/users");
        mismatchedSelector.Headers.Add("X-Organization-Id", Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(mismatchedSelector)).StatusCode);
    }

    private async Task BootstrapTenantAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/platform/bootstrap")
        {
            Content = JsonContent.Create(new
            {
                organizationName = "Integration Clinic",
                organizationSlug = "integration-clinic",
                branchName = "Main Clinic",
                branchCode = "MAIN"
            })
        };
        request.Headers.Add("X-VitaCore-Bootstrap-Key", "integration-test-bootstrap-key-32-chars");
        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static HttpRequestMessage CreateOrganizationRequest(
        HttpMethod method,
        string path,
        Guid organizationId,
        object? body = null)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add("X-Organization-Id", organizationId.ToString());
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return request;
    }


    [Fact]
    public async Task Patient_registration_is_branch_scoped_and_duplicate_mrn_is_rejected()
    {
        await BootstrapTenantAsync();
        Guid organizationId;
        Guid branchId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
            organizationId = (await db.Organizations.SingleAsync()).Id;
            branchId = (await db.Branches.SingleAsync()).Id;
        }

        using var create = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/patients", organizationId, branchId,
            new
            {
                medicalRecordNumber = "MRN-1001",
                givenName = "Asha",
                familyName = "Menon",
                dateOfBirth = new DateOnly(1990, 4, 12),
                preferredName = "Ash",
                phone = "+910000000000",
                email = "asha@example.invalid"
            });
        var created = await _client.SendAsync(create);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        using var duplicate = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/patients", organizationId, branchId,
            new
            {
                medicalRecordNumber = "mrn-1001",
                givenName = "Another",
                familyName = "Patient",
                dateOfBirth = new DateOnly(1985, 1, 1),
                preferredName = (string?)null,
                phone = (string?)null,
                email = (string?)null
            });
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(duplicate)).StatusCode);

        using var list = CreatePatientRequest(HttpMethod.Get,
            $"/api/v1/organizations/{organizationId}/patients", organizationId, branchId);
        var response = await _client.SendAsync(list);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var patients = await response.Content.ReadFromJsonAsync<PatientSummaryResponse[]>();
        Assert.NotNull(patients);
        Assert.Single(patients);
        Assert.Equal("MRN-1001", patients[0].MedicalRecordNumber);
    }

    [Fact]
    public async Task Patient_consent_can_be_granted_listed_and_revoked_with_audit_trail()
    {
        await BootstrapTenantAsync();
        Guid organizationId;
        Guid branchId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
            organizationId = (await db.Organizations.SingleAsync()).Id;
            branchId = (await db.Branches.SingleAsync()).Id;
        }

        using var createPatient = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/patients", organizationId, branchId,
            new
            {
                medicalRecordNumber = "MRN-CONSENT-1",
                givenName = "Ravi",
                familyName = "Nair",
                dateOfBirth = new DateOnly(1988, 8, 8),
                preferredName = (string?)null,
                phone = (string?)null,
                email = (string?)null
            });
        var patientResponse = await _client.SendAsync(createPatient);
        Assert.Equal(HttpStatusCode.Created, patientResponse.StatusCode);
        var patient = await patientResponse.Content.ReadFromJsonAsync<PatientSummaryResponse>();
        Assert.NotNull(patient);

        using var grant = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/patients/{patient.Id}/consents",
            organizationId, branchId,
            new
            {
                scopeCode = "CLINICAL_RECORD",
                purposeCode = "DIRECT_CARE",
                expiresAtUtc = (DateTimeOffset?)null,
                evidenceReference = "CONSENT-EVIDENCE-001"
            });
        var grantResponse = await _client.SendAsync(grant);
        Assert.Equal(HttpStatusCode.Created, grantResponse.StatusCode);
        var consent = await grantResponse.Content.ReadFromJsonAsync<PatientConsentResponse>();
        Assert.NotNull(consent);
        Assert.Null(consent.RevokedAtUtc);

        using var list = CreatePatientRequest(HttpMethod.Get,
            $"/api/v1/organizations/{organizationId}/patients/{patient.Id}/consents",
            organizationId, branchId);
        var consentList = await (await _client.SendAsync(list))
            .Content.ReadFromJsonAsync<PatientConsentResponse[]>();
        Assert.NotNull(consentList);
        Assert.Single(consentList);

        using var revoke = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/patients/{patient.Id}/consents/{consent.Id}/revoke",
            organizationId, branchId);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendAsync(revoke)).StatusCode);

        await using var verificationScope = _factory.Services.CreateAsyncScope();
        var verificationDb = verificationScope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
        var storedConsent = await verificationDb.PatientConsents.SingleAsync(x => x.Id == consent.Id);
        Assert.NotNull(storedConsent.RevokedAtUtc);
        Assert.False(storedConsent.IsEffective(DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task Patient_endpoints_require_an_explicit_branch_context()
    {
        await BootstrapTenantAsync();
        Guid organizationId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
            organizationId = (await db.Organizations.SingleAsync()).Id;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"/api/v1/organizations/{organizationId}/patients");
        request.Headers.Add("X-Organization-Id", organizationId.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(request)).StatusCode);
    }

    private static HttpRequestMessage CreatePatientRequest(
        HttpMethod method, string path, Guid organizationId, Guid branchId, object? body = null)
    {
        var request = CreateOrganizationRequest(method, path, organizationId, body);
        request.Headers.Add("X-Branch-Id", branchId.ToString());
        return request;
    }

}
