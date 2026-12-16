using VitaCore.Domain.Identity;
using Xunit;
namespace VitaCore.Tests;
public sealed class BranchMembershipTests
{
    [Fact]
    public void Revoke_disables_branch_access()
    {
        var membership=new BranchMembership(Guid.NewGuid(),Guid.NewGuid());
        membership.Revoke();
        Assert.False(membership.IsActive);
        Assert.NotNull(membership.UpdatedAtUtc);
    }
    [Fact]
    public void Grant_reactivates_revoked_branch_access()
    {
        var membership=new BranchMembership(Guid.NewGuid(),Guid.NewGuid());
        membership.Revoke();
        membership.Grant();
        Assert.True(membership.IsActive);
        Assert.NotNull(membership.UpdatedAtUtc);
    }
}
