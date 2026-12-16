using Xunit;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Microsoft.Extensions.DependencyInjection;
using VitaCore.Infrastructure.Persistence;
using VitaCore.Api.Endpoints;
using VitaCore.Domain.Clinical;
using VitaCore.Domain.Accounting;
using VitaCore.Domain.Identity;
using VitaCore.Domain.Procurement;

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
              vitacore.clinical_medication_plans,
              vitacore.clinical_diagnoses,
              vitacore.clinical_notes,
              vitacore.clinical_observations,
              vitacore.clinical_encounters,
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
        var permissionCodes = await db.Permissions.Select(x => x.Code).ToListAsync();
        Assert.Contains("SUPPLIER_INVOICE.READ", permissionCodes);
        Assert.Contains("SUPPLIER_INVOICE.CAPTURE", permissionCodes);
        Assert.Contains("SUPPLIER_INVOICE.MATCH", permissionCodes);
        Assert.Contains("SUPPLIER_INVOICE.APPROVE", permissionCodes);
        Assert.Contains("SUPPLIER_INVOICE.JOURNAL_HANDOFF", permissionCodes);
        Assert.Contains("SUPPLIER_INVOICE.EXCEPTION_RESOLVE", permissionCodes);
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

    [Fact]
    public async Task Identity_me_returns_verified_identity_organization_permissions_and_branch_context()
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

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/identity/me");
        request.Headers.Add("X-Organization-Id", organizationId.ToString());
        request.Headers.Add("X-Branch-Id", branchId.ToString());
        var response = await _client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var payload = await System.Text.Json.JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var root = payload.RootElement;
        Assert.Equal("integration-issuer-tenant", root.GetProperty("issuerTenantId").GetString());
        Assert.Equal(organizationId, root.GetProperty("selectedOrganizationId").GetGuid());
        Assert.Equal(branchId, root.GetProperty("selectedBranchId").GetGuid());
        var organization = root.GetProperty("organizations").EnumerateArray().Single();
        Assert.Equal(organizationId, organization.GetProperty("organizationId").GetGuid());
        Assert.Contains("IDENTITY.USER_READ", organization.GetProperty("permissions").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(branchId, organization.GetProperty("branches").EnumerateArray().Single().GetProperty("branchId").GetGuid());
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

        using var search = CreatePatientRequest(HttpMethod.Get,
            $"/api/v1/organizations/{organizationId}/patients?search=asha", organizationId, branchId);
        var searched = await (await _client.SendAsync(search)).Content.ReadFromJsonAsync<PatientSummaryResponse[]>();
        Assert.NotNull(searched);
        Assert.Single(searched);
        Assert.Equal("MRN-1001", searched[0].MedicalRecordNumber);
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

        using var familyRequest = new HttpRequestMessage(HttpMethod.Get,
            $"/api/v1/organizations/{organizationId}/patient-families");
        familyRequest.Headers.Add("X-Organization-Id", organizationId.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(familyRequest)).StatusCode);
    }

    [Fact]
    public async Task Allergy_history_requires_explicit_review_and_rejects_negative_review_with_active_assertions()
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
            new { medicalRecordNumber = "MRN-ALLERGY-1", givenName = "Asha", familyName = "Menon",
                dateOfBirth = new DateOnly(1990, 4, 12), preferredName = (string?)null,
                phone = (string?)null, email = (string?)null });
        var patientResponse = await _client.SendAsync(createPatient);
        Assert.Equal(HttpStatusCode.Created, patientResponse.StatusCode);
        var patient = await patientResponse.Content.ReadFromJsonAsync<PatientSummaryResponse>();
        Assert.NotNull(patient);

        var patientPath = $"/api/v1/organizations/{organizationId}/patients/{patient.Id}";
        using var startFirstReview = CreatePatientRequest(HttpMethod.Post,
            patientPath + "/allergy-reconciliation", organizationId, branchId,
            new { sourceCode = "CLINICIAN_INTERVIEW", sourceReference = (string?)null, notes = (string?)null });
        var firstReviewResponse = await _client.SendAsync(startFirstReview);
        Assert.Equal(HttpStatusCode.Created, firstReviewResponse.StatusCode);
        var firstReview = await firstReviewResponse.Content.ReadFromJsonAsync<JsonElement>();
        var firstReviewId = firstReview.GetProperty("id").GetGuid();

        using var negativeDecision = CreatePatientRequest(HttpMethod.Post,
            patientPath + $"/allergy-reconciliation/{firstReviewId}/review", organizationId, branchId,
            new { decisionCode = "REVIEWED_NO_KNOWN_ALLERGIES" });
        var negativeResponse = await _client.SendAsync(negativeDecision);
        Assert.Equal(HttpStatusCode.OK, negativeResponse.StatusCode);
        var negativeResult = await negativeResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("REVIEWED_NO_KNOWN_ALLERGIES", negativeResult.GetProperty("statusCode").GetString());

        using var addAllergy = CreatePatientRequest(HttpMethod.Post, patientPath + "/allergies",
            organizationId, branchId, new { substanceDisplay = "Penicillin", substanceCodeSystem = "LOCAL",
                substanceCode = "PENICILLIN", reaction = "Urticaria", severityCode = "SEVERE",
                clinicalStatusCode = "ACTIVE", sourceCode = "PATIENT_REPORTED", onsetAtUtc = (DateTimeOffset?)null });
        var allergyResponse = await _client.SendAsync(addAllergy);
        Assert.Equal(HttpStatusCode.Created, allergyResponse.StatusCode);
        var allergy = await allergyResponse.Content.ReadFromJsonAsync<JsonElement>();
        var allergyId = allergy.GetProperty("id").GetGuid();
        Assert.Equal("UNVERIFIED", allergy.GetProperty("verificationStatusCode").GetString());

        using var listAfterAllergyChange = CreatePatientRequest(HttpMethod.Get,
            patientPath + "/allergy-reconciliation", organizationId, branchId);
        var reviewListResponse = await _client.SendAsync(listAfterAllergyChange);
        Assert.Equal(HttpStatusCode.OK, reviewListResponse.StatusCode);
        var reviewList = await reviewListResponse.Content.ReadFromJsonAsync<JsonElement>();
        var secondReviewId = reviewList.GetProperty("items")[0].GetProperty("id").GetGuid();
        Assert.Equal("RECONCILIATION_REQUIRED",
            reviewList.GetProperty("currentStatus").GetString());

        using var rejectNegative = CreatePatientRequest(HttpMethod.Post,
            patientPath + $"/allergy-reconciliation/{secondReviewId}/review", organizationId, branchId,
            new { decisionCode = "REVIEWED_NO_KNOWN_ALLERGIES" });
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(rejectNegative)).StatusCode);

        using var verify = CreatePatientRequest(HttpMethod.Post,
            patientPath + $"/allergies/{allergyId}/verify", organizationId, branchId);
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(verify)).StatusCode);

        using var positiveDecision = CreatePatientRequest(HttpMethod.Post,
            patientPath + $"/allergy-reconciliation/{secondReviewId}/review", organizationId, branchId,
            new { decisionCode = "ALLERGIES_RECORDED" });
        var positiveResponse = await _client.SendAsync(positiveDecision);
        Assert.Equal(HttpStatusCode.OK, positiveResponse.StatusCode);
        var positiveResult = await positiveResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("ALLERGIES_RECORDED", positiveResult.GetProperty("statusCode").GetString());

        using var missingCorrectionReason = CreatePatientRequest(HttpMethod.Post,
            patientPath + $"/allergies/{allergyId}/entered-in-error", organizationId, branchId,
            new { reason = " " });
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.SendAsync(missingCorrectionReason)).StatusCode);

        using var enterInError = CreatePatientRequest(HttpMethod.Post,
            patientPath + $"/allergies/{allergyId}/entered-in-error", organizationId, branchId,
            new { reason = "The statement was recorded against the wrong patient." });
        var enteredInErrorResponse = await _client.SendAsync(enterInError);
        Assert.Equal(HttpStatusCode.OK, enteredInErrorResponse.StatusCode);
        var enteredInError = await enteredInErrorResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("ENTERED_IN_ERROR", enteredInError.GetProperty("verificationStatusCode").GetString());
        Assert.Equal("The statement was recorded against the wrong patient.",
            enteredInError.GetProperty("enteredInErrorReason").GetString());
        Assert.NotEqual(Guid.Empty, enteredInError.GetProperty("enteredInErrorByIdentityId").GetGuid());
        Assert.True(enteredInError.GetProperty("enteredInErrorAtUtc").GetDateTimeOffset() > DateTimeOffset.MinValue);

        using var listAfterCorrection = CreatePatientRequest(HttpMethod.Get,
            patientPath + "/allergy-reconciliation", organizationId, branchId);
        var correctionReviewResponse = await _client.SendAsync(listAfterCorrection);
        Assert.Equal(HttpStatusCode.OK, correctionReviewResponse.StatusCode);
        var correctionReview = await correctionReviewResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("RECONCILIATION_REQUIRED", correctionReview.GetProperty("currentStatus").GetString());
    }

    [Fact]
    public async Task Reviewed_medication_reconciliation_is_immutable_and_preserves_source_statements()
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
            new { medicalRecordNumber = "MRN-MEDREC-1", givenName = "Ravi", familyName = "Nair",
                dateOfBirth = new DateOnly(1988, 8, 8), preferredName = (string?)null,
                phone = (string?)null, email = (string?)null });
        var patientResponse = await _client.SendAsync(createPatient);
        Assert.Equal(HttpStatusCode.Created, patientResponse.StatusCode);
        var patient = await patientResponse.Content.ReadFromJsonAsync<PatientSummaryResponse>();
        Assert.NotNull(patient);
        var patientPath = $"/api/v1/organizations/{organizationId}/patients/{patient.Id}";

        using var createReconciliation = CreatePatientRequest(HttpMethod.Post,
            patientPath + "/medication-reconciliation", organizationId, branchId,
            new { statusCode = "RECONCILIATION_REQUIRED", sourceCode = "PATIENT_INTERVIEW",
                sourceReference = "INTERVIEW-100", notes = "Patient-provided medication history." });
        var reconciliationResponse = await _client.SendAsync(createReconciliation);
        Assert.Equal(HttpStatusCode.Created, reconciliationResponse.StatusCode);
        var reconciliation = await reconciliationResponse.Content.ReadFromJsonAsync<JsonElement>();
        var reconciliationId = reconciliation.GetProperty("id").GetGuid();
        await using (var permissionScope = _factory.Services.CreateAsyncScope())
        {
            var permissionDb = permissionScope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
            var permission = await permissionDb.Permissions.SingleAsync(x => x.Code == "MEDICATION.RECONCILE_REVIEW");
            var roleId = (await permissionDb.OrganizationMemberships.SingleAsync(x => x.OrganizationId == organizationId)).RoleId;
            Assert.True(await permissionDb.RolePermissions.AnyAsync(x => x.RoleId == roleId && x.PermissionId == permission.Id));
        }

        using var addStatement = CreatePatientRequest(HttpMethod.Post,
            patientPath + $"/medication-reconciliation/{reconciliationId}/statements", organizationId, branchId,
            new { medicationDisplay = "Metformin", medicationCodeSystem = "LOCAL", medicationCode = "METFORMIN",
                statusCode = "TAKING", sourceCode = "PATIENT_REPORTED", dose = "500 mg", route = "ORAL",
                frequency = "BID", effectiveFromUtc = (DateTimeOffset?)null, effectiveToUtc = (DateTimeOffset?)null });
        Assert.Equal(HttpStatusCode.Created, (await _client.SendAsync(addStatement)).StatusCode);

        using var review = CreatePatientRequest(HttpMethod.Post,
            patientPath + $"/medication-reconciliation/{reconciliationId}/review", organizationId, branchId,
            new { decisionCode = "MEDICATIONS_RECORDED" });
        var reviewResponse = await _client.SendAsync(review);
        Assert.True(reviewResponse.StatusCode == HttpStatusCode.OK,
            $"Medication reconciliation review returned {(int)reviewResponse.StatusCode}: {await reviewResponse.Content.ReadAsStringAsync()}");

        using var addAfterReview = CreatePatientRequest(HttpMethod.Post,
            patientPath + $"/medication-reconciliation/{reconciliationId}/statements", organizationId, branchId,
            new { medicationDisplay = "Aspirin", medicationCodeSystem = (string?)null, medicationCode = (string?)null,
                statusCode = "REPORTED", sourceCode = "PATIENT_REPORTED", dose = (string?)null, route = (string?)null,
                frequency = (string?)null, effectiveFromUtc = (DateTimeOffset?)null, effectiveToUtc = (DateTimeOffset?)null });
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(addAfterReview)).StatusCode);

        await using var verifyScope = _factory.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
        Assert.Single(await verifyDb.PatientMedicationStatements.Where(x => x.ReconciliationId == reconciliationId).ToListAsync());
        Assert.True(await verifyDb.AuditEvents.AnyAsync(x => x.Action == "MEDICATION_RECONCILIATION_REVIEWED"));
    }

    [Fact]
    public async Task Department_queue_requires_active_department_membership_and_revoke_removes_access()
    {
        await BootstrapTenantAsync();
        Guid organizationId;
        Guid branchId;
        Guid identityId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
            organizationId = (await db.Organizations.SingleAsync()).Id;
            branchId = (await db.Branches.SingleAsync()).Id;
            identityId = (await db.ExternalIdentities.SingleAsync()).Id;
        }

        using var createDepartment = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/departments", organizationId, branchId,
            new { departmentCode = "LAB", displayName = "Laboratory" });
        var createResponse = await _client.SendAsync(createDepartment);
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var department = await createResponse.Content.ReadFromJsonAsync<JsonElement>();
        var departmentId = department.GetProperty("id").GetGuid();
        var queuePath = $"/api/v1/organizations/{organizationId}/departments/{departmentId}/queue";

        using var queueBeforeGrant = CreatePatientRequest(HttpMethod.Get, queuePath, organizationId, branchId);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(queueBeforeGrant)).StatusCode);

        using var grant = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/departments/{departmentId}/memberships",
            organizationId, branchId, new { externalIdentityId = identityId });
        var grantResponse = await _client.SendAsync(grant);
        Assert.Equal(HttpStatusCode.Created, grantResponse.StatusCode);
        var membership = await grantResponse.Content.ReadFromJsonAsync<JsonElement>();
        var membershipId = membership.GetProperty("id").GetGuid();

        using var queueAfterGrant = CreatePatientRequest(HttpMethod.Get, queuePath, organizationId, branchId);
        var queueResponse = await _client.SendAsync(queueAfterGrant);
        Assert.Equal(HttpStatusCode.OK, queueResponse.StatusCode);
        var queue = await queueResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Empty(queue.GetProperty("items").EnumerateArray());

        using var revoke = CreatePatientRequest(HttpMethod.Delete,
            $"/api/v1/organizations/{organizationId}/departments/{departmentId}/memberships/{membershipId}",
            organizationId, branchId);
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(revoke)).StatusCode);

        using var queueAfterRevoke = CreatePatientRequest(HttpMethod.Get, queuePath, organizationId, branchId);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.SendAsync(queueAfterRevoke)).StatusCode);
    }

    [Fact]
    public async Task Laboratory_order_requires_final_result_and_amendment_updates_current_result_reference()
    {
        await BootstrapTenantAsync();
        Guid organizationId;
        Guid branchId;
        Guid identityId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
            organizationId = (await db.Organizations.SingleAsync()).Id;
            branchId = (await db.Branches.SingleAsync()).Id;
            identityId = (await db.ExternalIdentities.SingleAsync()).Id;
        }

        using var createPatient = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/patients", organizationId, branchId,
            new { medicalRecordNumber = "MRN-RESULT-1", givenName = "Meera", familyName = "Das",
                dateOfBirth = new DateOnly(1986, 2, 17), preferredName = (string?)null,
                phone = (string?)null, email = (string?)null });
        var patientResponse = await _client.SendAsync(createPatient);
        Assert.Equal(HttpStatusCode.Created, patientResponse.StatusCode);
        var patient = await patientResponse.Content.ReadFromJsonAsync<PatientSummaryResponse>();
        Assert.NotNull(patient);

        using var createEncounter = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/clinical/encounters", organizationId, branchId,
            new { patientId = patient.Id, encounterNumber = "ENC-RESULT-1", encounterType = "OUTPATIENT",
                reason = "Laboratory follow-up", occurredAtUtc = DateTimeOffset.UtcNow });
        var encounterResponse = await _client.SendAsync(createEncounter);
        Assert.Equal(HttpStatusCode.Created, encounterResponse.StatusCode);
        var encounter = await encounterResponse.Content.ReadFromJsonAsync<JsonElement>();
        var encounterId = encounter.GetProperty("id").GetGuid();

        using var createDepartment = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/departments", organizationId, branchId,
            new { departmentCode = "LAB", displayName = "Laboratory" });
        var departmentResponse = await _client.SendAsync(createDepartment);
        Assert.Equal(HttpStatusCode.Created, departmentResponse.StatusCode);
        var department = await departmentResponse.Content.ReadFromJsonAsync<JsonElement>();
        var departmentId = department.GetProperty("id").GetGuid();

        using var grant = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/departments/{departmentId}/memberships",
            organizationId, branchId, new { externalIdentityId = identityId });
        Assert.Equal(HttpStatusCode.Created, (await _client.SendAsync(grant)).StatusCode);

        const string reviewerSubject = "integration-result-reviewer";
        Guid reviewerIdentityId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
            var adminMembership = await db.OrganizationMemberships.SingleAsync(x =>
                x.OrganizationId == organizationId && x.ExternalIdentityId == identityId);
            var reviewerIdentity = new ExternalIdentity("integration-issuer-tenant", reviewerSubject,
                "Integration Result Reviewer", null);
            reviewerIdentityId = reviewerIdentity.Id;
            db.ExternalIdentities.Add(reviewerIdentity);
            var reviewerMembership = new OrganizationMembership(reviewerIdentity.Id,
                organizationId, adminMembership.RoleId);
            db.OrganizationMemberships.Add(reviewerMembership);
            db.BranchMemberships.Add(new BranchMembership(reviewerMembership.Id, branchId));
            db.ClinicalDepartmentMemberships.Add(new ClinicalDepartmentMembership(
                organizationId, branchId, departmentId, reviewerIdentity.Id, identityId));
            await db.SaveChangesAsync();
        }

        using var orderToReplace = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/orders", organizationId, branchId,
            new { patientId = patient.Id, encounterId, orderNumber = "ORD-LAB-REPLACE-1",
                categoryCode = "LABORATORY", display = "Complete blood count", priorityCode = "ROUTINE",
                codeSystem = (string?)null, orderCode = (string?)null, indication = "Clinical follow-up",
                instructions = (string?)null, departmentCode = "LAB", medicationDoseValue = (string?)null,
                medicationDoseUnit = (string?)null, medicationRouteCode = (string?)null,
                medicationFrequencyCode = (string?)null, medicationDuration = (string?)null,
                medicationQuantity = (decimal?)null, medicationQuantityUnit = (string?)null });
        orderToReplace.Headers.Add("Idempotency-Key", "lab-result-replace-source");
        var sourceOrderResponse = await _client.SendAsync(orderToReplace);
        Assert.Equal(HttpStatusCode.Created, sourceOrderResponse.StatusCode);
        var sourceOrder = await sourceOrderResponse.Content.ReadFromJsonAsync<JsonElement>();
        var sourceOrderId = sourceOrder.GetProperty("id").GetGuid();

        using var replaceOrder = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/orders/{sourceOrderId}/replace", organizationId, branchId,
            new { orderNumber = "ORD-LAB-REPLACE-2", reason = "Corrected order specification." });
        replaceOrder.Headers.Add("Idempotency-Key", "lab-result-replace-request-1");
        var replacementOrderResponse = await _client.SendAsync(replaceOrder);
        Assert.Equal(HttpStatusCode.Created, replacementOrderResponse.StatusCode);
        var replacementOrder = await replacementOrderResponse.Content.ReadFromJsonAsync<JsonElement>();
        var replacementOrderId = replacementOrder.GetProperty("id").GetGuid();
        Assert.Equal(sourceOrderId, replacementOrder.GetProperty("supersedesOrderId").GetGuid());
        Assert.Equal("Corrected order specification.", replacementOrder.GetProperty("replacementReason").GetString());

        using var getReplacedOrder = CreatePatientRequest(HttpMethod.Get,
            $"/api/v1/organizations/{organizationId}/orders/{sourceOrderId}", organizationId, branchId);
        var replacedOrderResponse = await _client.SendAsync(getReplacedOrder);
        var replacedOrder = await replacedOrderResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("CANCELLED", replacedOrder.GetProperty("order").GetProperty("statusCode").GetString());

        using var replayReplacement = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/orders/{sourceOrderId}/replace", organizationId, branchId,
            new { orderNumber = "ORD-LAB-REPLACE-2", reason = "Corrected order specification." });
        replayReplacement.Headers.Add("Idempotency-Key", "lab-result-replace-request-1");
        var replayResponse = await _client.SendAsync(replayReplacement);
        Assert.Equal(HttpStatusCode.OK, replayResponse.StatusCode);
        var replayedOrder = await replayResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(replacementOrderId, replayedOrder.GetProperty("id").GetGuid());

        using var replacementChainRequest = CreatePatientRequest(HttpMethod.Get,
            $"/api/v1/organizations/{organizationId}/orders/{sourceOrderId}/replacement-chain",
            organizationId, branchId);
        var replacementChainResponse = await _client.SendAsync(replacementChainRequest);
        Assert.Equal(HttpStatusCode.OK, replacementChainResponse.StatusCode);
        var replacementChain = await replacementChainResponse.Content.ReadFromJsonAsync<JsonElement>();
        var chainOrders = replacementChain.GetProperty("orders").EnumerateArray().ToArray();
        Assert.Equal(2, chainOrders.Length);
        Assert.Equal(sourceOrderId, chainOrders[0].GetProperty("id").GetGuid());
        Assert.Equal(replacementOrderId, chainOrders[1].GetProperty("id").GetGuid());
        Assert.Contains(replacementChain.GetProperty("history").EnumerateArray(),
            item => item.GetProperty("actionCode").GetString() == "ORDER_REPLACED");

        using var createOrder = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/orders", organizationId, branchId,
            new { patientId = patient.Id, encounterId, orderNumber = "ORD-LAB-RESULT-1",
                categoryCode = "LABORATORY", display = "Complete blood count", priorityCode = "ROUTINE",
                codeSystem = (string?)null, orderCode = (string?)null, indication = "Clinical follow-up",
                instructions = (string?)null, departmentCode = "LAB", medicationDoseValue = (string?)null,
                medicationDoseUnit = (string?)null, medicationRouteCode = (string?)null,
                medicationFrequencyCode = (string?)null, medicationDuration = (string?)null,
                medicationQuantity = (decimal?)null, medicationQuantityUnit = (string?)null });
        createOrder.Headers.Add("Idempotency-Key", "lab-result-order-1");
        var orderResponse = await _client.SendAsync(createOrder);
        Assert.Equal(HttpStatusCode.Created, orderResponse.StatusCode);
        var order = await orderResponse.Content.ReadFromJsonAsync<JsonElement>();
        var orderId = order.GetProperty("id").GetGuid();

        using var submit = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/orders/{orderId}/submit", organizationId, branchId);
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(submit)).StatusCode);

        using var assign = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/orders/{orderId}/assign", organizationId, branchId,
            new { departmentCode = "LAB", assignedToIdentityId = identityId });
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(assign)).StatusCode);

        using var accept = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/orders/{orderId}/accept", organizationId, branchId);
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(accept)).StatusCode);

        using var start = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/orders/{orderId}/start", organizationId, branchId);
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(start)).StatusCode);

        using var createPreliminary = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/orders/{orderId}/results", organizationId, branchId,
            new { resultTypeCode = "VALUE", statusCode = "PRELIMINARY", display = "Haemoglobin",
                resultCode = "HGB", value = "13.7", unit = "g/dL", interpretationCode = "NORMAL",
                summary = "Preliminary result.", sourceCode = "MANUAL",
                sourceReference = (string?)null, observedAtUtc = DateTimeOffset.UtcNow });
        var preliminaryResponse = await _client.SendAsync(createPreliminary);
        Assert.Equal(HttpStatusCode.Created, preliminaryResponse.StatusCode);
        var preliminary = await preliminaryResponse.Content.ReadFromJsonAsync<JsonElement>();
        var preliminaryId = preliminary.GetProperty("id").GetGuid();

        using var rejectPreliminaryCompletion = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/orders/{orderId}/complete", organizationId, branchId,
            new { resultReference = preliminaryId.ToString(), reason = (string?)null });
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(rejectPreliminaryCompletion)).StatusCode);

        using var createResult = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/orders/{orderId}/results", organizationId, branchId,
            new { resultTypeCode = "VALUE", statusCode = "FINAL", display = "Haemoglobin",
                resultCode = "HGB", value = "13.8", unit = "g/dL", interpretationCode = "NORMAL",
                summary = "Within expected reference range.", sourceCode = "MANUAL",
                sourceReference = (string?)null, observedAtUtc = DateTimeOffset.UtcNow });
        var resultResponse = await _client.SendAsync(createResult);
        Assert.Equal(HttpStatusCode.Created, resultResponse.StatusCode);
        var result = await resultResponse.Content.ReadFromJsonAsync<JsonElement>();
        var resultId = result.GetProperty("id").GetGuid();

        using var latePreliminary = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/orders/{orderId}/results", organizationId, branchId,
            new { resultTypeCode = "VALUE", statusCode = "PRELIMINARY", display = "Haemoglobin",
                resultCode = "HGB", value = "13.6", unit = "g/dL", interpretationCode = "NORMAL",
                summary = "Late preliminary result.", sourceCode = "MANUAL",
                sourceReference = (string?)null, observedAtUtc = DateTimeOffset.UtcNow });
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(latePreliminary)).StatusCode);

        using var complete = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/orders/{orderId}/complete", organizationId, branchId,
            new { resultReference = resultId.ToString(), reason = (string?)null });
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(complete)).StatusCode);

        var acknowledgementPath =
            $"/api/v1/organizations/{organizationId}/orders/{orderId}/results/{resultId}/acknowledgements";
        using var listAcknowledgements = CreatePatientRequest(HttpMethod.Get,
            acknowledgementPath, organizationId, branchId);
        listAcknowledgements.Headers.Add("X-Test-Subject", reviewerSubject);
        var acknowledgementsResponse = await _client.SendAsync(listAcknowledgements);
        Assert.Equal(HttpStatusCode.OK, acknowledgementsResponse.StatusCode);
        var acknowledgements = await acknowledgementsResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Empty(acknowledgements.EnumerateArray());

        using var acknowledge = CreatePatientRequest(HttpMethod.Post, acknowledgementPath,
            organizationId, branchId, new { note = "Result received by the laboratory reviewer." });
        acknowledge.Headers.Add("X-Test-Subject", reviewerSubject);
        var acknowledgementResponse = await _client.SendAsync(acknowledge);
        Assert.Equal(HttpStatusCode.Created, acknowledgementResponse.StatusCode);
        var acknowledgement = await acknowledgementResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(reviewerIdentityId, acknowledgement.GetProperty("acknowledgedByIdentityId").GetGuid());
        Assert.Equal("Result received by the laboratory reviewer.", acknowledgement.GetProperty("note").GetString());

        using var duplicateAcknowledge = CreatePatientRequest(HttpMethod.Post, acknowledgementPath,
            organizationId, branchId, new { note = "Duplicate acknowledgement." });
        duplicateAcknowledge.Headers.Add("X-Test-Subject", reviewerSubject);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(duplicateAcknowledge)).StatusCode);

        using var selfAcknowledge = CreatePatientRequest(HttpMethod.Post, acknowledgementPath,
            organizationId, branchId, new { note = "Author cannot acknowledge own result." });
        var selfAcknowledgeResponse = await _client.SendAsync(selfAcknowledge);
        Assert.Equal(HttpStatusCode.Conflict, selfAcknowledgeResponse.StatusCode);
        var selfAcknowledgeBody = await selfAcknowledgeResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("RESULT_SELF_ACKNOWLEDGEMENT_BLOCKED",
            selfAcknowledgeBody.GetProperty("code").GetString());

        using var amendResult = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/orders/{orderId}/results/{resultId}/amend",
            organizationId, branchId, new { resultTypeCode = "VALUE", display = "Haemoglobin",
                resultCode = "HGB", value = "13.9", unit = "g/dL", interpretationCode = "NORMAL",
                summary = "Corrected result after verification.", sourceCode = "MANUAL",
                sourceReference = (string?)null, observedAtUtc = DateTimeOffset.UtcNow,
                amendmentReason = "Verified transcription correction." });
        var amendmentResponse = await _client.SendAsync(amendResult);
        Assert.Equal(HttpStatusCode.Created, amendmentResponse.StatusCode);
        var amendment = await amendmentResponse.Content.ReadFromJsonAsync<JsonElement>();
        var amendmentId = amendment.GetProperty("id").GetGuid();
        Assert.Equal(resultId, amendment.GetProperty("supersedesResultId").GetGuid());

        using var getOrder = CreatePatientRequest(HttpMethod.Get,
            $"/api/v1/organizations/{organizationId}/orders/{orderId}", organizationId, branchId);
        var currentOrderResponse = await _client.SendAsync(getOrder);
        Assert.Equal(HttpStatusCode.OK, currentOrderResponse.StatusCode);
        var currentOrder = await currentOrderResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(amendmentId.ToString(), currentOrder.GetProperty("order").GetProperty("resultReference").GetString());

        using var enterInError = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/orders/{orderId}/results/{amendmentId}/enter-in-error",
            organizationId, branchId, new { reason = "The result was linked to the wrong patient." });
        Assert.Equal(HttpStatusCode.Created, (await _client.SendAsync(enterInError)).StatusCode);

        using var reopenedOrderRequest = CreatePatientRequest(HttpMethod.Get,
            $"/api/v1/organizations/{organizationId}/orders/{orderId}", organizationId, branchId);
        var reopenedOrderResponse = await _client.SendAsync(reopenedOrderRequest);
        Assert.Equal(HttpStatusCode.OK, reopenedOrderResponse.StatusCode);
        var reopenedOrder = await reopenedOrderResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("IN_PROGRESS", reopenedOrder.GetProperty("order").GetProperty("statusCode").GetString());
        Assert.Null(reopenedOrder.GetProperty("order").GetProperty("resultReference").GetString());

        using var replacementResult = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/orders/{orderId}/results", organizationId, branchId,
            new { resultTypeCode = "VALUE", statusCode = "FINAL", display = "Haemoglobin",
                resultCode = "HGB", value = "14.0", unit = "g/dL", interpretationCode = "NORMAL",
                summary = "Replacement result after correction.", sourceCode = "MANUAL",
                sourceReference = (string?)null, observedAtUtc = DateTimeOffset.UtcNow });
        var replacementResponse = await _client.SendAsync(replacementResult);
        Assert.Equal(HttpStatusCode.Created, replacementResponse.StatusCode);
        var replacement = await replacementResponse.Content.ReadFromJsonAsync<JsonElement>();
        var replacementId = replacement.GetProperty("id").GetGuid();

        using var completeReplacement = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/orders/{orderId}/complete", organizationId, branchId,
            new { resultReference = replacementId.ToString(), reason = (string?)null });
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(completeReplacement)).StatusCode);

        using var finalOrderRequest = CreatePatientRequest(HttpMethod.Get,
            $"/api/v1/organizations/{organizationId}/orders/{orderId}", organizationId, branchId);
        var finalOrderResponse = await _client.SendAsync(finalOrderRequest);
        Assert.Equal(HttpStatusCode.OK, finalOrderResponse.StatusCode);
        var finalOrder = await finalOrderResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("COMPLETED", finalOrder.GetProperty("order").GetProperty("statusCode").GetString());
        Assert.Equal(replacementId.ToString(), finalOrder.GetProperty("order").GetProperty("resultReference").GetString());
    }

    [Fact]
    public async Task Workforce_profiles_shifts_attendance_and_leave_are_branch_scoped_and_audited()
    {
        await BootstrapTenantAsync();
        Guid organizationId;
        Guid branchId;
        Guid actorId;
        Guid reviewerId;
        const string reviewerSubject = "integration-workforce-reviewer";
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
            organizationId = (await db.Organizations.SingleAsync()).Id;
            branchId = (await db.Branches.SingleAsync()).Id;
            actorId = (await db.ExternalIdentities.SingleAsync()).Id;
            var adminMembership = await db.OrganizationMemberships.SingleAsync(x => x.OrganizationId == organizationId);
            var reviewer = new ExternalIdentity("integration-issuer-tenant", reviewerSubject,
                "Workforce Reviewer", null);
            reviewerId = reviewer.Id;
            db.ExternalIdentities.Add(reviewer);
            var reviewerMembership = new OrganizationMembership(reviewer.Id, organizationId, adminMembership.RoleId);
            db.OrganizationMemberships.Add(reviewerMembership);
            db.BranchMemberships.Add(new BranchMembership(reviewerMembership.Id, branchId));
            var resolver = new ExternalIdentity("integration-issuer-tenant", "integration-procurement-resolver",
                "Procurement Exception Resolver", null);
            db.ExternalIdentities.Add(resolver);
            var resolverMembership = new OrganizationMembership(resolver.Id, organizationId, adminMembership.RoleId);
            db.OrganizationMemberships.Add(resolverMembership);
            db.BranchMemberships.Add(new BranchMembership(resolverMembership.Id, branchId));
            db.AccountingBaseCurrencies.Add(new AccountingBaseCurrency(organizationId, "INR", actorId));
            await db.SaveChangesAsync();
        }

        using var createStaff = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/workforce/staff", organizationId, branchId,
            new { externalIdentityId = actorId, employeeNumber = "EMP-WF-001", displayName = "Workforce Test",
                jobTitle = "Registered Nurse", employmentType = "FULL_TIME", joinedOn = new DateOnly(2024, 1, 1) });
        var staffResponse = await _client.SendAsync(createStaff);
        Assert.True(staffResponse.StatusCode == HttpStatusCode.Created, await staffResponse.Content.ReadAsStringAsync());
        var staff = await staffResponse.Content.ReadFromJsonAsync<JsonElement>();
        var staffId = staff.GetProperty("id").GetGuid();

        using var createShift = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/workforce/shifts", organizationId, branchId,
            new { shiftCode = "DAY", displayName = "Day shift", startsAt = "08:00", endsAt = "16:00", departmentCode = (string?)null });
        var shiftResponse = await _client.SendAsync(createShift);
        Assert.True(shiftResponse.StatusCode == HttpStatusCode.Created, await shiftResponse.Content.ReadAsStringAsync());
        var shift = await shiftResponse.Content.ReadFromJsonAsync<JsonElement>();
        var shiftId = shift.GetProperty("id").GetGuid();

        using var assignShift = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/workforce/assignments", organizationId, branchId,
            new { staffProfileId = staffId, shiftTemplateId = shiftId, shiftDate = new DateOnly(2026, 12, 15) });
        var assignmentResponse = await _client.SendAsync(assignShift);
        Assert.Equal(HttpStatusCode.Created, assignmentResponse.StatusCode);
        var assignment = await assignmentResponse.Content.ReadFromJsonAsync<JsonElement>();
        var assignmentId = assignment.GetProperty("id").GetGuid();

        using var duplicateAssignment = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/workforce/assignments", organizationId, branchId,
            new { staffProfileId = staffId, shiftTemplateId = shiftId, shiftDate = new DateOnly(2026, 12, 15) });
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(duplicateAssignment)).StatusCode);

        using var secondAssignmentRequest = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/workforce/assignments", organizationId, branchId,
            new { staffProfileId = staffId, shiftTemplateId = shiftId, shiftDate = new DateOnly(2026, 12, 16) });
        var secondAssignmentResponse = await _client.SendAsync(secondAssignmentRequest);
        Assert.Equal(HttpStatusCode.Created, secondAssignmentResponse.StatusCode);
        var secondAssignment = await secondAssignmentResponse.Content.ReadFromJsonAsync<JsonElement>();
        var secondAssignmentId = secondAssignment.GetProperty("id").GetGuid();

        using var cancelWithoutReason = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/workforce/assignments/{secondAssignmentId}/cancel",
            organizationId, branchId, new { reason = " " });
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.SendAsync(cancelWithoutReason)).StatusCode);
        using var cancelWithReason = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/workforce/assignments/{secondAssignmentId}/cancel",
            organizationId, branchId, new { reason = "Roster changed after approved leave." });
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(cancelWithReason)).StatusCode);

        var checkInPath = $"/api/v1/organizations/{organizationId}/workforce/attendance/check-in";
        using var checkIn = CreatePatientRequest(HttpMethod.Post, checkInPath, organizationId, branchId,
            new { shiftAssignmentId = assignmentId, attendanceDate = new DateOnly(2026, 12, 15) });
        checkIn.Headers.Add("Idempotency-Key", "workforce-attendance-checkin-001");
        var checkInResponse = await _client.SendAsync(checkIn);
        Assert.True(checkInResponse.StatusCode == HttpStatusCode.Created, await checkInResponse.Content.ReadAsStringAsync());
        var attendance = await checkInResponse.Content.ReadFromJsonAsync<JsonElement>();
        var attendanceId = attendance.GetProperty("id").GetGuid();
        Assert.Equal("MANUAL", attendance.GetProperty("sourceCode").GetString());

        using var replay = CreatePatientRequest(HttpMethod.Post, checkInPath, organizationId, branchId,
            new { shiftAssignmentId = assignmentId, attendanceDate = new DateOnly(2026, 12, 15) });
        replay.Headers.Add("Idempotency-Key", "workforce-attendance-checkin-001");
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(replay)).StatusCode);

        using var conflictingKeyReplay = CreatePatientRequest(HttpMethod.Post, checkInPath, organizationId, branchId,
            new { shiftAssignmentId = secondAssignmentId, attendanceDate = new DateOnly(2026, 12, 16) });
        conflictingKeyReplay.Headers.Add("Idempotency-Key", "workforce-attendance-checkin-001");
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(conflictingKeyReplay)).StatusCode);

        using var checkOut = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/workforce/attendance/{attendanceId}/check-out",
            organizationId, branchId);
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(checkOut)).StatusCode);

        using var createLeave = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/workforce/leave-requests", organizationId, branchId,
            new { staffProfileId = staffId, leaveTypeCode = "ANNUAL",
                startsOn = new DateOnly(2026, 12, 20), endsOn = new DateOnly(2026, 12, 21),
                reason = "Planned family leave." });
        var leaveResponse = await _client.SendAsync(createLeave);
        Assert.Equal(HttpStatusCode.Created, leaveResponse.StatusCode);
        var leave = await leaveResponse.Content.ReadFromJsonAsync<JsonElement>();
        var leaveId = leave.GetProperty("id").GetGuid();

        using var overlappingLeave = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/workforce/leave-requests", organizationId, branchId,
            new { staffProfileId = staffId, leaveTypeCode = "PERSONAL",
                startsOn = new DateOnly(2026, 12, 21), endsOn = new DateOnly(2026, 12, 22),
                reason = "Overlapping leave request." });
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(overlappingLeave)).StatusCode);

        using var selfReview = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/workforce/leave-requests/{leaveId}/review",
            organizationId, branchId, new { approve = true, reason = "Self review." });
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(selfReview)).StatusCode);

        using var review = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/workforce/leave-requests/{leaveId}/review",
            organizationId, branchId, new { approve = true, reason = "Approved after roster coverage review." });
        review.Headers.Add("X-Test-Subject", reviewerSubject);
        var reviewResponse = await _client.SendAsync(review);
        Assert.True(reviewResponse.StatusCode == HttpStatusCode.OK, await reviewResponse.Content.ReadAsStringAsync());
        var reviewed = await reviewResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("APPROVED", reviewed.GetProperty("statusCode").GetString());
        Assert.Equal(reviewerId, reviewed.GetProperty("reviewedByIdentityId").GetGuid());
    }

    [Fact]
    public async Task Accounting_ledger_enforces_balanced_posting_open_periods_and_idempotent_reversals()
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

        async Task<Guid> CreateAccountAsync(string code, string name, string type, string normal)
        {
            using var request = CreatePatientRequest(HttpMethod.Post,
                $"/api/v1/organizations/{organizationId}/accounting/accounts", organizationId, branchId,
                new { code, name, accountTypeCode = type, normalBalanceCode = normal });
            var response = await _client.SendAsync(request);
            Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        }

        var cashId = await CreateAccountAsync("1000", "Cash at bank", "ASSET", "DEBIT");
        var revenueId = await CreateAccountAsync("4000", "Clinical revenue", "INCOME", "CREDIT");

        using var invalidAccount = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/accounting/accounts", organizationId, branchId,
            new { code = "1100", name = "Invalid normal balance", accountTypeCode = "ASSET", normalBalanceCode = "CREDIT" });
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.SendAsync(invalidAccount)).StatusCode);

        using var createPeriod = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/accounting/periods", organizationId, branchId,
            new { periodCode = "DEC-2026", startsOn = new DateOnly(2026, 12, 1), endsOn = new DateOnly(2026, 12, 31) });
        var periodResponse = await _client.SendAsync(createPeriod);
        Assert.True(periodResponse.StatusCode == HttpStatusCode.Created, await periodResponse.Content.ReadAsStringAsync());
        var periodId = (await periodResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using var overlapPeriod = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/accounting/periods", organizationId, branchId,
            new { periodCode = "DEC-2026-OVERLAP", startsOn = new DateOnly(2026, 12, 15), endsOn = new DateOnly(2027, 1, 15) });
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(overlapPeriod)).StatusCode);

        var journalPath = $"/api/v1/organizations/{organizationId}/accounting/journals";
        var journalBody = new
        {
            fiscalPeriodId = periodId, journalNumber = "JRN-DEC-001",
            journalDate = new DateOnly(2026, 12, 15), description = "Patient service receipts",
            lines = new[] {
                new { ledgerAccountId = cashId, debitAmount = 125.50m, creditAmount = 0m, memo = "Cash received" },
                new { ledgerAccountId = revenueId, debitAmount = 0m, creditAmount = 125.50m, memo = "Service revenue" }
            }
        };
        using var createJournal = CreatePatientRequest(HttpMethod.Post, journalPath, organizationId, branchId, journalBody);
        createJournal.Headers.Add("Idempotency-Key", "account-journal-001");
        var journalResponse = await _client.SendAsync(createJournal);
        Assert.True(journalResponse.StatusCode == HttpStatusCode.Created, await journalResponse.Content.ReadAsStringAsync());
        var journal = await journalResponse.Content.ReadFromJsonAsync<JsonElement>();
        var journalId = journal.GetProperty("id").GetGuid();
        Assert.Equal("DRAFT", journal.GetProperty("statusCode").GetString());

        using var replayJournal = CreatePatientRequest(HttpMethod.Post, journalPath, organizationId, branchId, journalBody);
        replayJournal.Headers.Add("Idempotency-Key", "account-journal-001");
        var replayResponse = await _client.SendAsync(replayJournal);
        Assert.Equal(HttpStatusCode.OK, replayResponse.StatusCode);
        Assert.Equal(journalId, (await replayResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());

        using var postJournal = CreatePatientRequest(HttpMethod.Post,
            $"{journalPath}/{journalId}/post", organizationId, branchId);
        var postResponse = await _client.SendAsync(postJournal);
        Assert.Equal(HttpStatusCode.OK, postResponse.StatusCode);
        var posted = await postResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("POSTED", posted.GetProperty("statusCode").GetString());
        Assert.Equal(125.50m, posted.GetProperty("debitTotal").GetDecimal());
        Assert.Equal(125.50m, posted.GetProperty("creditTotal").GetDecimal());

        var reversalBody = new { fiscalPeriodId = periodId, journalNumber = "JRN-DEC-001-R",
            journalDate = new DateOnly(2026, 12, 16), reason = "Correct original posting." };
        using var reverse = CreatePatientRequest(HttpMethod.Post,
            $"{journalPath}/{journalId}/reverse", organizationId, branchId, reversalBody);
        reverse.Headers.Add("Idempotency-Key", "account-reversal-001");
        var reverseResponse = await _client.SendAsync(reverse);
        Assert.True(reverseResponse.StatusCode == HttpStatusCode.Created, await reverseResponse.Content.ReadAsStringAsync());
        var reversal = await reverseResponse.Content.ReadFromJsonAsync<JsonElement>();
        var reversalId = reversal.GetProperty("id").GetGuid();
        Assert.Equal(journalId, reversal.GetProperty("reversalOfJournalId").GetGuid());
        Assert.Equal(125.50m, reversal.GetProperty("debitTotal").GetDecimal());
        Assert.Equal(125.50m, reversal.GetProperty("creditTotal").GetDecimal());

        using var replayReverse = CreatePatientRequest(HttpMethod.Post,
            $"{journalPath}/{journalId}/reverse", organizationId, branchId, reversalBody);
        replayReverse.Headers.Add("Idempotency-Key", "account-reversal-001");
        var replayReverseResponse = await _client.SendAsync(replayReverse);
        Assert.Equal(HttpStatusCode.OK, replayReverseResponse.StatusCode);
        Assert.Equal(reversalId, (await replayReverseResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());

        using var trialBalance = CreatePatientRequest(HttpMethod.Get,
            $"/api/v1/organizations/{organizationId}/accounting/reports/trial-balance?fiscalPeriodId={periodId}",
            organizationId, branchId);
        var trialBalanceResponse = await _client.SendAsync(trialBalance);
        Assert.Equal(HttpStatusCode.OK, trialBalanceResponse.StatusCode);
        var trial = await trialBalanceResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(trial.GetProperty("isBalanced").GetBoolean());
        Assert.Equal(trial.GetProperty("debitTotal").GetDecimal(), trial.GetProperty("creditTotal").GetDecimal());

        using var duplicateReverse = CreatePatientRequest(HttpMethod.Post,
            $"{journalPath}/{journalId}/reverse", organizationId, branchId,
            new { fiscalPeriodId = periodId, journalNumber = "JRN-DEC-001-R2",
                journalDate = new DateOnly(2026, 12, 17), reason = "Second reversal." });
        duplicateReverse.Headers.Add("Idempotency-Key", "account-reversal-002");
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(duplicateReverse)).StatusCode);

        using var createUnbalanced = CreatePatientRequest(HttpMethod.Post, journalPath, organizationId, branchId,
            new { fiscalPeriodId = periodId, journalNumber = "JRN-DEC-002",
                journalDate = new DateOnly(2026, 12, 15), description = "Unbalanced draft",
                lines = new[] {
                    new { ledgerAccountId = cashId, debitAmount = 100m, creditAmount = 0m, memo = "Debit" },
                    new { ledgerAccountId = revenueId, debitAmount = 0m, creditAmount = 90m, memo = "Credit" }
                } });
        createUnbalanced.Headers.Add("Idempotency-Key", "account-journal-unbalanced");
        var unbalancedResponse = await _client.SendAsync(createUnbalanced);
        Assert.Equal(HttpStatusCode.Created, unbalancedResponse.StatusCode);
        var unbalancedId = (await unbalancedResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var postUnbalanced = CreatePatientRequest(HttpMethod.Post,
            $"{journalPath}/{unbalancedId}/post", organizationId, branchId);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(postUnbalanced)).StatusCode);

        using var closePeriod = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/accounting/periods/{periodId}/close",
            organizationId, branchId, new { reason = "Attempt while a draft journal remains." });
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(closePeriod)).StatusCode);
    }

    [Fact]
    public async Task Procurement_requires_vendor_and_requisition_approval_and_tracks_partial_goods_receipts()
    {
        await BootstrapTenantAsync();
        Guid organizationId;
        Guid branchId;
        Guid actorId;
        string departmentCode;
        const string reviewerSubject = "integration-procurement-reviewer";
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
            organizationId = (await db.Organizations.SingleAsync()).Id;
            branchId = (await db.Branches.SingleAsync()).Id;
            actorId = (await db.ExternalIdentities.SingleAsync()).Id;
            var department = new ClinicalDepartment(organizationId, branchId, actorId,
                "PROCUREMENT-TEST", "Procurement Test Department");
            db.ClinicalDepartments.Add(department);
            departmentCode = department.DepartmentCode;
            var adminMembership = await db.OrganizationMemberships.SingleAsync(x => x.OrganizationId == organizationId);
            var reviewer = new ExternalIdentity("integration-issuer-tenant", reviewerSubject,
                "Procurement Reviewer", null);
            db.ExternalIdentities.Add(reviewer);
            var reviewerMembership = new OrganizationMembership(reviewer.Id, organizationId, adminMembership.RoleId);
            db.OrganizationMemberships.Add(reviewerMembership);
            db.BranchMemberships.Add(new BranchMembership(reviewerMembership.Id, branchId));
            var resolver = new ExternalIdentity("integration-issuer-tenant", "integration-procurement-resolver",
                "Procurement Exception Resolver", null);
            db.ExternalIdentities.Add(resolver);
            var resolverMembership = new OrganizationMembership(resolver.Id, organizationId, adminMembership.RoleId);
            db.OrganizationMemberships.Add(resolverMembership);
            db.BranchMemberships.Add(new BranchMembership(resolverMembership.Id, branchId));
            db.AccountingBaseCurrencies.Add(new VitaCore.Domain.Accounting.AccountingBaseCurrency(organizationId, "INR", actorId));
            await db.SaveChangesAsync();
        }

        var vendorsPath = $"/api/v1/organizations/{organizationId}/procurement/vendors";
        using var createVendor = CreatePatientRequest(HttpMethod.Post, vendorsPath, organizationId, branchId,
            new { vendorCode = "SUP-001", legalName = "Sterile Medical Supplies", categoryCode = "MEDICAL",
                contactName = "Supplier Desk", email = "supplier@example.test", phone = "+91-0000000000" });
        var vendorResponse = await _client.SendAsync(createVendor);
        Assert.Equal(HttpStatusCode.Created, vendorResponse.StatusCode);
        var vendor = await vendorResponse.Content.ReadFromJsonAsync<JsonElement>();
        var vendorId = vendor.GetProperty("id").GetGuid();
        Assert.Equal("UNDER_REVIEW", vendor.GetProperty("statusCode").GetString());

        using var selfVendorReview = CreatePatientRequest(HttpMethod.Post,
            $"{vendorsPath}/{vendorId}/review", organizationId, branchId,
            new { approve = true, reason = "Self approval." });
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(selfVendorReview)).StatusCode);

        using var vendorReview = CreatePatientRequest(HttpMethod.Post,
            $"{vendorsPath}/{vendorId}/review", organizationId, branchId,
            new { approve = true, reason = "Supplier documentation and due diligence verified." });
        vendorReview.Headers.Add("X-Test-Subject", reviewerSubject);
        var reviewedVendorResponse = await _client.SendAsync(vendorReview);
        Assert.Equal(HttpStatusCode.OK, reviewedVendorResponse.StatusCode);
        Assert.Equal("ACTIVE", (await reviewedVendorResponse.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("statusCode").GetString());

        var requisitionsPath = $"/api/v1/organizations/{organizationId}/procurement/requisitions";
        var requisitionBody = new
        {
            requisitionNumber = "REQ-001", departmentCode, purpose = "Emergency ward dressing supplies",
            requiredBy = new DateOnly(2026, 12, 22),
            lines = new[] { new { itemDescription = "Sterile dressing pack", quantity = 10m,
                unitCode = "PACK", estimatedUnitPrice = 25m } }
        };
        using var createRequisition = CreatePatientRequest(HttpMethod.Post, requisitionsPath,
            organizationId, branchId, requisitionBody);
        createRequisition.Headers.Add("Idempotency-Key", "procurement-req-001");
        var requisitionResponse = await _client.SendAsync(createRequisition);
        Assert.Equal(HttpStatusCode.Created, requisitionResponse.StatusCode);
        var requisition = await requisitionResponse.Content.ReadFromJsonAsync<JsonElement>();
        var requisitionId = requisition.GetProperty("id").GetGuid();

        using var replayRequisition = CreatePatientRequest(HttpMethod.Post, requisitionsPath,
            organizationId, branchId, requisitionBody);
        replayRequisition.Headers.Add("Idempotency-Key", "procurement-req-001");
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(replayRequisition)).StatusCode);

        using var submitRequisition = CreatePatientRequest(HttpMethod.Post,
            $"{requisitionsPath}/{requisitionId}/submit", organizationId, branchId);
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(submitRequisition)).StatusCode);

        using var selfRequisitionReview = CreatePatientRequest(HttpMethod.Post,
            $"{requisitionsPath}/{requisitionId}/review", organizationId, branchId,
            new { approve = true, reason = "Self approval." });
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(selfRequisitionReview)).StatusCode);

        using var requisitionReview = CreatePatientRequest(HttpMethod.Post,
            $"{requisitionsPath}/{requisitionId}/review", organizationId, branchId,
            new { approve = true, reason = "Budget and clinical need approved." });
        requisitionReview.Headers.Add("X-Test-Subject", reviewerSubject);
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(requisitionReview)).StatusCode);

        var ordersPath = $"/api/v1/organizations/{organizationId}/procurement/purchase-orders";
        var orderBody = new { requisitionId, vendorId, purchaseOrderNumber = "PO-001",
            expectedDeliveryDate = new DateOnly(2026, 12, 22) };
        using var createOrder = CreatePatientRequest(HttpMethod.Post, ordersPath, organizationId, branchId, orderBody);
        createOrder.Headers.Add("Idempotency-Key", "procurement-po-001");
        var orderResponse = await _client.SendAsync(createOrder);
        Assert.Equal(HttpStatusCode.Created, orderResponse.StatusCode);
        var order = await orderResponse.Content.ReadFromJsonAsync<JsonElement>();
        var orderId = order.GetProperty("id").GetGuid();
        var orderLineId = order.GetProperty("lines")[0].GetProperty("id").GetGuid();
        Assert.Equal("DRAFT", order.GetProperty("statusCode").GetString());

        using var selfIssueOrder = CreatePatientRequest(HttpMethod.Post,
            $"{ordersPath}/{orderId}/issue", organizationId, branchId, new { note = "Creator cannot issue own order." });
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(selfIssueOrder)).StatusCode);

        using var issueOrder = CreatePatientRequest(HttpMethod.Post,
            $"{ordersPath}/{orderId}/issue", organizationId, branchId, new { note = "Purchase order authorized." });
        issueOrder.Headers.Add("X-Test-Subject", reviewerSubject);
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(issueOrder)).StatusCode);

        var receiptsPath = $"/api/v1/organizations/{organizationId}/procurement/goods-receipts";
        var firstReceiptBody = new { purchaseOrderId = orderId, receiptNumber = "GRN-001",
            receivedOn = new DateOnly(2026, 12, 20),
            lines = new[] { new { purchaseOrderLineId = orderLineId, receivedQuantity = 4m } } };
        using var firstReceipt = CreatePatientRequest(HttpMethod.Post, receiptsPath, organizationId, branchId, firstReceiptBody);
        firstReceipt.Headers.Add("Idempotency-Key", "procurement-grn-001");
        var firstReceiptResponse = await _client.SendAsync(firstReceipt);
        Assert.Equal(HttpStatusCode.Created, firstReceiptResponse.StatusCode);

        using var replayReceipt = CreatePatientRequest(HttpMethod.Post, receiptsPath, organizationId, branchId, firstReceiptBody);
        replayReceipt.Headers.Add("Idempotency-Key", "procurement-grn-001");
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(replayReceipt)).StatusCode);

        using var overReceipt = CreatePatientRequest(HttpMethod.Post, receiptsPath, organizationId, branchId,
            new { purchaseOrderId = orderId, receiptNumber = "GRN-OVER", receivedOn = new DateOnly(2026, 12, 20),
                lines = new[] { new { purchaseOrderLineId = orderLineId, receivedQuantity = 7m } } });
        overReceipt.Headers.Add("Idempotency-Key", "procurement-grn-over");
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(overReceipt)).StatusCode);

        using var finalReceipt = CreatePatientRequest(HttpMethod.Post, receiptsPath, organizationId, branchId,
            new { purchaseOrderId = orderId, receiptNumber = "GRN-002", receivedOn = new DateOnly(2026, 12, 21),
                lines = new[] { new { purchaseOrderLineId = orderLineId, receivedQuantity = 6m } } });
        finalReceipt.Headers.Add("Idempotency-Key", "procurement-grn-002");
        var finalReceiptResponse = await _client.SendAsync(finalReceipt);
        Assert.Equal(HttpStatusCode.Created, finalReceiptResponse.StatusCode);

        using var listOrders = CreatePatientRequest(HttpMethod.Get, ordersPath, organizationId, branchId);
        var listedOrders = await (await _client.SendAsync(listOrders)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("RECEIVED", listedOrders[0].GetProperty("statusCode").GetString());
        Assert.Equal(10m, listedOrders[0].GetProperty("lines")[0].GetProperty("receivedQuantity").GetDecimal());

        using var listRequisitions = CreatePatientRequest(HttpMethod.Get, requisitionsPath, organizationId, branchId);
        var listedRequisitions = await (await _client.SendAsync(listRequisitions)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("RECEIVED", listedRequisitions[0].GetProperty("statusCode").GetString());

        // Two invoices race for the same accepted receipt quantity. The match operation
        // must serialize on the PO line so only one invoice can consume the available 10 units.
        async Task<Guid> CaptureInvoiceAsync(string number, string key, decimal quantity)
        {
            using var capture = CreatePatientRequest(HttpMethod.Post,
                $"/api/v1/organizations/{organizationId}/procurement/invoices",
                organizationId, branchId,
                new
                {
                    purchaseOrderId = orderId,
                    invoiceNumber = number,
                    invoiceDate = new DateOnly(2026, 12, 21),
                    dueDate = new DateOnly(2027, 1, 20),
                    currencyCode = "INR",
                    lines = new[] { new
                    {
                        purchaseOrderLineId = orderLineId,
                        description = "Sterile dressing pack",
                        quantity,
                        unitCode = "PACK",
                        unitPrice = number is "INV-RESOLVE" or "INV-CORRECT" ? 26m : 25m,
                        taxAmount = 0m
                    } }
                });
            capture.Headers.Add("Idempotency-Key", key);
            var response = await _client.SendAsync(capture);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            var capturedId = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            using var replay = CreatePatientRequest(HttpMethod.Post,
                $"/api/v1/organizations/{organizationId}/procurement/invoices",
                organizationId, branchId,
                new
                {
                    purchaseOrderId = orderId,
                    invoiceNumber = number,
                    invoiceDate = new DateOnly(2026, 12, 21),
                    dueDate = new DateOnly(2027, 1, 20),
                    currencyCode = "INR",
                    lines = new[] { new
                    {
                        purchaseOrderLineId = orderLineId,
                        description = "Sterile dressing pack",
                        quantity,
                        unitCode = "PACK",
                        unitPrice = number is "INV-RESOLVE" or "INV-CORRECT" ? 26m : 25m,
                        taxAmount = 0m
                    } }
                });
            replay.Headers.Add("Idempotency-Key", key);
            var replayResponse = await _client.SendAsync(replay);
            Assert.Equal(HttpStatusCode.OK, replayResponse.StatusCode);
            Assert.Equal(capturedId, (await replayResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
            return capturedId;
        }

        var invoiceAId = await CaptureInvoiceAsync("INV-RACE-A", "supplier-invoice-race-a", 6m);
        var invoiceBId = await CaptureInvoiceAsync("INV-RACE-B", "supplier-invoice-race-b", 5m);

        using var matchA = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/procurement/invoices/{invoiceAId}/match",
            organizationId, branchId);
        matchA.Headers.Add("X-Test-Subject", reviewerSubject);
        using var matchB = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/procurement/invoices/{invoiceBId}/match",
            organizationId, branchId);
        matchB.Headers.Add("X-Test-Subject", reviewerSubject);

        var matchResponses = await Task.WhenAll(_client.SendAsync(matchA), _client.SendAsync(matchB));
        Assert.All(matchResponses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        var matchResults = await Task.WhenAll(matchResponses.Select(response =>
            response.Content.ReadFromJsonAsync<JsonElement>()));
        Assert.Single(matchResults, result => !result.GetProperty("hasExceptions").GetBoolean());
        Assert.Single(matchResults, result => result.GetProperty("hasExceptions").GetBoolean());
        Assert.Contains(matchResults, result => result.GetProperty("exceptions").EnumerateArray()
            .Any(exception => exception.GetProperty("code").GetString() == "RECEIPT_QUANTITY_EXCEEDED"));

        var resolvableInvoiceId = await CaptureInvoiceAsync("INV-RESOLVE", "supplier-invoice-resolve", 1m);
        using var matchResolvable = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/procurement/invoices/{resolvableInvoiceId}/match",
            organizationId, branchId);
        matchResolvable.Headers.Add("X-Test-Subject", reviewerSubject);
        var resolvableMatch = await _client.SendAsync(matchResolvable);
        Assert.Equal(HttpStatusCode.OK, resolvableMatch.StatusCode);
        var resolvableMatchBody = await resolvableMatch.Content.ReadFromJsonAsync<JsonElement>();
        var priceException = resolvableMatchBody.GetProperty("exceptions").EnumerateArray()
            .Single(exception => exception.GetProperty("code").GetString() == "UNIT_PRICE_MISMATCH");
        var exceptionId = priceException.GetProperty("id").GetGuid();

        using var resolvePriceException = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/procurement/invoices/{resolvableInvoiceId}/exceptions/{exceptionId}/resolve",
            organizationId, branchId, new { reason = "Purchase order price discrepancy verified by finance control." });
        resolvePriceException.Headers.Add("X-Test-Subject", "integration-procurement-resolver");
        var resolvedResponse = await _client.SendAsync(resolvePriceException);
        Assert.Equal(HttpStatusCode.OK, resolvedResponse.StatusCode);
        var resolvedBody = await resolvedResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("MATCHED", resolvedBody.GetProperty("invoice").GetProperty("statusCode").GetString());
        Assert.Equal("RESOLVED", resolvedBody.GetProperty("exception").GetProperty("statusCode").GetString());

        var correctionInvoiceId = await CaptureInvoiceAsync("INV-CORRECT", "supplier-invoice-correct", 1m);
        using var matchForCorrection = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/procurement/invoices/{correctionInvoiceId}/match",
            organizationId, branchId);
        matchForCorrection.Headers.Add("X-Test-Subject", reviewerSubject);
        var correctionMatchResponse = await _client.SendAsync(matchForCorrection);
        Assert.Equal(HttpStatusCode.OK, correctionMatchResponse.StatusCode);
        var correctionMatchBody = await correctionMatchResponse.Content.ReadFromJsonAsync<JsonElement>();
        var oldPriceException = correctionMatchBody.GetProperty("exceptions").EnumerateArray()
            .Single(exception => exception.GetProperty("code").GetString() == "UNIT_PRICE_MISMATCH");
        using var correctInvoiceLines = CreatePatientRequest(HttpMethod.Put,
            $"/api/v1/organizations/{organizationId}/procurement/invoices/{correctionInvoiceId}/lines",
            organizationId, branchId, new { lines = new[] { new
            {
                purchaseOrderLineId = orderLineId, description = "Sterile dressing pack",
                quantity = 1m, unitCode = "PACK", unitPrice = 25m, taxAmount = 0m
            } } });
        var correctedInvoiceResponse = await _client.SendAsync(correctInvoiceLines);
        Assert.Equal(HttpStatusCode.OK, correctedInvoiceResponse.StatusCode);
        var correctedInvoiceBody = await correctedInvoiceResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("DRAFT", correctedInvoiceBody.GetProperty("statusCode").GetString());
        var superseded = correctedInvoiceBody.GetProperty("matchExceptions").EnumerateArray()
            .Single(exception => exception.GetProperty("id").GetGuid() == oldPriceException.GetProperty("id").GetGuid());
        Assert.Equal("SUPERSEDED", superseded.GetProperty("statusCode").GetString());
        Assert.True(superseded.GetProperty("invoiceLineId").ValueKind == JsonValueKind.Null);

        using var rematchCorrected = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/procurement/invoices/{correctionInvoiceId}/match",
            organizationId, branchId);
        rematchCorrected.Headers.Add("X-Test-Subject", reviewerSubject);
        var correctedMatchResponse = await _client.SendAsync(rematchCorrected);
        Assert.Equal(HttpStatusCode.OK, correctedMatchResponse.StatusCode);
        Assert.False((await correctedMatchResponse.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("hasExceptions").GetBoolean());

        var overbilledException = matchResults.Single(result => result.GetProperty("hasExceptions").GetBoolean())
            .GetProperty("exceptions").EnumerateArray()
            .Single(exception => exception.GetProperty("code").GetString() == "RECEIPT_QUANTITY_EXCEEDED");
        var blockedInvoiceId = matchResults.Single(result => result.GetProperty("hasExceptions").GetBoolean())
            .GetProperty("invoice").GetProperty("id").GetGuid();
        using var forbiddenOverride = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/procurement/invoices/{blockedInvoiceId}/exceptions/{overbilledException.GetProperty("id").GetGuid()}/resolve",
            organizationId, branchId, new { reason = "Attempted override of over-received quantity." });
        forbiddenOverride.Headers.Add("X-Test-Subject", "integration-procurement-resolver");
        var forbiddenOverrideResponse = await _client.SendAsync(forbiddenOverride);
        Assert.Equal(HttpStatusCode.Conflict, forbiddenOverrideResponse.StatusCode);
        Assert.Equal("EXCEPTION_NOT_RESOLVABLE",
            (await forbiddenOverrideResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        await using var verifyExceptionScope = _factory.Services.CreateAsyncScope();
        var verifyExceptionDb = verifyExceptionScope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
        Assert.True(await verifyExceptionDb.SupplierInvoiceMatchExceptions.AnyAsync(x =>
            x.InvoiceId == resolvableInvoiceId && x.Code == "UNIT_PRICE_MISMATCH" &&
            x.StatusCode == SupplierInvoiceMatchExceptionStatuses.Resolved &&
            x.ResolutionReason == "Purchase order price discrepancy verified by finance control."));
    }

    private static HttpRequestMessage CreatePatientRequest(
        HttpMethod method, string path, Guid organizationId, Guid branchId, object? body = null)
    {
        var request = CreateOrganizationRequest(method, path, organizationId, body);
        request.Headers.Add("X-Branch-Id", branchId.ToString());
        return request;
    }


    [Fact]
    public async Task Family_membership_does_not_create_representative_access()
    {
        await BootstrapTenantAsync();
        Guid organizationId;
        Guid branchId;
        Guid firstPatientId;
        Guid secondPatientId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
            organizationId = (await db.Organizations.SingleAsync()).Id;
            branchId = (await db.Branches.SingleAsync()).Id;
        }

        async Task<Guid> RegisterAsync(string mrn, string givenName)
        {
            using var request = CreatePatientRequest(HttpMethod.Post,
                $"/api/v1/organizations/{organizationId}/patients", organizationId, branchId,
                new { medicalRecordNumber = mrn, givenName, familyName = "Test", dateOfBirth = new DateOnly(1990, 1, 1),
                    preferredName = (string?)null, phone = (string?)null, email = (string?)null });
            var response = await _client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<PatientSummaryResponse>())!.Id;
        }

        firstPatientId = await RegisterAsync("FAMILY-A-01", "Anaya");
        secondPatientId = await RegisterAsync("FAMILY-A-02", "Arjun");

        using var createFamily = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/patient-families", organizationId, branchId,
            new { familyNumber = "FAM-100", displayName = "Menon Family", patientId = firstPatientId,
                relationshipCode = "SELF", isPrimaryContact = true });
        var familyResponse = await _client.SendAsync(createFamily);
        Assert.True(familyResponse.StatusCode == HttpStatusCode.Created, await familyResponse.Content.ReadAsStringAsync());
        var family = await familyResponse.Content.ReadFromJsonAsync<PatientFamilyResponse>();
        Assert.NotNull(family);

        using var addSecond = CreatePatientFamilyMemberRequest(organizationId, branchId, family.Id,
            new { patientId = secondPatientId, relationshipCode = "CHILD", isPrimaryContact = false });
        Assert.Equal(HttpStatusCode.Created, (await _client.SendAsync(addSecond)).StatusCode);

        using var getFamily = CreatePatientFamilyMemberRequest(organizationId, branchId, family.Id, null, HttpMethod.Get);
        var familyDetails = await (await _client.SendAsync(getFamily)).Content.ReadFromJsonAsync<PatientFamilyResponse>();
        Assert.NotNull(familyDetails);
        Assert.Equal(2, familyDetails.Members.Count);

        using var listFamilies = CreatePatientRequest(HttpMethod.Get,
            $"/api/v1/organizations/{organizationId}/patient-families?search=menon", organizationId, branchId);
        var familyList = await (await _client.SendAsync(listFamilies)).Content.ReadFromJsonAsync<PatientFamilyListResponse[]>();
        Assert.NotNull(familyList);
        var listedFamily = Assert.Single(familyList);
        Assert.Equal(family.Id, listedFamily.Id);
        Assert.Equal(2, listedFamily.MemberCount);

        await using var verify = _factory.Services.CreateAsyncScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
        Assert.Equal(2, await verifyDb.PatientFamilyMembers.CountAsync(x => x.FamilyId == family.Id));
        Assert.Equal(0, await verifyDb.PatientRepresentativeAuthorizations.CountAsync());
    }

    [Fact]
    public async Task Representative_access_requires_explicit_scoped_authorization_and_can_be_revoked()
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

        async Task<Guid> RegisterAsync(string mrn, string givenName)
        {
            using var request = CreatePatientRequest(HttpMethod.Post,
                $"/api/v1/organizations/{organizationId}/patients", organizationId, branchId,
                new { medicalRecordNumber = mrn, givenName, familyName = "Test", dateOfBirth = new DateOnly(1990, 1, 1),
                    preferredName = (string?)null, phone = (string?)null, email = (string?)null });
            var response = await _client.SendAsync(request);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
            return (await response.Content.ReadFromJsonAsync<PatientSummaryResponse>())!.Id;
        }

        var patientId = await RegisterAsync("REPRESENTED-01", "Maya");
        var representativeId = await RegisterAsync("REPRESENTATIVE-01", "Rohan");
        using var grant = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/patients/{patientId}/representatives",
            organizationId, branchId,
            new { representativePatientId = representativeId, authorityCode = "LEGAL_GUARDIAN",
                scopeCode = "APPOINTMENT_AND_RECORD_ACCESS", expiresAtUtc = (DateTimeOffset?)null,
                evidenceReference = "CONSENT-EVIDENCE-REP-01" });
        var response = await _client.SendAsync(grant);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var authorization = await response.Content.ReadFromJsonAsync<RepresentativeAuthorizationResponse>();
        Assert.NotNull(authorization);

        using var revoke = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/patients/{patientId}/representatives/{authorization.Id}/revoke",
            organizationId, branchId);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.SendAsync(revoke)).StatusCode);

        await using var verify = _factory.Services.CreateAsyncScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
        var stored = await verifyDb.PatientRepresentativeAuthorizations.SingleAsync(x => x.Id == authorization.Id);
        Assert.NotNull(stored.RevokedAtUtc);
        Assert.False(stored.IsEffective(DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task Family_insurance_uses_vault_reference_and_separates_family_from_patient_ownership()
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

        using var patientRequest = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/patients", organizationId, branchId,
            new { medicalRecordNumber = "INS-FAMILY-01", givenName = "Neha", familyName = "Test",
                dateOfBirth = new DateOnly(1991, 2, 3), preferredName = (string?)null,
                phone = (string?)null, email = (string?)null });
        var patientResponse = await _client.SendAsync(patientRequest);
        Assert.Equal(HttpStatusCode.Created, patientResponse.StatusCode);
        var patient = await patientResponse.Content.ReadFromJsonAsync<PatientSummaryResponse>();

        using var familyRequest = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/patient-families", organizationId, branchId,
            new { familyNumber = "INS-FAM-01", displayName = "Nair Household" });
        var familyResponse = await _client.SendAsync(familyRequest);
        Assert.True(familyResponse.StatusCode == HttpStatusCode.Created, await familyResponse.Content.ReadAsStringAsync());
        var family = await familyResponse.Content.ReadFromJsonAsync<PatientFamilyResponse>();

        using var addMember = CreatePatientFamilyMemberRequest(organizationId, branchId, family!.Id,
            new { patientId = patient!.Id, relationshipCode = "SELF", isPrimaryContact = true });
        Assert.Equal(HttpStatusCode.Created, (await _client.SendAsync(addMember)).StatusCode);

        using var createCoverage = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/patients/insurance-coverages",
            organizationId, branchId,
            new { patientId = (Guid?)null, familyId = family.Id, coverageOrder = "PRIMARY",
                payerCode = "EXAMPLE_PAYER", coverageVaultReference = "vault:coverage-token-001",
                effectiveFrom = new DateOnly(2026, 1, 1), effectiveTo = (DateOnly?)null });
        var coverageResponse = await _client.SendAsync(createCoverage);
        Assert.True(coverageResponse.StatusCode == HttpStatusCode.Created, await coverageResponse.Content.ReadAsStringAsync());
        var coverage = await coverageResponse.Content.ReadFromJsonAsync<InsuranceCoverageResponse>();
        Assert.NotNull(coverage);
        Assert.Null(coverage.PatientId);
        Assert.Equal(family.Id, coverage.FamilyId);
        Assert.Equal("PENDING", coverage.VerificationStatus);
    }

    private static HttpRequestMessage CreatePatientFamilyMemberRequest(
        Guid organizationId, Guid branchId, Guid familyId, object? body, HttpMethod? method = null)
    {
        var request = CreateOrganizationRequest(method ?? HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/patient-families/{familyId}" +
            ((method ?? HttpMethod.Post) == HttpMethod.Post ? "/members" : ""),
            organizationId, body);
        request.Headers.Add("X-Branch-Id", branchId.ToString());
        return request;
    }

    [Fact]
    public async Task Clinical_encounter_records_are_branch_scoped_audited_and_immutable_after_signing()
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

        using var patientRequest = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/patients", organizationId, branchId,
            new { medicalRecordNumber = "CLINICAL-001", givenName = "Asha", familyName = "Test",
                dateOfBirth = new DateOnly(1990, 1, 1), preferredName = (string?)null,
                phone = (string?)null, email = (string?)null });
        var patientResponse = await _client.SendAsync(patientRequest);
        Assert.Equal(HttpStatusCode.Created, patientResponse.StatusCode);
        var patient = await patientResponse.Content.ReadFromJsonAsync<PatientSummaryResponse>();
        Assert.NotNull(patient);

        using var create = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/clinical/encounters", organizationId, branchId,
            new { patientId = patient.Id, encounterNumber = "ENC-CLIN-001", encounterType = "OUTPATIENT",
                reason = "Routine review", occurredAtUtc = (DateTimeOffset?)null });
        var created = await _client.SendAsync(create);
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var encounter = await created.Content.ReadFromJsonAsync<ClinicalEncounterResponse>();
        Assert.NotNull(encounter);
        Assert.Equal("IN_PROGRESS", encounter.StatusCode);

        using var observation = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/clinical/encounters/{encounter.Id}/observations",
            organizationId, branchId,
            new { code = "HEART_RATE", display = "Heart rate", numericValue = 72m,
                textValue = (string?)null, unit = "bpm", effectiveAtUtc = (DateTimeOffset?)null });
        Assert.Equal(HttpStatusCode.Created, (await _client.SendAsync(observation)).StatusCode);

        using var noteRequest = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/clinical/encounters/{encounter.Id}/notes",
            organizationId, branchId,
            new { noteType = "CONSULTATION", subjective = "Patient-reported history.",
                objective = (string?)null, assessment = "Clinician assessment.", plan = "Follow-up review." });
        var noteResponse = await _client.SendAsync(noteRequest);
        Assert.Equal(HttpStatusCode.Created, noteResponse.StatusCode);
        var note = await noteResponse.Content.ReadFromJsonAsync<ClinicalNoteResponse>();
        Assert.NotNull(note);
        Assert.Equal("DRAFT", note.StatusCode);

        using var updateNote = CreatePatientRequest(HttpMethod.Put,
            $"/api/v1/organizations/{organizationId}/clinical/encounters/{encounter.Id}/notes/{note.Id}",
            organizationId, branchId,
            new { noteType = "CONSULTATION", subjective = "Updated patient-reported history.",
                objective = "Updated objective.", assessment = "Clinician assessment.", plan = "Follow-up review." });
        var updateNoteResponse = await _client.SendAsync(updateNote);
        Assert.Equal(HttpStatusCode.OK, updateNoteResponse.StatusCode);
        var updatedNote = await updateNoteResponse.Content.ReadFromJsonAsync<ClinicalNoteResponse>();
        Assert.NotNull(updatedNote);
        Assert.Equal("Updated patient-reported history.", updatedNote.Subjective);

        using var sign = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/clinical/encounters/{encounter.Id}/notes/{note.Id}/sign",
            organizationId, branchId);
        var signedResponse = await _client.SendAsync(sign);
        Assert.Equal(HttpStatusCode.OK, signedResponse.StatusCode);
        var signed = await signedResponse.Content.ReadFromJsonAsync<ClinicalNoteResponse>();
        Assert.NotNull(signed);
        Assert.Equal("SIGNED", signed.StatusCode);
        Assert.NotNull(signed.SignedByIdentityId);
        Assert.Equal("Updated patient-reported history.", signed.Subjective);

        using var editSigned = CreatePatientRequest(HttpMethod.Put,
            $"/api/v1/organizations/{organizationId}/clinical/encounters/{encounter.Id}/notes/{note.Id}",
            organizationId, branchId,
            new { noteType = "CONSULTATION", subjective = "Attempt to alter signed note.",
                objective = (string?)null, assessment = (string?)null, plan = (string?)null });
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(editSigned)).StatusCode);

        using var diagnosis = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/clinical/encounters/{encounter.Id}/diagnoses",
            organizationId, branchId,
            new { codingSystem = "ICD-10", code = "Z00.00", display = "Encounter for general adult medical examination",
                categoryCode = "WORKING", isPrimary = true });
        Assert.Equal(HttpStatusCode.Created, (await _client.SendAsync(diagnosis)).StatusCode);

        using var medication = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/clinical/encounters/{encounter.Id}/medication-plans",
            organizationId, branchId,
            new { medicationDisplay = "Example medication", medicationCode = (string?)null, dose = "Review required",
                route = (string?)null, frequency = (string?)null, duration = (string?)null,
                quantity = (decimal?)null, instructions = "Draft only; not a prescription." });
        var medicationResponse = await _client.SendAsync(medication);
        Assert.Equal(HttpStatusCode.Created, medicationResponse.StatusCode);
        var medicationPlan = await medicationResponse.Content.ReadFromJsonAsync<ClinicalMedicationPlanResponse>();
        Assert.NotNull(medicationPlan);
        Assert.Equal("DRAFT", medicationPlan.StatusCode);

        using var complete = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/clinical/encounters/{encounter.Id}/complete",
            organizationId, branchId);
        var completed = await _client.SendAsync(complete);
        Assert.Equal(HttpStatusCode.OK, completed.StatusCode);
        var completedEncounter = await completed.Content.ReadFromJsonAsync<ClinicalEncounterResponse>();
        Assert.NotNull(completedEncounter);
        Assert.Equal("COMPLETED", completedEncounter.StatusCode);

        using var addAfterCompletion = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/clinical/encounters/{encounter.Id}/observations",
            organizationId, branchId,
            new { code = "TEMP", display = "Temperature", numericValue = 36.8m,
                textValue = (string?)null, unit = "C", effectiveAtUtc = (DateTimeOffset?)null });
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(addAfterCompletion)).StatusCode);

        await using var verify = _factory.Services.CreateAsyncScope();
        var verifyDb = verify.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
        Assert.Single(await verifyDb.ClinicalObservations.Where(x => x.EncounterId == encounter.Id).ToListAsync());
        Assert.Single(await verifyDb.ClinicalNotes.Where(x => x.EncounterId == encounter.Id && x.StatusCode == "SIGNED").ToListAsync());
        Assert.Single(await verifyDb.ClinicalDiagnoses.Where(x => x.EncounterId == encounter.Id).ToListAsync());
        Assert.Single(await verifyDb.ClinicalMedicationPlans.Where(x => x.EncounterId == encounter.Id).ToListAsync());
        Assert.True(await verifyDb.AuditEvents.CountAsync(x => x.OrganizationId == organizationId &&
            x.ResourceType.StartsWith("Clinical")) >= 5);
    }


    [Fact]
    public async Task Admission_bed_transfer_discharge_and_housekeeping_lifecycle_is_audited_and_idempotent()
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
            new { medicalRecordNumber = "MRN-ADT-1", givenName = "Anika", familyName = "Rao",
                dateOfBirth = new DateOnly(1984, 4, 12), preferredName = (string?)null,
                phone = (string?)null, email = (string?)null });
        var patientResponse = await _client.SendAsync(createPatient);
        Assert.Equal(HttpStatusCode.Created, patientResponse.StatusCode);
        var patient = await patientResponse.Content.ReadFromJsonAsync<JsonElement>();
        var patientId = patient.GetProperty("id").GetGuid();

        using var createWard = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/wards", organizationId, branchId,
            new { wardCode = "MED-A", displayName = "Medical Ward A" });
        var wardResponse = await _client.SendAsync(createWard);
        Assert.Equal(HttpStatusCode.Created, wardResponse.StatusCode);
        var ward = await wardResponse.Content.ReadFromJsonAsync<JsonElement>();
        var wardId = ward.GetProperty("id").GetGuid();

        using var createBedOne = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/beds", organizationId, branchId,
            new { wardId, bedCode = "MED-A-101", roomNumber = "101", bedTypeCode = "STANDARD" });
        var bedOneResponse = await _client.SendAsync(createBedOne);
        Assert.Equal(HttpStatusCode.Created, bedOneResponse.StatusCode);
        var bedOne = await bedOneResponse.Content.ReadFromJsonAsync<JsonElement>();
        var bedOneId = bedOne.GetProperty("id").GetGuid();

        using var createBedTwo = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/beds", organizationId, branchId,
            new { wardId, bedCode = "MED-A-102", roomNumber = "102", bedTypeCode = "STANDARD" });
        var bedTwoResponse = await _client.SendAsync(createBedTwo);
        Assert.Equal(HttpStatusCode.Created, bedTwoResponse.StatusCode);
        var bedTwo = await bedTwoResponse.Content.ReadFromJsonAsync<JsonElement>();
        var bedTwoId = bedTwo.GetProperty("id").GetGuid();

        var admissionPath = $"/api/v1/organizations/{organizationId}/admissions";
        using var createAdmission = CreatePatientRequest(HttpMethod.Post, admissionPath,
            organizationId, branchId, new { patientId, wardId, bedId = bedOneId,
                admissionNumber = "ADM-ADT-1", admissionReason = "Inpatient observation." });
        createAdmission.Headers.Add("Idempotency-Key", "adt-integration-create-1");
        var admissionResponse = await _client.SendAsync(createAdmission);
        Assert.Equal(HttpStatusCode.Created, admissionResponse.StatusCode);
        var admission = await admissionResponse.Content.ReadFromJsonAsync<JsonElement>();
        var admissionId = admission.GetProperty("id").GetGuid();

        using var replayAdmission = CreatePatientRequest(HttpMethod.Post, admissionPath,
            organizationId, branchId, new { patientId, wardId, bedId = bedOneId,
                admissionNumber = "ADM-ADT-1", admissionReason = "Inpatient observation." });
        replayAdmission.Headers.Add("Idempotency-Key", "adt-integration-create-1");
        var replayResponse = await _client.SendAsync(replayAdmission);
        Assert.Equal(HttpStatusCode.OK, replayResponse.StatusCode);
        Assert.Equal(admissionId, (await replayResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());

        using var conflictingReplay = CreatePatientRequest(HttpMethod.Post, admissionPath,
            organizationId, branchId, new { patientId, wardId, bedId = bedTwoId,
                admissionNumber = "ADM-ADT-1", admissionReason = "Inpatient observation." });
        conflictingReplay.Headers.Add("Idempotency-Key", "adt-integration-create-1");
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(conflictingReplay)).StatusCode);

        using var bedsBeforeTransfer = CreatePatientRequest(HttpMethod.Get,
            $"/api/v1/organizations/{organizationId}/beds", organizationId, branchId);
        var bedsBefore = await (await _client.SendAsync(bedsBeforeTransfer)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("OCCUPIED", bedsBefore.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == bedOneId).GetProperty("statusCode").GetString());
        Assert.Equal("AVAILABLE", bedsBefore.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == bedTwoId).GetProperty("statusCode").GetString());

        using var transfer = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/admissions/{admissionId}/transfer",
            organizationId, branchId, new { targetWardId = wardId, targetBedId = bedTwoId, reason = "Higher observation requirement." });
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(transfer)).StatusCode);

        using var requestDischarge = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/admissions/{admissionId}/request-discharge",
            organizationId, branchId, new { reason = "Clinically cleared for discharge." });
        var dischargeRequestResponse = await _client.SendAsync(requestDischarge);
        Assert.Equal(HttpStatusCode.OK, dischargeRequestResponse.StatusCode);
        Assert.Equal("DISCHARGE_PENDING", (await dischargeRequestResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("statusCode").GetString());

        using var bedsDuringDischarge = CreatePatientRequest(HttpMethod.Get,
            $"/api/v1/organizations/{organizationId}/beds", organizationId, branchId);
        var bedsDuring = await (await _client.SendAsync(bedsDuringDischarge)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("OCCUPIED", bedsDuring.EnumerateArray().Single(x => x.GetProperty("id").GetGuid() == bedTwoId).GetProperty("statusCode").GetString());

        using var completeDischarge = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/admissions/{admissionId}/discharge",
            organizationId, branchId);
        var completeDischargeResponse = await _client.SendAsync(completeDischarge);
        Assert.Equal(HttpStatusCode.OK, completeDischargeResponse.StatusCode);
        Assert.Equal("DISCHARGED", (await completeDischargeResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("statusCode").GetString());

        using var cleanBedOne = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/beds/{bedOneId}/cleaned", organizationId, branchId);
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(cleanBedOne)).StatusCode);
        using var cleanBedTwo = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/beds/{bedTwoId}/cleaned", organizationId, branchId);
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(cleanBedTwo)).StatusCode);

        using var history = CreatePatientRequest(HttpMethod.Get,
            $"/api/v1/organizations/{organizationId}/admissions/{admissionId}/events", organizationId, branchId);
        var historyResponse = await _client.SendAsync(history);
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        var events = await historyResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(new[] { "ADMITTED", "TRANSFERRED", "DISCHARGE_REQUESTED", "DISCHARGED" },
            events.EnumerateArray().Select(x => x.GetProperty("eventCode").GetString()).ToArray());

        var firstEventId = events.EnumerateArray().First().GetProperty("id").GetGuid();
        await using var auditScope = _factory.Services.CreateAsyncScope();
        var auditDb = auditScope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
        await Assert.ThrowsAsync<PostgresException>(async () =>
            await auditDb.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"vitacore\".\"patient_admission_events\" SET \"Reason\" = 'tampered' WHERE \"Id\" = {firstEventId}"));
    }


    [Fact]
    public async Task Patient_flow_queue_checkin_call_triage_and_consultation_lifecycle_is_idempotent_and_audited()
    {
        await BootstrapTenantAsync();

        Guid organizationId;
        Guid branchId;
        Guid actorId;
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
            organizationId = (await db.Organizations.SingleAsync()).Id;
            branchId = (await db.Branches.SingleAsync()).Id;
            actorId = (await db.ExternalIdentities.SingleAsync()).Id;
        }

        using var createPatient = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/patients", organizationId, branchId,
            new { medicalRecordNumber = "MRN-QUEUE-1", givenName = "Mira", familyName = "Das",
                dateOfBirth = new DateOnly(1992, 8, 4), preferredName = (string?)null,
                phone = (string?)null, email = (string?)null });
        var patientResponse = await _client.SendAsync(createPatient);
        Assert.Equal(HttpStatusCode.Created, patientResponse.StatusCode);
        var patientId = (await patientResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using var createDepartment = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/departments", organizationId, branchId,
            new { departmentCode = "GENERAL_MEDICINE", displayName = "General Medicine" });
        var departmentResponse = await _client.SendAsync(createDepartment);
        Assert.Equal(HttpStatusCode.Created, departmentResponse.StatusCode);
        var departmentId = (await departmentResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using var grantMembership = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/departments/{departmentId}/memberships",
            organizationId, branchId, new { externalIdentityId = actorId });
        Assert.Equal(HttpStatusCode.Created, (await _client.SendAsync(grantMembership)).StatusCode);

        var checkInPath = $"/api/v1/organizations/{organizationId}/queue/check-ins";
        using var checkIn = CreatePatientRequest(HttpMethod.Post, checkInPath, organizationId, branchId,
            new { patientId, departmentId, visitTypeCode = "CONSULTATION" });
        checkIn.Headers.Add("Idempotency-Key", "queue-integration-checkin-1");
        var checkInResponse = await _client.SendAsync(checkIn);
        Assert.Equal(HttpStatusCode.Created, checkInResponse.StatusCode);
        var entry = await checkInResponse.Content.ReadFromJsonAsync<JsonElement>();
        var entryId = entry.GetProperty("id").GetGuid();
        Assert.Equal("GM-001", entry.GetProperty("token").GetString());
        Assert.Equal("WAITING", entry.GetProperty("statusCode").GetString());

        using var replayCheckIn = CreatePatientRequest(HttpMethod.Post, checkInPath, organizationId, branchId,
            new { patientId, departmentId, visitTypeCode = "CONSULTATION" });
        replayCheckIn.Headers.Add("Idempotency-Key", "queue-integration-checkin-1");
        var replayResponse = await _client.SendAsync(replayCheckIn);
        Assert.Equal(HttpStatusCode.OK, replayResponse.StatusCode);
        Assert.Equal(entryId, (await replayResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());

        using var conflictingReplay = CreatePatientRequest(HttpMethod.Post, checkInPath, organizationId, branchId,
            new { patientId, departmentId, visitTypeCode = "FOLLOW_UP" });
        conflictingReplay.Headers.Add("Idempotency-Key", "queue-integration-checkin-1");
        Assert.Equal(HttpStatusCode.Conflict, (await _client.SendAsync(conflictingReplay)).StatusCode);

        using var callNext = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/queue/departments/{departmentId}/call-next",
            organizationId, branchId);
        var callResponse = await _client.SendAsync(callNext);
        Assert.Equal(HttpStatusCode.OK, callResponse.StatusCode);
        Assert.Equal("CALLED", (await callResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("statusCode").GetString());

        using var updatePriority = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/queue/entries/{entryId}/priority",
            organizationId, branchId, new { priorityCode = "URGENT", reason = "Triage assessment identifies urgent review." });
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(updatePriority)).StatusCode);

        using var startConsultation = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/queue/entries/{entryId}/status",
            organizationId, branchId, new { statusCode = "IN_CONSULTATION", reason = (string?)null });
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(startConsultation)).StatusCode);

        using var completeConsultation = CreatePatientRequest(HttpMethod.Post,
            $"/api/v1/organizations/{organizationId}/queue/entries/{entryId}/status",
            organizationId, branchId, new { statusCode = "COMPLETED", reason = (string?)null });
        var completeResponse = await _client.SendAsync(completeConsultation);
        Assert.Equal(HttpStatusCode.OK, completeResponse.StatusCode);
        Assert.Equal("COMPLETED", (await completeResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("statusCode").GetString());

        using var history = CreatePatientRequest(HttpMethod.Get,
            $"/api/v1/organizations/{organizationId}/queue/entries/{entryId}/events", organizationId, branchId);
        var historyResponse = await _client.SendAsync(history);
        Assert.Equal(HttpStatusCode.OK, historyResponse.StatusCode);
        var events = await historyResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(new[] { "CHECKED_IN", "CALLED", "PRIORITY_CHANGED", "CONSULTATION_STARTED", "CONSULTATION_COMPLETED" },
            events.EnumerateArray().Select(x => x.GetProperty("eventCode").GetString()).ToArray());

        var firstEventId = events.EnumerateArray().First().GetProperty("id").GetGuid();
        await using var auditScope = _factory.Services.CreateAsyncScope();
        var auditDb = auditScope.ServiceProvider.GetRequiredService<VitaCoreDbContext>();
        await Assert.ThrowsAsync<PostgresException>(async () =>
            await auditDb.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE \"vitacore\".\"patient_flow_queue_events\" SET \"Reason\" = 'tampered' WHERE \"Id\" = {firstEventId}"));
    }


}
