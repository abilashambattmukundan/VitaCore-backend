using VitaCore.Domain.Common;

namespace VitaCore.Domain.Patients;

/// <summary>
/// Coverage metadata only. The external reference must be a token from an approved
/// insurer/vault integration, never a raw policy number, member ID or card number.
/// Exactly one of PatientId (individual) or FamilyId (shared family) is supplied.
/// </summary>
public sealed class InsuranceCoverage : Entity
{
    private InsuranceCoverage() { }
    public InsuranceCoverage(Guid organizationId, Guid? patientId, Guid? familyId, string coverageOrder,
        string payerCode, string coverageVaultReference, DateOnly effectiveFrom, DateOnly? effectiveTo)
    {
        if (organizationId == Guid.Empty || (patientId is null) == (familyId is null))
            throw new ArgumentException("Specify exactly one individual patient or family coverage owner.");
        if (string.IsNullOrWhiteSpace(coverageOrder) || string.IsNullOrWhiteSpace(payerCode) ||
            string.IsNullOrWhiteSpace(coverageVaultReference))
            throw new ArgumentException("Coverage order, payer and tokenized vault reference are required.");
        if (effectiveTo is not null && effectiveTo < effectiveFrom) throw new ArgumentException("Coverage end precedes start.");
        var order = coverageOrder.Trim().ToUpperInvariant();
        if (order is not ("PRIMARY" or "SECONDARY" or "TERTIARY")) throw new ArgumentException("Coverage order must be PRIMARY, SECONDARY or TERTIARY.");
        OrganizationId = organizationId;
        PatientId = patientId;
        FamilyId = familyId;
        CoverageOrder = order;
        PayerCode = payerCode.Trim().ToUpperInvariant();
        CoverageVaultReference = coverageVaultReference.Trim();
        EffectiveFrom = effectiveFrom;
        EffectiveTo = effectiveTo;
        VerificationStatus = "PENDING";
    }
    public Guid OrganizationId { get; private set; }
    public Guid? PatientId { get; private set; }
    public Guid? FamilyId { get; private set; }
    public string CoverageOrder { get; private set; } = string.Empty;
    public string PayerCode { get; private set; } = string.Empty;
    public string CoverageVaultReference { get; private set; } = string.Empty;
    public DateOnly EffectiveFrom { get; private set; }
    public DateOnly? EffectiveTo { get; private set; }
    public string VerificationStatus { get; private set; } = "PENDING";
}
