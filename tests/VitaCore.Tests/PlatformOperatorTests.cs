using VitaCore.Domain.Identity;
using Xunit;
namespace VitaCore.Tests;
public sealed class PlatformOperatorTests
{
    [Fact]
    public void Constructor_normalizes_role_code()
    {
        var platformOperator=new PlatformOperator("tenant-id","subject-id","platform_owner");
        Assert.Equal("PLATFORM_OWNER",platformOperator.RoleCode);
        Assert.True(platformOperator.IsActive);
    }
    [Fact]
    public void Deactivate_and_activate_control_operator_access()
    {
        var platformOperator=new PlatformOperator("tenant-id","subject-id");
        platformOperator.Deactivate();
        Assert.False(platformOperator.IsActive);
        platformOperator.Activate();
        Assert.True(platformOperator.IsActive);
    }
}
