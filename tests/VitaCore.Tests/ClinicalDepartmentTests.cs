using VitaCore.Domain.Clinical;
using Xunit;

namespace VitaCore.Tests;

public sealed class ClinicalDepartmentTests
{
    [Fact]
    public void Department_normalizes_code_and_requires_display_name()
    {
        var department = new ClinicalDepartment(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "lab", "Laboratory");
        Assert.Equal("LAB", department.DepartmentCode);
        Assert.True(department.IsActive);
        Assert.Throws<ArgumentException>(() => new ClinicalDepartment(Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), " ", "Laboratory"));
    }

    [Fact]
    public void Department_membership_revocation_and_reactivation_are_attributed()
    {
        var membership = new ClinicalDepartmentMembership(Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var revoker = Guid.NewGuid();
        membership.Revoke(revoker);
        Assert.False(membership.IsActive);
        Assert.Equal(revoker, membership.RevokedByIdentityId);
        Assert.NotNull(membership.RevokedAtUtc);
        Assert.Throws<InvalidOperationException>(() => membership.Revoke(Guid.NewGuid()));

        var reactivator = Guid.NewGuid();
        membership.Reactivate(reactivator);
        Assert.True(membership.IsActive);
        Assert.Equal(reactivator, membership.GrantedByIdentityId);
        Assert.Null(membership.RevokedByIdentityId);
        Assert.Null(membership.RevokedAtUtc);
    }
}
