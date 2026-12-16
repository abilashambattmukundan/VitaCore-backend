using VitaCore.Application.Identity;
namespace VitaCore.Api.Identity;
public sealed class HttpCurrentUserContext(IHttpContextAccessor accessor) : ICurrentUserContext
{
    private const string OrganizationHeader="X-Organization-Id";
    private const string BranchHeader="X-Branch-Id";
    private HttpContext? Context=>accessor.HttpContext;
    public AccessSnapshot? Access=>Context?.Items[typeof(AccessSnapshot).FullName!] as AccessSnapshot;
    public OrganizationAccess? SelectedOrganization
    {
        get { var access=Access; if(access is null)return null; var raw=Context?.Request.Headers[OrganizationHeader].FirstOrDefault(); if(string.IsNullOrWhiteSpace(raw))return access.Organizations.Count==1?access.Organizations[0]:null; return Guid.TryParse(raw,out var id)?access.Organizations.SingleOrDefault(x=>x.OrganizationId==id):null; }
    }
    public BranchAccess? SelectedBranch
    {
        get { var organization=SelectedOrganization; if(organization is null)return null; var raw=Context?.Request.Headers[BranchHeader].FirstOrDefault(); return Guid.TryParse(raw,out var id)?organization.Branches.SingleOrDefault(x=>x.BranchId==id):null; }
    }
}
