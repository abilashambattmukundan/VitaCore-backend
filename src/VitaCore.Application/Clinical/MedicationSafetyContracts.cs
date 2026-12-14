namespace VitaCore.Application.Clinical;

public sealed record MedicationSafetyAllergyInput(
    string SubstanceDisplay, string? SubstanceCodeSystem, string? SubstanceCode,
    string Reaction, string SeverityCode, string VerificationStatusCode);

public sealed record MedicationSafetyMedicationInput(
    string MedicationDisplay, string? MedicationCodeSystem, string? MedicationCode,
    string StatusCode, string? Dose, string? Route, string? Frequency);

public sealed record MedicationSafetyAssessmentInput(
    Guid OrganizationId, Guid BranchId, Guid PatientId, Guid OrderId, Guid RequestedByIdentityId,
    string MedicationDisplay, string? MedicationCodeSystem, string? MedicationCode,
    string? Dose, string? DoseUnit, string? RouteCode, string? FrequencyCode,
    string? Duration, decimal? Quantity, string? QuantityUnit,
    string AllergyReconciliationStatusCode, string MedicationReconciliationStatusCode,
    IReadOnlyList<MedicationSafetyAllergyInput> ActiveAllergies,
    IReadOnlyList<MedicationSafetyMedicationInput> CurrentMedications);

public sealed record MedicationSafetyAssessmentOutcome(
    string StatusCode, string? AssessmentReference, string? ReasonCode, string? Message,
    string? RuleSetVersion, DateTimeOffset? AssessedAtUtc);

public interface IMedicationSafetyAssessmentProvider
{
    Task<MedicationSafetyAssessmentOutcome> AssessAsync(
        MedicationSafetyAssessmentInput input, CancellationToken cancellationToken);
}

public sealed record PrescriberPrivilegeVerificationOutcome(
    bool IsAvailable, bool IsAuthorized, string? CredentialReference, string? ReasonCode, string? Message);

public interface IPrescriberPrivilegeVerifier
{
    Task<PrescriberPrivilegeVerificationOutcome> VerifyAsync(
        Guid organizationId, Guid branchId, Guid prescriberIdentityId, CancellationToken cancellationToken);
}
