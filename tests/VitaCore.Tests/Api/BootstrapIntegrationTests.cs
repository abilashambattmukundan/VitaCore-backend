using Xunit;
using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using VitaCore.Infrastructure.Persistence;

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

}
