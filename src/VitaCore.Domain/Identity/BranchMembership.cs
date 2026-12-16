using VitaCore.Domain.Common;
namespace VitaCore.Domain.Identity;
public sealed class BranchMembership : Entity
{
    private BranchMembership() { }
    public BranchMembership(Guid organizationMembershipId,Guid branchId) { if(organizationMembershipId==Guid.Empty||branchId==Guid.Empty) throw new ArgumentException("Membership and branch are required."); OrganizationMembershipId=organizationMembershipId; BranchId=branchId; }
    public Guid OrganizationMembershipId { get; private set; }
    public Guid BranchId { get; private set; }
    public bool IsActive { get; private set; } = true;
    public void Revoke() { IsActive=false; MarkUpdated(); }
    public void Grant() { IsActive=true; MarkUpdated(); }
}
