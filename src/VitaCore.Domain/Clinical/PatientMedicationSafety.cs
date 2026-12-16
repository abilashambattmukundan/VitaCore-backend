using VitaCore.Domain.Common;

namespace VitaCore.Domain.Clinical;

public static class AllergyClinicalStatuses
{
    public const string Active = "ACTIVE";
    public const string Inactive = "INACTIVE";
    public const string Resolved = "RESOLVED";
}

public static class PatientAllergyReconciliationStatuses
{
    public const string Unknown = "UNKNOWN";
    public const string ReconciliationRequired = "RECONCILIATION_REQUIRED";
    public const string ReviewedNoKnownAllergies = "REVIEWED_NO_KNOWN_ALLERGIES";
    public const string AllergiesRecorded = "ALLERGIES_RECORDED";
}

public static class AllergyVerificationStatuses
{
    public const string Unverified = "UNVERIFIED";
    public const string Verified = "VERIFIED";
    public const string EnteredInError = "ENTERED_IN_ERROR";
}

public static class MedicationReconciliationStatuses
{
    public const string Unknown = "UNKNOWN";
    public const string ReconciliationRequired = "RECONCILIATION_REQUIRED";
    public const string ReviewedNoCurrentMedication = "REVIEWED_NO_CURRENT_MEDICATION";
    public const string MedicationsRecorded = "MEDICATIONS_RECORDED";
    public static bool IsReviewed(string statusCode) => statusCode is ReviewedNoCurrentMedication or MedicationsRecorded;
}

public static class MedicationStatementStatuses
{
    public const string Reported = "REPORTED";
    public const string Taking = "TAKING";
    public const string NotTaking = "NOT_TAKING";
    public const string OnHold = "ON_HOLD";
    public const string Discontinued = "DISCONTINUED";
}

/// <summary>Append-only patient allergy assertion with explicit provenance and verification.</summary>
public sealed class PatientAllergyStatement : Entity
{
    private PatientAllergyStatement() { }

    public PatientAllergyStatement(Guid organizationId, Guid branchId, Guid patientId,
        Guid recordedByIdentityId, string substanceDisplay, string reaction,
        string severityCode, string clinicalStatusCode, string sourceCode,
        string? substanceCodeSystem, string? substanceCode, DateTimeOffset? onsetAtUtc,
        DateTimeOffset? recordedAtUtc = null)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || patientId == Guid.Empty || recordedByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch, patient and recorder are required.");
        OrganizationId = organizationId; BranchId = branchId; PatientId = patientId;
        RecordedByIdentityId = recordedByIdentityId;
        SubstanceDisplay = Required(substanceDisplay, 240, nameof(substanceDisplay));
        Reaction = Required(reaction, 1000, nameof(reaction));
        SeverityCode = Code(severityCode, 24, nameof(severityCode));
        if (SeverityCode is not ("MILD" or "MODERATE" or "SEVERE" or "UNKNOWN"))
            throw new ArgumentException("Unsupported allergy severity.");
        ClinicalStatusCode = Code(clinicalStatusCode, 24, nameof(clinicalStatusCode));
        if (ClinicalStatusCode is not (AllergyClinicalStatuses.Active or AllergyClinicalStatuses.Inactive or AllergyClinicalStatuses.Resolved))
            throw new ArgumentException("Unsupported allergy clinical status.");
        SourceCode = Code(sourceCode, 40, nameof(sourceCode));
        SubstanceCodeSystem = Optional(substanceCodeSystem, 80);
        SubstanceCode = Optional(substanceCode, 100);
        OnsetAtUtc = onsetAtUtc;
        RecordedAtUtc = recordedAtUtc ?? DateTimeOffset.UtcNow;
        VerificationStatusCode = AllergyVerificationStatuses.Unverified;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid RecordedByIdentityId { get; private set; }
    public Guid? VerifiedByIdentityId { get; private set; }
    public string SubstanceDisplay { get; private set; } = string.Empty;
    public string? SubstanceCodeSystem { get; private set; }
    public string? SubstanceCode { get; private set; }
    public string Reaction { get; private set; } = string.Empty;
    public string SeverityCode { get; private set; } = string.Empty;
    public string ClinicalStatusCode { get; private set; } = string.Empty;
    public string VerificationStatusCode { get; private set; } = AllergyVerificationStatuses.Unverified;
    public string SourceCode { get; private set; } = string.Empty;
    public DateTimeOffset? OnsetAtUtc { get; private set; }
    public DateTimeOffset RecordedAtUtc { get; private set; }
    public DateTimeOffset? VerifiedAtUtc { get; private set; }
    public Guid? EnteredInErrorByIdentityId { get; private set; }
    public DateTimeOffset? EnteredInErrorAtUtc { get; private set; }
    public string? EnteredInErrorReason { get; private set; }

    public void Verify(Guid verifierIdentityId, DateTimeOffset? now = null)
    {
        if (verifierIdentityId == Guid.Empty) throw new ArgumentException("Verifier identity is required.");
        if (VerificationStatusCode != AllergyVerificationStatuses.Unverified)
            throw new InvalidOperationException("Only unverified allergy statements can be verified.");
        VerifiedByIdentityId = verifierIdentityId;
        VerificationStatusCode = AllergyVerificationStatuses.Verified;
        VerifiedAtUtc = now ?? DateTimeOffset.UtcNow;
        MarkUpdated(VerifiedAtUtc);
    }

    public void MarkEnteredInError(Guid actorIdentityId, string reason, DateTimeOffset? now = null)
    {
        if (actorIdentityId == Guid.Empty) throw new ArgumentException("Actor identity is required.");
        if (VerificationStatusCode == AllergyVerificationStatuses.EnteredInError)
            throw new InvalidOperationException("Allergy statement is already entered in error.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 1000)
            throw new ArgumentException("A reason up to 1000 characters is required.", nameof(reason));
        var occurredAt = now ?? DateTimeOffset.UtcNow;
        VerificationStatusCode = AllergyVerificationStatuses.EnteredInError;
        EnteredInErrorByIdentityId = actorIdentityId;
        EnteredInErrorAtUtc = occurredAt;
        EnteredInErrorReason = reason.Trim();
        MarkUpdated(occurredAt);
    }

    private static string Required(string value, int max, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max) throw new ArgumentException($"A value up to {max} characters is required.", name);
        return value.Trim();
    }
    private static string Code(string value, int max, string name) => Required(value, max, name).ToUpperInvariant();
    private static string? Optional(string? value, int max) => string.IsNullOrWhiteSpace(value) ? null :
        value.Trim().Length <= max ? value.Trim() : throw new ArgumentException($"Value must not exceed {max} characters.");
}

/// <summary>Versioned reconciliation decision. A reviewed state is explicit and never inferred from an empty list.</summary>
public sealed class PatientMedicationReconciliation : Entity
{
    private PatientMedicationReconciliation() { }

    public PatientMedicationReconciliation(Guid organizationId, Guid branchId, Guid patientId,
        Guid recordedByIdentityId, string statusCode, string sourceCode, string? sourceReference,
        string? notes, DateTimeOffset? reconciledAtUtc = null)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || patientId == Guid.Empty || recordedByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch, patient and recorder are required.");
        OrganizationId = organizationId; BranchId = branchId; PatientId = patientId;
        RecordedByIdentityId = recordedByIdentityId;
        StatusCode = NormalizeStatus(statusCode);
        SourceCode = string.IsNullOrWhiteSpace(sourceCode) || sourceCode.Trim().Length > 40
            ? throw new ArgumentException("A reconciliation source is required.") : sourceCode.Trim().ToUpperInvariant();
        SourceReference = string.IsNullOrWhiteSpace(sourceReference) ? null :
            sourceReference.Trim().Length <= 256 ? sourceReference.Trim() : throw new ArgumentException("Source reference is too long.");
        Notes = string.IsNullOrWhiteSpace(notes) ? null :
            notes.Trim().Length <= 2000 ? notes.Trim() : throw new ArgumentException("Reconciliation notes are too long.");
        ReconciledAtUtc = reconciledAtUtc ?? DateTimeOffset.UtcNow;
        Version = 1;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid RecordedByIdentityId { get; private set; }
    public Guid? ReviewedByIdentityId { get; private set; }
    public string StatusCode { get; private set; } = MedicationReconciliationStatuses.Unknown;
    public string SourceCode { get; private set; } = string.Empty;
    public string? SourceReference { get; private set; }
    public string? Notes { get; private set; }
    public DateTimeOffset ReconciledAtUtc { get; private set; }
    public DateTimeOffset? ReviewedAtUtc { get; private set; }
    public int Version { get; private set; }

    public void Review(Guid reviewerIdentityId, string decisionCode, bool hasCurrentMedication, DateTimeOffset? now = null)
    {
        if (reviewerIdentityId == Guid.Empty) throw new ArgumentException("Reviewer identity is required.");
        if (StatusCode != MedicationReconciliationStatuses.ReconciliationRequired)
            throw new InvalidOperationException("Only reconciliation-required records can be reviewed.");
        var decision = string.IsNullOrWhiteSpace(decisionCode) ? string.Empty : decisionCode.Trim().ToUpperInvariant();
        if (decision == MedicationReconciliationStatuses.ReviewedNoCurrentMedication && hasCurrentMedication)
            throw new InvalidOperationException("Current medication statements exist. The review must record MEDICATIONS_RECORDED.");
        if (decision == MedicationReconciliationStatuses.MedicationsRecorded && !hasCurrentMedication)
            throw new InvalidOperationException("At least one current medication statement is required.");
        if (decision is not (MedicationReconciliationStatuses.ReviewedNoCurrentMedication or MedicationReconciliationStatuses.MedicationsRecorded))
            throw new ArgumentException("Choose REVIEWED_NO_CURRENT_MEDICATION or MEDICATIONS_RECORDED.");
        StatusCode = decision;
        ReviewedByIdentityId = reviewerIdentityId;
        ReviewedAtUtc = now ?? DateTimeOffset.UtcNow;
        Version++;
        MarkUpdated(ReviewedAtUtc);
    }

    private static string NormalizeStatus(string value)
    {
        var code = string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim().ToUpperInvariant();
        if (code is not (MedicationReconciliationStatuses.Unknown or MedicationReconciliationStatuses.ReconciliationRequired))
            throw new ArgumentException("New reconciliation records must start UNKNOWN or RECONCILIATION_REQUIRED.");
        return code;
    }
}

/// <summary>Source-aware medication history assertion. Reconciliation never overwrites prior statements.</summary>
public sealed class PatientMedicationStatement : Entity
{
    private PatientMedicationStatement() { }

    public PatientMedicationStatement(Guid organizationId, Guid branchId, Guid patientId,
        Guid reconciliationId, Guid recordedByIdentityId, string medicationDisplay,
        string? medicationCodeSystem, string? medicationCode, string statusCode,
        string sourceCode, string? dose, string? route, string? frequency,
        DateTimeOffset? effectiveFromUtc, DateTimeOffset? effectiveToUtc)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || patientId == Guid.Empty ||
            reconciliationId == Guid.Empty || recordedByIdentityId == Guid.Empty)
            throw new ArgumentException("Medication statement ownership and recorder are required.");
        OrganizationId = organizationId; BranchId = branchId; PatientId = patientId;
        ReconciliationId = reconciliationId; RecordedByIdentityId = recordedByIdentityId;
        MedicationDisplay = Required(medicationDisplay, 240);
        MedicationCodeSystem = Optional(medicationCodeSystem, 80);
        MedicationCode = Optional(medicationCode, 100);
        StatusCode = string.IsNullOrWhiteSpace(statusCode) ? throw new ArgumentException("Medication status is required.") : statusCode.Trim().ToUpperInvariant();
        if (StatusCode is not (MedicationStatementStatuses.Reported or MedicationStatementStatuses.Taking or MedicationStatementStatuses.NotTaking or MedicationStatementStatuses.OnHold or MedicationStatementStatuses.Discontinued))
            throw new ArgumentException("Unsupported medication statement status.");
        SourceCode = string.IsNullOrWhiteSpace(sourceCode) || sourceCode.Trim().Length > 40 ? throw new ArgumentException("Medication source is required and must not exceed 40 characters.") : sourceCode.Trim().ToUpperInvariant();
        Dose = Optional(dose, 100); Route = Optional(route, 80); Frequency = Optional(frequency, 100);
        EffectiveFromUtc = effectiveFromUtc; EffectiveToUtc = effectiveToUtc;
        if (effectiveFromUtc.HasValue && effectiveToUtc.HasValue && effectiveToUtc < effectiveFromUtc)
            throw new ArgumentException("Medication effective end must not precede its start.");
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid ReconciliationId { get; private set; }
    public Guid RecordedByIdentityId { get; private set; }
    public string MedicationDisplay { get; private set; } = string.Empty;
    public string? MedicationCodeSystem { get; private set; }
    public string? MedicationCode { get; private set; }
    public string StatusCode { get; private set; } = string.Empty;
    public string SourceCode { get; private set; } = string.Empty;
    public string? Dose { get; private set; }
    public string? Route { get; private set; }
    public string? Frequency { get; private set; }
    public DateTimeOffset? EffectiveFromUtc { get; private set; }
    public DateTimeOffset? EffectiveToUtc { get; private set; }

    private static string Required(string value, int max) => string.IsNullOrWhiteSpace(value) || value.Trim().Length > max
        ? throw new ArgumentException($"A value up to {max} characters is required.") : value.Trim();
    private static string? Optional(string? value, int max) => string.IsNullOrWhiteSpace(value) ? null :
        value.Trim().Length <= max ? value.Trim() : throw new ArgumentException($"Value must not exceed {max} characters.");
}


/// <summary>Patient-level allergy review decision. Negative history requires an explicit reviewer decision.</summary>
public sealed class PatientAllergyReconciliation : Entity
{
    private PatientAllergyReconciliation() { }

    public PatientAllergyReconciliation(Guid organizationId, Guid branchId, Guid patientId,
        Guid recordedByIdentityId, string sourceCode, string? sourceReference, string? notes)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || patientId == Guid.Empty || recordedByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch, patient and recorder are required.");
        OrganizationId = organizationId; BranchId = branchId; PatientId = patientId;
        RecordedByIdentityId = recordedByIdentityId;
        SourceCode = string.IsNullOrWhiteSpace(sourceCode) || sourceCode.Trim().Length > 40
            ? throw new ArgumentException("A reconciliation source is required.") : sourceCode.Trim().ToUpperInvariant();
        SourceReference = string.IsNullOrWhiteSpace(sourceReference) ? null :
            sourceReference.Trim().Length <= 256 ? sourceReference.Trim() : throw new ArgumentException("Source reference is too long.");
        Notes = string.IsNullOrWhiteSpace(notes) ? null :
            notes.Trim().Length <= 2000 ? notes.Trim() : throw new ArgumentException("Review notes are too long.");
        StatusCode = PatientAllergyReconciliationStatuses.ReconciliationRequired;
        RecordedAtUtc = DateTimeOffset.UtcNow;
        Version = 1;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid RecordedByIdentityId { get; private set; }
    public Guid? ReviewedByIdentityId { get; private set; }
    public string StatusCode { get; private set; } = PatientAllergyReconciliationStatuses.Unknown;
    public string SourceCode { get; private set; } = string.Empty;
    public string? SourceReference { get; private set; }
    public string? Notes { get; private set; }
    public DateTimeOffset RecordedAtUtc { get; private set; }
    public DateTimeOffset? ReviewedAtUtc { get; private set; }
    public int Version { get; private set; }

    public void Review(Guid reviewerIdentityId, string decisionCode, bool hasActiveAllergy, bool hasVerifiedActiveAllergy, bool hasUnverifiedActiveAllergy, DateTimeOffset? now = null)
    {
        if (reviewerIdentityId == Guid.Empty) throw new ArgumentException("Reviewer identity is required.");
        if (StatusCode != PatientAllergyReconciliationStatuses.ReconciliationRequired)
            throw new InvalidOperationException("Only an open allergy reconciliation can be reviewed.");
        var decision = string.IsNullOrWhiteSpace(decisionCode) ? string.Empty : decisionCode.Trim().ToUpperInvariant();
        if (decision == PatientAllergyReconciliationStatuses.ReviewedNoKnownAllergies && hasActiveAllergy)
            throw new InvalidOperationException("A verified active allergy exists. The review must record ALLERGIES_RECORDED.");
        if (decision == PatientAllergyReconciliationStatuses.AllergiesRecorded && !hasVerifiedActiveAllergy)
            throw new InvalidOperationException("At least one verified active allergy statement is required.");
        if (decision == PatientAllergyReconciliationStatuses.AllergiesRecorded && hasUnverifiedActiveAllergy)
            throw new InvalidOperationException("All active allergy statements must be verified or entered in error before final review.");
        if (decision is not (PatientAllergyReconciliationStatuses.ReviewedNoKnownAllergies or PatientAllergyReconciliationStatuses.AllergiesRecorded))
            throw new ArgumentException("Choose REVIEWED_NO_KNOWN_ALLERGIES or ALLERGIES_RECORDED.");
        StatusCode = decision;
        ReviewedByIdentityId = reviewerIdentityId;
        ReviewedAtUtc = now ?? DateTimeOffset.UtcNow;
        Version++;
        MarkUpdated(ReviewedAtUtc);
    }
}
