using VitaCore.Domain.Common;
namespace VitaCore.Domain.Identity;
public sealed class OrganizationMembership : Entity
{
    private OrganizationMembership() { }
    public OrganizationMembership(Guid externalIdentityId,Guid organizationId,Guid roleId) { if(externalIdentityId==Guid.Empty||organizationId==Guid.Empty||roleId==Guid.Empty) throw new ArgumentException("Identity, organization and role are required."); ExternalIdentityId=externalIdentityId; OrganizationId=organizationId; RoleId=roleId; }
    public Guid ExternalIdentityId { get; private set; }
    public Guid OrganizationId { get; private set; }
    public Guid RoleId { get; private set; }
    public bool IsActive { get; private set; } = true;
    public void Deactivate() { IsActive=false; MarkUpdated(); }
    public void Activate() { IsActive=true; MarkUpdated(); }
    public void ChangeRole(Guid roleId) { if(roleId==Guid.Empty) throw new ArgumentException("Role required.",nameof(roleId)); RoleId=roleId; MarkUpdated(); }
}
