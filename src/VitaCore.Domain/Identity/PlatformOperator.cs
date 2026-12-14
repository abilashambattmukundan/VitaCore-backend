using VitaCore.Domain.Common;
namespace VitaCore.Domain.Identity;
/// <summary>Global SaaS operator identity, separate from tenant memberships.</summary>
public sealed class PlatformOperator : Entity
{
    private PlatformOperator() { }
    public PlatformOperator(string issuerTenantId,string subjectObjectId,string roleCode="PLATFORM_OWNER")
    {
        if(string.IsNullOrWhiteSpace(issuerTenantId)||string.IsNullOrWhiteSpace(subjectObjectId)) throw new ArgumentException("Issuer tenant and subject are required.");
        if(string.IsNullOrWhiteSpace(roleCode)) throw new ArgumentException("Role code is required.",nameof(roleCode));
        IssuerTenantId=issuerTenantId.Trim(); SubjectObjectId=subjectObjectId.Trim(); RoleCode=roleCode.Trim().ToUpperInvariant();
    }
    public string IssuerTenantId { get; private set; } = string.Empty;
    public string SubjectObjectId { get; private set; } = string.Empty;
    public string RoleCode { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    public void Deactivate() { IsActive=false; MarkUpdated(); }
    public void Activate() { IsActive=true; MarkUpdated(); }
}
