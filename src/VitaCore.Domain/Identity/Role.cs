using VitaCore.Domain.Common;
namespace VitaCore.Domain.Identity;
public sealed class Role : Entity
{
    private Role() { }
    public Role(Guid organizationId,string code,string name) { if(organizationId==Guid.Empty||string.IsNullOrWhiteSpace(code)||string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Organization, role code and name are required."); OrganizationId=organizationId; Code=code.Trim().ToUpperInvariant(); Name=name.Trim(); }
    public Guid OrganizationId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
}
