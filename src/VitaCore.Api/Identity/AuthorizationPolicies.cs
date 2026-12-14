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
    public const string ClinicalRead = "clinical.read";
    public const string ClinicalManage = "clinical.manage";

    public static void AddVitaCorePolicies(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            Add(options, UserRead, "IDENTITY.USER_READ", "IDENTITY.USER_MANAGE");
            Add(options, UserManage, "IDENTITY.USER_MANAGE");
            Add(options, PatientRead, "PATIENT.READ", "PATIENT.MANAGE");
            Add(options, PatientManage, "PATIENT.MANAGE");
            Add(options, FamilyManage, "PATIENT.FAMILY_MANAGE");
            Add(options, RepresentativeManage, "PATIENT.REPRESENTATIVE_MANAGE");
            Add(options, InsuranceManage, "INSURANCE.MANAGE");
            Add(options, ClinicalRead, "CLINICAL.READ", "CLINICAL.MANAGE");
            Add(options, ClinicalManage, "CLINICAL.MANAGE");
        });
    }

    private static void Add(AuthorizationOptions options, string name, params string[] permissions) =>
        options.AddPolicy(name, policy => policy.RequireAuthenticatedUser()
            .RequireAssertion(context => permissions.Any(permission => HasPermission(context, permission))));

    private static bool HasPermission(AuthorizationHandlerContext context, string permission)
    {
        if (context.Resource is not HttpContext http ||
            http.Items[typeof(AccessSnapshot).FullName!] is not AccessSnapshot access) return false;
        var selected = http.Request.Headers["X-Organization-Id"].FirstOrDefault();
        if (!Guid.TryParse(selected, out var organizationId)) return false;
        var routeOrganization = http.Request.RouteValues["organizationId"]?.ToString();
        if (!string.IsNullOrWhiteSpace(routeOrganization) &&
            (!Guid.TryParse(routeOrganization, out var routeOrganizationId) || routeOrganizationId != organizationId)) return false;
        return access.Organizations.Any(x => x.OrganizationId == organizationId &&
            x.Permissions.Contains(permission, StringComparer.Ordinal));
    }
}