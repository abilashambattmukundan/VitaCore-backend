using VitaCore.Domain.Common;
namespace VitaCore.Domain.Identity;
/// <summary>Maps a validated OIDC subject to a local identity. Email is never an authorization key.</summary>
public sealed class ExternalIdentity : Entity
{
    private ExternalIdentity() { }
    public ExternalIdentity(string issuerTenantId,string subjectObjectId,string? displayName,string? email) { if(string.IsNullOrWhiteSpace(issuerTenantId)||string.IsNullOrWhiteSpace(subjectObjectId)) throw new ArgumentException("Issuer tenant and subject are required."); IssuerTenantId=issuerTenantId; SubjectObjectId=subjectObjectId; DisplayName=displayName?.Trim(); Email=email?.Trim(); }
    public string IssuerTenantId { get; private set; } = string.Empty;
    public string SubjectObjectId { get; private set; } = string.Empty;
    public string? DisplayName { get; private set; }
    public string? Email { get; private set; }
    public bool IsActive { get; private set; } = true;
    public void Deactivate() { IsActive=false; MarkUpdated(); }
}
