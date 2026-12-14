using Microsoft.EntityFrameworkCore;
using VitaCore.Application.Identity;
using VitaCore.Infrastructure.Persistence;
namespace VitaCore.Infrastructure.Identity;
public sealed class CurrentAccessResolver(VitaCoreDbContext db) : ICurrentAccessResolver
{
    public async Task<AccessSnapshot?> ResolveAsync(string issuerTenantId,string subjectObjectId,CancellationToken cancellationToken)
    {
        var identity=await db.ExternalIdentities.AsNoTracking().SingleOrDefaultAsync(x=>x.IssuerTenantId==issuerTenantId&&x.SubjectObjectId==subjectObjectId&&x.IsActive,cancellationToken);
        if(identity is null)return null;
        var memberships=await (from membership in db.OrganizationMemberships.AsNoTracking()
            join organization in db.Organizations.AsNoTracking() on membership.OrganizationId equals organization.Id
            join role in db.Roles.AsNoTracking() on membership.RoleId equals role.Id
            where membership.ExternalIdentityId==identity.Id&&membership.IsActive&&organization.IsActive&&role.OrganizationId==organization.Id
            select new{Membership=membership,Organization=organization,Role=role}).ToListAsync(cancellationToken);
        var result=new List<OrganizationAccess>(memberships.Count);
        foreach(var item in memberships)
        {
            var permissions=await (from link in db.RolePermissions.AsNoTracking()
                join permission in db.Permissions.AsNoTracking() on link.PermissionId equals permission.Id
                where link.RoleId==item.Role.Id select permission.Code).OrderBy(x=>x).ToListAsync(cancellationToken);
            var branches=await (from link in db.BranchMemberships.AsNoTracking()
                join branch in db.Branches.AsNoTracking() on link.BranchId equals branch.Id
                where link.OrganizationMembershipId==item.Membership.Id&&link.IsActive&&branch.IsActive&&branch.OrganizationId==item.Organization.Id
                orderby branch.Name select new BranchAccess(branch.Id,branch.Name,branch.Code)).ToListAsync(cancellationToken);
            result.Add(new OrganizationAccess(item.Organization.Id,item.Organization.Name,item.Organization.Slug,item.Membership.Id,item.Role.Id,item.Role.Code,item.Role.Name,permissions,branches));
        }
        return new AccessSnapshot(identity.Id,identity.IssuerTenantId,identity.SubjectObjectId,identity.DisplayName,identity.Email,result);
    }
}
