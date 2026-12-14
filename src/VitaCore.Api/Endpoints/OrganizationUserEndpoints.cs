using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VitaCore.Api.Identity;
using VitaCore.Domain.Auditing;
using VitaCore.Domain.Identity;
using VitaCore.Infrastructure.Persistence;
namespace VitaCore.Api.Endpoints;
public sealed record CreateOrganizationUserRequest(string IssuerTenantId,string SubjectObjectId,string? DisplayName,string? Email,Guid RoleId,IReadOnlyList<Guid> BranchIds);
public sealed record ChangeMembershipStatusRequest(bool IsActive);
public sealed record ChangeMembershipRoleRequest(Guid RoleId);
public static class OrganizationUserEndpoints
{
    public static IEndpointRouteBuilder MapOrganizationUserEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/v1/organizations/{organizationId:guid}/users").WithTags("Organization users").RequireAuthorization();
        group.MapGet("/",ListUsersAsync).RequireAuthorization(AuthorizationPolicies.UserRead);
        group.MapGet("/roles",ListRolesAsync).RequireAuthorization(AuthorizationPolicies.UserRead);
        group.MapPost("/",CreateUserAsync).RequireAuthorization(AuthorizationPolicies.UserManage);
        group.MapPatch("/memberships/{membershipId:guid}/status",ChangeStatusAsync).RequireAuthorization(AuthorizationPolicies.UserManage);
        group.MapPatch("/memberships/{membershipId:guid}/role",ChangeRoleAsync).RequireAuthorization(AuthorizationPolicies.UserManage);
        group.MapPut("/memberships/{membershipId:guid}/branches/{branchId:guid}",GrantBranchAsync).RequireAuthorization(AuthorizationPolicies.UserManage);
        group.MapDelete("/memberships/{membershipId:guid}/branches/{branchId:guid}",RevokeBranchAsync).RequireAuthorization(AuthorizationPolicies.UserManage);
        return endpoints;
    }
    private static bool IsSelectedOrganization(HttpContext http,Guid organizationId)
        => Guid.TryParse(http.Request.Headers["X-Organization-Id"].FirstOrDefault(),out var selected)&&selected==organizationId;
    private sealed record UserListRow(Guid MembershipId,Guid IdentityId,string? DisplayName,string? Email,bool IsActive,Guid RoleId,string RoleCode,string RoleName);
    private sealed record BranchListRow(Guid MembershipId,Guid BranchId,string BranchName,string BranchCode);

    private static async Task<IResult> ListUsersAsync(Guid organizationId,HttpContext http,VitaCore.Infrastructure.Persistence.VitaCoreDbContext db,CancellationToken ct)
    {
        if(!IsSelectedOrganization(http,organizationId)) return Results.Forbid();
        var users=await (from membership in db.OrganizationMemberships.AsNoTracking()
            join identity in db.ExternalIdentities.AsNoTracking() on membership.ExternalIdentityId equals identity.Id
            join role in db.Roles.AsNoTracking() on membership.RoleId equals role.Id
            where membership.OrganizationId==organizationId
            orderby identity.DisplayName
            select new UserListRow(membership.Id,identity.Id,identity.DisplayName,identity.Email,membership.IsActive,role.Id,role.Code,role.Name)).ToListAsync(ct);
        var membershipIds=users.Select(x=>x.MembershipId).ToArray();
        var branches=await (from link in db.BranchMemberships.AsNoTracking()
            join branch in db.Branches.AsNoTracking() on link.BranchId equals branch.Id
            where membershipIds.Contains(link.OrganizationMembershipId)&&link.IsActive&&branch.IsActive&&branch.OrganizationId==organizationId
            orderby branch.Name
            select new BranchListRow(link.OrganizationMembershipId,branch.Id,branch.Name,branch.Code)).ToListAsync(ct);
        var response=users.Select(user=>new
        {
            user.MembershipId,user.IdentityId,user.DisplayName,user.Email,user.IsActive,
            user.RoleId,user.RoleCode,user.RoleName,
            Branches=branches.Where(branch=>branch.MembershipId==user.MembershipId)
                .Select(branch=>new{branch.BranchId,branch.BranchName,branch.BranchCode}).ToArray()
        }).ToArray();
        return Results.Ok(response);
    }
    private static async Task<IResult> ListRolesAsync(Guid organizationId,HttpContext http,VitaCore.Infrastructure.Persistence.VitaCoreDbContext db,CancellationToken ct)
    {
        if(!IsSelectedOrganization(http,organizationId)) return Results.Forbid();
        return Results.Ok(await db.Roles.AsNoTracking().Where(x=>x.OrganizationId==organizationId).OrderBy(x=>x.Name).Select(x=>new{x.Id,x.Code,x.Name}).ToListAsync(ct));
    }
    private static async Task<IResult> CreateUserAsync(Guid organizationId,CreateOrganizationUserRequest request,HttpContext http,VitaCore.Infrastructure.Persistence.VitaCoreDbContext db,CancellationToken ct)
    {
        if(!IsSelectedOrganization(http,organizationId)) return Results.Forbid();
        var actor=http.User.FindFirstValue("oid"); var tenant=http.User.FindFirstValue("tid");
        if(string.IsNullOrWhiteSpace(actor)||string.IsNullOrWhiteSpace(tenant)) return Results.Forbid();
        if(string.IsNullOrWhiteSpace(request.IssuerTenantId)||string.IsNullOrWhiteSpace(request.SubjectObjectId)) return Results.ValidationProblem(new Dictionary<string,string[]>{{"identity",["Issuer tenant and subject object ID are required."]}});
        if(!string.Equals(tenant,request.IssuerTenantId,StringComparison.Ordinal)) return Results.ValidationProblem(new Dictionary<string,string[]>{{"issuerTenantId",["User must belong to the authenticated identity provider tenant."]}});
        if(request.BranchIds is null) return Results.ValidationProblem(new Dictionary<string,string[]>{{"branchIds",["Branch IDs are required; use an empty array for no branch access."]}});
        var organization=await db.Organizations.SingleOrDefaultAsync(x=>x.Id==organizationId&&x.IsActive,ct);
        if(organization is null) return Results.NotFound();
        var role=await db.Roles.SingleOrDefaultAsync(x=>x.Id==request.RoleId&&x.OrganizationId==organizationId,ct);
        if(role is null) return Results.ValidationProblem(new Dictionary<string,string[]>{{"roleId",["Role does not belong to this organization."]}});
        var branchIds=request.BranchIds.Distinct().ToArray();
        var branches=await db.Branches.Where(x=>x.OrganizationId==organizationId&&x.IsActive&&branchIds.Contains(x.Id)).Select(x=>x.Id).ToListAsync(ct);
        if(branches.Count!=branchIds.Length) return Results.ValidationProblem(new Dictionary<string,string[]>{{"branchIds",["One or more branches are invalid for this organization."]}});
        var identity=await db.ExternalIdentities.SingleOrDefaultAsync(x=>x.IssuerTenantId==tenant&&x.SubjectObjectId==request.SubjectObjectId,ct);
        if(identity is null){identity=new ExternalIdentity(tenant,request.SubjectObjectId,request.DisplayName,request.Email);db.ExternalIdentities.Add(identity);}
        var existing=await db.OrganizationMemberships.SingleOrDefaultAsync(x=>x.ExternalIdentityId==identity.Id&&x.OrganizationId==organizationId,ct);
        if(existing is not null) return Results.Conflict(new{message="This identity already has an organization membership."});
        var membership=new OrganizationMembership(identity.Id,organizationId,role.Id);
        db.OrganizationMemberships.Add(membership);
        foreach(var branchId in branchIds) db.BranchMemberships.Add(new BranchMembership(membership.Id,branchId));
        var actorId=await ResolveActorIdAsync(db,tenant,actor,ct);
        db.AuditEvents.Add(new AuditEvent(actorId,organizationId,"USER_MEMBERSHIP_CREATED","OrganizationMembership",membership.Id.ToString(),"SUCCESS",http.TraceIdentifier));
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/organizations/{organizationId}/users/{identity.Id}",new{membershipId=membership.Id,identityId=identity.Id});
    }
    private static async Task<IResult> ChangeStatusAsync(Guid organizationId,Guid membershipId,ChangeMembershipStatusRequest request,HttpContext http,VitaCore.Infrastructure.Persistence.VitaCoreDbContext db,CancellationToken ct)
    {
        if(!IsSelectedOrganization(http,organizationId)) return Results.Forbid();
        var membership=await db.OrganizationMemberships.SingleOrDefaultAsync(x=>x.Id==membershipId&&x.OrganizationId==organizationId,ct);
        if(membership is null)return Results.NotFound();
        if(request.IsActive)membership.Activate();else membership.Deactivate();
        await AddAuditAsync(db,http,organizationId,"USER_MEMBERSHIP_STATUS_CHANGED","OrganizationMembership",membership.Id);
        await db.SaveChangesAsync(ct); return Results.NoContent();
    }
    private static async Task<IResult> ChangeRoleAsync(Guid organizationId,Guid membershipId,ChangeMembershipRoleRequest request,HttpContext http,VitaCore.Infrastructure.Persistence.VitaCoreDbContext db,CancellationToken ct)
    {
        if(!IsSelectedOrganization(http,organizationId)) return Results.Forbid();
        var membership=await db.OrganizationMemberships.SingleOrDefaultAsync(x=>x.Id==membershipId&&x.OrganizationId==organizationId,ct);
        if(membership is null)return Results.NotFound();
        if(!await db.Roles.AnyAsync(x=>x.Id==request.RoleId&&x.OrganizationId==organizationId,ct))return Results.ValidationProblem(new Dictionary<string,string[]>{{"roleId",["Role does not belong to this organization."]}});
        membership.ChangeRole(request.RoleId);
        await AddAuditAsync(db,http,organizationId,"USER_ROLE_CHANGED","OrganizationMembership",membership.Id);
        await db.SaveChangesAsync(ct); return Results.NoContent();
    }
    private static async Task<IResult> GrantBranchAsync(Guid organizationId,Guid membershipId,Guid branchId,HttpContext http,VitaCore.Infrastructure.Persistence.VitaCoreDbContext db,CancellationToken ct)
    {
        if(!IsSelectedOrganization(http,organizationId)) return Results.Forbid();
        var membership=await db.OrganizationMemberships.SingleOrDefaultAsync(x=>x.Id==membershipId&&x.OrganizationId==organizationId,ct);
        if(membership is null)return Results.NotFound();
        if(!await db.Branches.AnyAsync(x=>x.Id==branchId&&x.OrganizationId==organizationId&&x.IsActive,ct))return Results.NotFound();
        var grant=await db.BranchMemberships.SingleOrDefaultAsync(x=>x.OrganizationMembershipId==membershipId&&x.BranchId==branchId,ct);
        if(grant is null)db.BranchMemberships.Add(new BranchMembership(membershipId,branchId));else grant.Grant();
        await AddAuditAsync(db,http,organizationId,"USER_BRANCH_GRANTED","BranchMembership",membershipId);
        await db.SaveChangesAsync(ct); return Results.NoContent();
    }
    private static async Task<IResult> RevokeBranchAsync(Guid organizationId,Guid membershipId,Guid branchId,HttpContext http,VitaCore.Infrastructure.Persistence.VitaCoreDbContext db,CancellationToken ct)
    {
        if(!IsSelectedOrganization(http,organizationId)) return Results.Forbid();
        var grant=await (from link in db.BranchMemberships join membership in db.OrganizationMemberships on link.OrganizationMembershipId equals membership.Id where membership.Id==membershipId&&membership.OrganizationId==organizationId&&link.BranchId==branchId select link).SingleOrDefaultAsync(ct);
        if(grant is null)return Results.NotFound();
        grant.Revoke(); await AddAuditAsync(db,http,organizationId,"USER_BRANCH_REVOKED","BranchMembership",grant.Id);
        await db.SaveChangesAsync(ct); return Results.NoContent();
    }
    private static async Task<Guid?> ResolveActorIdAsync(VitaCore.Infrastructure.Persistence.VitaCoreDbContext db,string tenant,string subject,CancellationToken ct)
        => await db.ExternalIdentities.Where(x=>x.IssuerTenantId==tenant&&x.SubjectObjectId==subject).Select(x=>(Guid?)x.Id).SingleOrDefaultAsync(ct);
    private static async Task AddAuditAsync(VitaCore.Infrastructure.Persistence.VitaCoreDbContext db,HttpContext http,Guid organizationId,string action,string resource,Guid id)
    {
        var tenant=http.User.FindFirstValue("tid");var subject=http.User.FindFirstValue("oid");
        var actor=tenant is null||subject is null?null:await ResolveActorIdAsync(db,tenant,subject,http.RequestAborted);
        db.AuditEvents.Add(new VitaCore.Domain.Auditing.AuditEvent(actor,organizationId,action,resource,id.ToString(),"SUCCESS",http.TraceIdentifier));
    }
}
