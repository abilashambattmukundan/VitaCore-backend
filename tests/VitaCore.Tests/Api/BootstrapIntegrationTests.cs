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
}
