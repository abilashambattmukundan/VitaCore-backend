using VitaCore.Domain.Common;
namespace VitaCore.Domain.Organizations;
public sealed class Branch : Entity
{
    private Branch() { }
    public Branch(Guid organizationId, string name, string code) { if (organizationId==Guid.Empty) throw new ArgumentException("Organization required.", nameof(organizationId)); if (string.IsNullOrWhiteSpace(name)||string.IsNullOrWhiteSpace(code)) throw new ArgumentException("Name and code required."); OrganizationId=organizationId; Name=name.Trim(); Code=code.Trim().ToUpperInvariant(); }
    public Guid OrganizationId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Code { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    public void Deactivate() { IsActive=false; MarkUpdated(); }
}
