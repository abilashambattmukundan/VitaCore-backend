using VitaCore.Domain.Common;

namespace VitaCore.Domain.Patients;

/// <summary>Explicit, scoped authority for one patient to represent another; family membership alone never grants access.</summary>
public sealed class PatientRepresentativeAuthorization : Entity
{
    private PatientRepresentativeAuthorization() { }
    public PatientRepresentativeAuthorization(Guid organizationId, Guid patientId, Guid representativePatientId,
        string authorityCode, string scopeCode, DateTimeOffset? expiresAtUtc, string evidenceReference)
    {
        if (organizationId == Guid.Empty || patientId == Guid.Empty || representativePatientId == Guid.Empty ||
            patientId == representativePatientId) throw new ArgumentException("A distinct patient and representative are required.");
        if (string.IsNullOrWhiteSpace(authorityCode) || string.IsNullOrWhiteSpace(scopeCode) ||
            string.IsNullOrWhiteSpace(evidenceReference)) throw new ArgumentException("Authority, scope and evidence reference are required.");
        if (expiresAtUtc is not null && expiresAtUtc <= DateTimeOffset.UtcNow)
            throw new ArgumentException("Expiry must be in the future.");
        OrganizationId = organizationId;
        PatientId = patientId;
        RepresentativePatientId = representativePatientId;
        AuthorityCode = authorityCode.Trim().ToUpperInvariant();
        ScopeCode = scopeCode.Trim().ToUpperInvariant();
        EvidenceReference = evidenceReference.Trim();
        GrantedAtUtc = DateTimeOffset.UtcNow;
        ExpiresAtUtc = expiresAtUtc;
    }
    public Guid OrganizationId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid RepresentativePatientId { get; private set; }
    public string AuthorityCode { get; private set; } = string.Empty;
    public string ScopeCode { get; private set; } = string.Empty;
    public string EvidenceReference { get; private set; } = string.Empty;
    public DateTimeOffset GrantedAtUtc { get; private set; }
    public DateTimeOffset? ExpiresAtUtc { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }
    public bool IsEffective(DateTimeOffset now) => RevokedAtUtc is null && (ExpiresAtUtc is null || ExpiresAtUtc > now);
    public void Revoke() { if (RevokedAtUtc is null) { RevokedAtUtc = DateTimeOffset.UtcNow; MarkUpdated(RevokedAtUtc); } }
}
