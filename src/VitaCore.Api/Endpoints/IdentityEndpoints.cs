using VitaCore.Application.Identity;
namespace VitaCore.Api.Endpoints;
public static class IdentityEndpoints
{
    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/v1/identity").WithTags("Identity").RequireAuthorization();
        group.MapGet("/me",(ICurrentUserContext current)=>
        {
            var access=current.Access; if(access is null)return Results.Unauthorized();
            var organizations=access.Organizations.Select(x=>new IdentityOrganizationResponse(x.OrganizationId,x.OrganizationName,x.OrganizationSlug,x.MembershipId,x.RoleCode,x.RoleName,x.Permissions,x.Branches.Select(b=>new IdentityBranchResponse(b.BranchId,b.Name,b.Code)).ToArray())).ToArray();
            return Results.Ok(new IdentityMeResponse(access.IdentityId,access.IssuerTenantId,access.DisplayName,access.Email,organizations,current.SelectedOrganization?.OrganizationId,current.SelectedBranch?.BranchId));
        }).WithName("GetCurrentIdentity").Produces<IdentityMeResponse>();
        return endpoints;
    }
}
