using VitaCore.Domain.Common;
namespace VitaCore.Domain.Organizations;
public sealed class Organization : Entity
{
    private Organization() { }
    public Organization(string name, string slug) { if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Name required.", nameof(name)); if (string.IsNullOrWhiteSpace(slug)) throw new ArgumentException("Slug required.", nameof(slug)); Name=name.Trim(); Slug=slug.Trim().ToLowerInvariant(); }
    public string Name { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    public void Deactivate() { IsActive=false; MarkUpdated(); }
    public void Activate() { IsActive=true; MarkUpdated(); }
}
