using VitaCore.Domain.Common;

namespace VitaCore.Domain.Patients;

/// <summary>
/// Records a patient's authorization for a defined purpose and data scope.
/// Revocation is retained as an auditable state change; raw identity numbers or
/// identity-provider credentials must never be stored in this record.
/// </summary>
public sealed class PatientConsent : Entity
{
    private PatientConsent() { }

    public PatientConsent(Guid organizationId, Guid patientId, string scopeCode,
        string purposeCode, DateTimeOffset? expiresAtUtc, string? evidenceReference)
    {
        if (organizationId == Guid.Empty || patientId == Guid.Empty)
            throw new ArgumentException("Organization and patient are required.");
        if (string.IsNullOrWhiteSpace(scopeCode) || string.IsNullOrWhiteSpace(purposeCode))
            throw new ArgumentException("Consent scope and purpose are required.");
        if (expiresAtUtc is not null && expiresAtUtc <= DateTimeOffset.UtcNow)
            throw new ArgumentException("Consent expiry must be in the future.", nameof(expiresAtUtc));

        OrganizationId = organizationId;
        PatientId = patientId;
        ScopeCode = scopeCode.Trim().ToUpperInvariant();
        PurposeCode = purposeCode.Trim().ToUpperInvariant();
        GrantedAtUtc = DateTimeOffset.UtcNow;
        ExpiresAtUtc = expiresAtUtc;
        EvidenceReference = string.IsNullOrWhiteSpace(evidenceReference) ? null : evidenceReference.Trim();
    }

    public Guid OrganizationId { get; private set; }
    public Guid PatientId { get; private set; }
    public string ScopeCode { get; private set; } = string.Empty;
    public string PurposeCode { get; private set; } = string.Empty;
    public DateTimeOffset GrantedAtUtc { get; private set; }
    public DateTimeOffset? ExpiresAtUtc { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }
    public string? EvidenceReference { get; private set; }
    public bool IsEffective(DateTimeOffset now) =>
        RevokedAtUtc is null && (ExpiresAtUtc is null || ExpiresAtUtc > now);

    public void Revoke(DateTimeOffset? revokedAtUtc = null)
    {
        if (RevokedAtUtc is not null) return;
        RevokedAtUtc = revokedAtUtc ?? DateTimeOffset.UtcNow;
        MarkUpdated(RevokedAtUtc);
    }
}
