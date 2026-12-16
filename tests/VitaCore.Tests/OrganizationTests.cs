using VitaCore.Domain.Organizations;
using Xunit;
namespace VitaCore.Tests;
public sealed class OrganizationTests
{
    [Fact]
    public void Constructor_normalizes_slug_and_preserves_name()
    {
        var organization=new Organization(" North Clinic ","NORTH-CLINIC");
        Assert.Equal("North Clinic",organization.Name);
        Assert.Equal("north-clinic",organization.Slug);
        Assert.True(organization.IsActive);
    }
    [Fact]
    public void Constructor_rejects_empty_slug()
    {
        Assert.Throws<ArgumentException>(()=>new Organization("North Clinic"," "));
    }
}
