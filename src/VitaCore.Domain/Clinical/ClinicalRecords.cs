using VitaCore.Domain.Common;

namespace VitaCore.Domain.Clinical;

public static class ClinicalEncounterStatuses
{
    public const string InProgress = "IN_PROGRESS";
    public const string Completed = "COMPLETED";
    public const string Cancelled = "CANCELLED";
}

public sealed class ClinicalEncounter : Entity
{
    private ClinicalEncounter() { }
    public ClinicalEncounter(Guid organizationId, Guid branchId, Guid patientId, string encounterNumber,
        string encounterType, string reason, DateTimeOffset occurredAtUtc)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || patientId == Guid.Empty)
            throw new ArgumentException("Organization, branch and patient are required.");
        if (string.IsNullOrWhiteSpace(encounterNumber) || encounterNumber.Length > 40)
            throw new ArgumentException("Encounter number is required and must not exceed 40 characters.");
        if (string.IsNullOrWhiteSpace(encounterType) || encounterType.Length > 60)
            throw new ArgumentException("Encounter type is required and must not exceed 60 characters.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 500)
            throw new ArgumentException("Encounter reason is required and must not exceed 500 characters.");
        if (occurredAtUtc > DateTimeOffset.UtcNow.AddMinutes(5))
            throw new ArgumentException("Encounter time cannot be in the future.");
        OrganizationId = organizationId; BranchId = branchId; PatientId = patientId;
        EncounterNumber = encounterNumber.Trim().ToUpperInvariant();
        EncounterType = encounterType.Trim().ToUpperInvariant(); Reason = reason.Trim();
        OccurredAtUtc = occurredAtUtc; StatusCode = ClinicalEncounterStatuses.InProgress;
    }
    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid PatientId { get; private set; }
    public string EncounterNumber { get; private set; } = string.Empty;
    public string EncounterType { get; private set; } = string.Empty;
    public string Reason { get; private set; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; private set; }
    public string StatusCode { get; private set; } = ClinicalEncounterStatuses.InProgress;
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public DateTimeOffset? CancelledAtUtc { get; private set; }
    public void Complete(DateTimeOffset? now = null)
    {
        if (StatusCode != ClinicalEncounterStatuses.InProgress) throw new InvalidOperationException("Only an in-progress encounter can be completed.");
        StatusCode = ClinicalEncounterStatuses.Completed; CompletedAtUtc = now ?? DateTimeOffset.UtcNow; MarkUpdated(CompletedAtUtc);
    }
    public void Cancel(DateTimeOffset? now = null)
    {
        if (StatusCode != ClinicalEncounterStatuses.InProgress) throw new InvalidOperationException("Only an in-progress encounter can be cancelled.");
        StatusCode = ClinicalEncounterStatuses.Cancelled; CancelledAtUtc = now ?? DateTimeOffset.UtcNow; MarkUpdated(CancelledAtUtc);
    }
}

public sealed class ClinicalObservation : Entity
{
    private ClinicalObservation() { }
    public ClinicalObservation(Guid organizationId, Guid encounterId, Guid recordedByIdentityId,
        string code, string display, decimal? numericValue, string? textValue, string? unit, DateTimeOffset effectiveAtUtc)
    {
        if (organizationId == Guid.Empty || encounterId == Guid.Empty || recordedByIdentityId == Guid.Empty) throw new ArgumentException("Organization, encounter and recorder are required.");
        if (string.IsNullOrWhiteSpace(code) || code.Length > 80 || string.IsNullOrWhiteSpace(display) || display.Length > 160)
            throw new ArgumentException("Observation code and display are required within their limits.");
        if (numericValue.HasValue == !string.IsNullOrWhiteSpace(textValue)) throw new ArgumentException("Provide exactly one numeric value or text value.");
        if (textValue?.Length > 500 || unit?.Length > 40) throw new ArgumentException("Observation text or unit exceeds its maximum length.");
        OrganizationId = organizationId; EncounterId = encounterId; RecordedByIdentityId = recordedByIdentityId;
        Code = code.Trim().ToUpperInvariant(); Display = display.Trim(); NumericValue = numericValue;
        TextValue = Normalize(textValue); Unit = Normalize(unit); EffectiveAtUtc = effectiveAtUtc;
    }
    public Guid OrganizationId { get; private set; }
    public Guid EncounterId { get; private set; }
    public Guid RecordedByIdentityId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Display { get; private set; } = string.Empty;
    public decimal? NumericValue { get; private set; }
    public string? TextValue { get; private set; }
    public string? Unit { get; private set; }
    public DateTimeOffset EffectiveAtUtc { get; private set; }
    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed class ClinicalNote : Entity
{
    private ClinicalNote() { }
    public ClinicalNote(Guid organizationId, Guid encounterId, Guid authoredByIdentityId,
        string noteType, string? subjective, string? objective, string? assessment, string? plan)
    {
        if (organizationId == Guid.Empty || encounterId == Guid.Empty || authoredByIdentityId == Guid.Empty) throw new ArgumentException("Organization, encounter and author are required.");
        if (string.IsNullOrWhiteSpace(noteType) || noteType.Length > 60) throw new ArgumentException("Note type is required and must not exceed 60 characters.");
        ValidateContent(subjective, objective, assessment, plan);
        OrganizationId = organizationId; EncounterId = encounterId; AuthoredByIdentityId = authoredByIdentityId;
        NoteType = noteType.Trim().ToUpperInvariant(); Subjective = Normalize(subjective);
        Objective = Normalize(objective); Assessment = Normalize(assessment); Plan = Normalize(plan); StatusCode = "DRAFT";
    }
    public Guid OrganizationId { get; private set; }
    public Guid EncounterId { get; private set; }
    public Guid AuthoredByIdentityId { get; private set; }
    public Guid? SignedByIdentityId { get; private set; }
    public string NoteType { get; private set; } = string.Empty;
    public string? Subjective { get; private set; }
    public string? Objective { get; private set; }
    public string? Assessment { get; private set; }
    public string? Plan { get; private set; }
    public string StatusCode { get; private set; } = "DRAFT";
    public DateTimeOffset? SignedAtUtc { get; private set; }
    public void UpdateDraft(string? subjective, string? objective, string? assessment, string? plan)
    {
        if (StatusCode != "DRAFT") throw new InvalidOperationException("Signed notes cannot be edited.");
        ValidateContent(subjective, objective, assessment, plan);
        Subjective = Normalize(subjective); Objective = Normalize(objective); Assessment = Normalize(assessment); Plan = Normalize(plan); MarkUpdated();
    }
    public void Sign(Guid signerIdentityId, DateTimeOffset? now = null)
    {
        if (StatusCode != "DRAFT") throw new InvalidOperationException("Only a draft note can be signed.");
        if (signerIdentityId == Guid.Empty) throw new ArgumentException("A verified signer is required.");
        if (string.IsNullOrWhiteSpace(Subjective) && string.IsNullOrWhiteSpace(Objective) && string.IsNullOrWhiteSpace(Assessment) && string.IsNullOrWhiteSpace(Plan))
            throw new InvalidOperationException("A clinical note must contain documentation before signing.");
        SignedByIdentityId = signerIdentityId; SignedAtUtc = now ?? DateTimeOffset.UtcNow;
        StatusCode = "SIGNED"; MarkUpdated(SignedAtUtc);
    }
    private static void ValidateContent(params string?[] sections)
    {
        if (sections.Any(x => x?.Length > 20000)) throw new ArgumentException("Each clinical note section must not exceed 20,000 characters.");
    }
    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed class ClinicalDiagnosis : Entity
{
    private ClinicalDiagnosis() { }
    public ClinicalDiagnosis(Guid organizationId, Guid encounterId, Guid recordedByIdentityId,
        string codingSystem, string code, string display, string categoryCode, bool isPrimary)
    {
        if (organizationId == Guid.Empty || encounterId == Guid.Empty || recordedByIdentityId == Guid.Empty) throw new ArgumentException("Organization, encounter and author are required.");
        if (string.IsNullOrWhiteSpace(codingSystem) || codingSystem.Length > 60 || string.IsNullOrWhiteSpace(code) || code.Length > 80 ||
            string.IsNullOrWhiteSpace(display) || display.Length > 240 || string.IsNullOrWhiteSpace(categoryCode) || categoryCode.Length > 40)
            throw new ArgumentException("Diagnosis coding system, code, display and category are required within their limits.");
        OrganizationId = organizationId; EncounterId = encounterId; RecordedByIdentityId = recordedByIdentityId;
        CodingSystem = codingSystem.Trim().ToUpperInvariant(); Code = code.Trim().ToUpperInvariant();
        Display = display.Trim(); CategoryCode = categoryCode.Trim().ToUpperInvariant(); IsPrimary = isPrimary;
    }
    public Guid OrganizationId { get; private set; }
    public Guid EncounterId { get; private set; }
    public Guid RecordedByIdentityId { get; private set; }
    public string CodingSystem { get; private set; } = string.Empty;
    public string Code { get; private set; } = string.Empty;
    public string Display { get; private set; } = string.Empty;
    public string CategoryCode { get; private set; } = string.Empty;
    public bool IsPrimary { get; private set; }
}

public sealed class ClinicalMedicationPlan : Entity
{
    private ClinicalMedicationPlan() { }
    public ClinicalMedicationPlan(Guid organizationId, Guid encounterId, Guid authoredByIdentityId,
        string medicationDisplay, string? medicationCode, string? dose, string? route,
        string? frequency, string? duration, decimal? quantity, string? instructions)
    {
        if (organizationId == Guid.Empty || encounterId == Guid.Empty || authoredByIdentityId == Guid.Empty) throw new ArgumentException("Organization, encounter and author are required.");
        if (string.IsNullOrWhiteSpace(medicationDisplay) || medicationDisplay.Length > 240) throw new ArgumentException("Medication display is required and must not exceed 240 characters.");
        if (medicationCode?.Length > 80 || dose?.Length > 100 || route?.Length > 80 || frequency?.Length > 100 ||
            duration?.Length > 100 || instructions?.Length > 2000) throw new ArgumentException("Medication plan fields exceed their maximum length.");
        if (quantity is < 0) throw new ArgumentException("Quantity cannot be negative.");
        OrganizationId = organizationId; EncounterId = encounterId; AuthoredByIdentityId = authoredByIdentityId;
        MedicationDisplay = medicationDisplay.Trim(); MedicationCode = Normalize(medicationCode); Dose = Normalize(dose);
        Route = Normalize(route); Frequency = Normalize(frequency); Duration = Normalize(duration);
        Quantity = quantity; Instructions = Normalize(instructions); StatusCode = "DRAFT";
    }
    public Guid OrganizationId { get; private set; }
    public Guid EncounterId { get; private set; }
    public Guid AuthoredByIdentityId { get; private set; }
    public string MedicationDisplay { get; private set; } = string.Empty;
    public string? MedicationCode { get; private set; }
    public string? Dose { get; private set; }
    public string? Route { get; private set; }
    public string? Frequency { get; private set; }
    public string? Duration { get; private set; }
    public decimal? Quantity { get; private set; }
    public string? Instructions { get; private set; }
    public string StatusCode { get; private set; } = "DRAFT";
    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
