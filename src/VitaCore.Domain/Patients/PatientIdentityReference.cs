using VitaCore.Domain.Common;

namespace VitaCore.Domain.Patients;

/// <summary>
/// Opaque reference to an identity provider. Never stores a national identity number,
/// document image, biometric, access token or identity-provider credential.
/// Only a trusted provider integration may transition a reference to VERIFIED.
/// </summary>
public sealed class PatientIdentityReference : Entity
{
    private PatientIdentityReference() { }
    public PatientIdentityReference(Guid organizationId, Guid patientId, string providerCode,
        string providerSubjectReference, string verificationRequestReference)
    {
        if (organizationId == Guid.Empty || patientId == Guid.Empty) throw new ArgumentException("Organization and patient are required.");
        if (string.IsNullOrWhiteSpace(providerCode) || string.IsNullOrWhiteSpace(providerSubjectReference) ||
            string.IsNullOrWhiteSpace(verificationRequestReference))
            throw new ArgumentException("Provider and opaque references are required.");
        OrganizationId = organizationId;
        PatientId = patientId;
        ProviderCode = providerCode.Trim().ToUpperInvariant();
        ProviderSubjectReference = providerSubjectReference.Trim();
        VerificationRequestReference = verificationRequestReference.Trim();
        VerificationStatus = "PENDING";
    }
    public Guid OrganizationId { get; private set; }
    public Guid PatientId { get; private set; }
    public string ProviderCode { get; private set; } = string.Empty;
    public string ProviderSubjectReference { get; private set; } = string.Empty;
    public string VerificationRequestReference { get; private set; } = string.Empty;
    public string VerificationStatus { get; private set; } = "PENDING";
    public DateTimeOffset? VerifiedAtUtc { get; private set; }
    public string? ProviderTransactionReference { get; private set; }
}
