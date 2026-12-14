using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using VitaCore.Application.Identity;

namespace VitaCore.Api.Identity;

public static class AuthorizationPolicies
{
    public const string UserRead = "identity.user.read";
    public const string UserManage = "identity.user.manage";
    public const string PatientRead = "patient.read";
    public const string PatientManage = "patient.manage";
    public const string FamilyManage = "patient.family.manage";
    public const string RepresentativeManage = "patient.representative.manage";
    public const string InsuranceManage = "insurance.manage";

    public static void AddVitaCorePolicies(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            options.AddPolicy(UserRead, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasPermission(context, "IDENTITY.USER_READ") ||
                                             HasPermission(context, "IDENTITY.USER_MANAGE")));
            options.AddPolicy(UserManage, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasPermission(context, "IDENTITY.USER_MANAGE")));
            options.AddPolicy(PatientRead, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasPermission(context, "PATIENT.READ") ||
                                             HasPermission(context, "PATIENT.MANAGE")));
            options.AddPolicy(PatientManage, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasPermission(context, "PATIENT.MANAGE")));
            options.AddPolicy(FamilyManage, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasPermission(context, "PATIENT.FAMILY_MANAGE")));
            options.AddPolicy(RepresentativeManage, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasPermission(context, "PATIENT.REPRESENTATIVE_MANAGE")));
            options.AddPolicy(InsuranceManage, policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => HasPermission(context, "INSURANCE.MANAGE")));
        });
    }

    private static bool HasPermission(AuthorizationHandlerContext context, string permission)
    {
        if (context.Resource is not HttpContext http ||
            http.Items[typeof(AccessSnapshot).FullName!] is not AccessSnapshot access)
            return false;

        var selected = http.Request.Headers["X-Organization-Id"].FirstOrDefault();
        if (!Guid.TryParse(selected, out var organizationId))
            return false;

        // A tenant selector is never sufficient on its own: it must match both
        // the resolved membership and the tenant in the route, when present.
        var routeOrganization = http.Request.RouteValues["organizationId"]?.ToString();
        if (!string.IsNullOrWhiteSpace(routeOrganization) &&
            (!Guid.TryParse(routeOrganization, out var routeOrganizationId) ||
             routeOrganizationId != organizationId))
            return false;

        return access.Organizations.Any(x =>
            x.OrganizationId == organizationId &&
            x.Permissions.Contains(permission, StringComparer.Ordinal));
    }
}
