using VitaCore.Domain.Identity;
using Xunit;
namespace VitaCore.Tests;
public sealed class MembershipTests
{
    [Fact]
    public void Deactivated_membership_is_not_active()
    {
        var membership=new OrganizationMembership(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid());
        membership.Deactivate();
        Assert.False(membership.IsActive);
        Assert.NotNull(membership.UpdatedAtUtc);
    }
    [Fact]
    public void Role_change_rejects_empty_role_id()
    {
        var membership=new OrganizationMembership(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid());
        Assert.Throws<ArgumentException>(()=>membership.ChangeRole(Guid.Empty));
    }
}
