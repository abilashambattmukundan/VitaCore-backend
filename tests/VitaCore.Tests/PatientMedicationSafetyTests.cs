using VitaCore.Domain.Clinical;
using Xunit;

namespace VitaCore.Tests;

public sealed class PatientMedicationSafetyTests
{
    private readonly Guid _organizationId = Guid.NewGuid();
    private readonly Guid _branchId = Guid.NewGuid();
    private readonly Guid _patientId = Guid.NewGuid();
    private readonly Guid _recorderId = Guid.NewGuid();

    [Fact]
    public void Allergy_reconciliation_requires_explicit_and_consistent_negative_or_positive_decision()
    {
        var review = new PatientAllergyReconciliation(_organizationId, _branchId, _patientId,
            _recorderId, "PATIENT_INTERVIEW", null, null);

        Assert.Equal(PatientAllergyReconciliationStatuses.ReconciliationRequired, review.StatusCode);
        Assert.Throws<InvalidOperationException>(() => review.Review(Guid.NewGuid(),
            PatientAllergyReconciliationStatuses.ReviewedNoKnownAllergies, true, true, false));
        Assert.Throws<InvalidOperationException>(() => review.Review(Guid.NewGuid(),
            PatientAllergyReconciliationStatuses.AllergiesRecorded, false, false, false));
        Assert.Throws<InvalidOperationException>(() => review.Review(Guid.NewGuid(),
            PatientAllergyReconciliationStatuses.AllergiesRecorded, true, false, true));

        var reviewer = Guid.NewGuid();
        review.Review(reviewer, PatientAllergyReconciliationStatuses.ReviewedNoKnownAllergies, false, false, false);
        Assert.Equal(PatientAllergyReconciliationStatuses.ReviewedNoKnownAllergies, review.StatusCode);
        Assert.Equal(reviewer, review.ReviewedByIdentityId);
        Assert.NotNull(review.ReviewedAtUtc);
        Assert.Throws<InvalidOperationException>(() => review.Review(reviewer,
            PatientAllergyReconciliationStatuses.AllergiesRecorded, true, true, false));
    }

    [Fact]
    public void Allergy_statement_starts_unverified_and_requires_explicit_verification()
    {
        var allergy = new PatientAllergyStatement(_organizationId, _branchId, _patientId,
            _recorderId, "Penicillin", "Urticaria", "SEVERE", "ACTIVE", "PATIENT_REPORTED",
            "LOCAL", "PENICILLIN", null);

        Assert.Equal(AllergyVerificationStatuses.Unverified, allergy.VerificationStatusCode);
        Assert.Null(allergy.VerifiedByIdentityId);
        Assert.Null(allergy.VerifiedAtUtc);

        var verifier = Guid.NewGuid();
        allergy.Verify(verifier);

        Assert.Equal(AllergyVerificationStatuses.Verified, allergy.VerificationStatusCode);
        Assert.Equal(verifier, allergy.VerifiedByIdentityId);
        Assert.NotNull(allergy.VerifiedAtUtc);
        Assert.Throws<InvalidOperationException>(() => allergy.Verify(Guid.NewGuid()));

        Assert.Throws<ArgumentException>(() => allergy.MarkEnteredInError(Guid.NewGuid(), " "));
        var correctionActor = Guid.NewGuid();
        allergy.MarkEnteredInError(correctionActor, "Recorded against the wrong patient.");
        Assert.Equal(AllergyVerificationStatuses.EnteredInError, allergy.VerificationStatusCode);
        Assert.Equal(correctionActor, allergy.EnteredInErrorByIdentityId);
        Assert.NotNull(allergy.EnteredInErrorAtUtc);
        Assert.Equal("Recorded against the wrong patient.", allergy.EnteredInErrorReason);
        Assert.Throws<InvalidOperationException>(() => allergy.MarkEnteredInError(Guid.NewGuid(), "Duplicate correction."));
    }

    [Fact]
    public void Allergy_severity_and_status_are_validated()
    {
        Assert.Throws<ArgumentException>(() => new PatientAllergyStatement(_organizationId, _branchId,
            _patientId, _recorderId, "Latex", "Rash", "CRITICAL", "ACTIVE", "PATIENT_REPORTED",
            null, null, null));
        Assert.Throws<ArgumentException>(() => new PatientAllergyStatement(_organizationId, _branchId,
            _patientId, _recorderId, "Latex", "Rash", "MODERATE", "UNKNOWN", "PATIENT_REPORTED",
            null, null, null));
    }

    [Fact]
    public void Medication_reconciliation_cannot_be_created_as_reviewed_or_reviewed_without_review_step()
    {
        Assert.Throws<ArgumentException>(() => new PatientMedicationReconciliation(_organizationId,
            _branchId, _patientId, _recorderId, MedicationReconciliationStatuses.MedicationsRecorded,
            "PATIENT_INTERVIEW", null, null));

        var record = new PatientMedicationReconciliation(_organizationId, _branchId, _patientId,
            _recorderId, MedicationReconciliationStatuses.ReconciliationRequired,
            "PATIENT_INTERVIEW", "interview:123", "Patient-provided list reviewed.");
        Assert.Equal(MedicationReconciliationStatuses.ReconciliationRequired, record.StatusCode);
        Assert.Null(record.ReviewedByIdentityId);

        var reviewer = Guid.NewGuid();
        record.Review(reviewer, MedicationReconciliationStatuses.ReviewedNoCurrentMedication, false);
        Assert.Equal(MedicationReconciliationStatuses.ReviewedNoCurrentMedication, record.StatusCode);
        Assert.Equal(reviewer, record.ReviewedByIdentityId);
        Assert.Equal(2, record.Version);
        Assert.Throws<InvalidOperationException>(() => record.Review(Guid.NewGuid(), MedicationReconciliationStatuses.MedicationsRecorded, true));
    }

    [Fact]
    public void Medication_reconciliation_cannot_record_no_current_medication_when_current_statements_exist()
    {
        var record = new PatientMedicationReconciliation(_organizationId, _branchId, _patientId,
            _recorderId, MedicationReconciliationStatuses.ReconciliationRequired,
            "PATIENT_INTERVIEW", null, null);
        Assert.Throws<InvalidOperationException>(() => record.Review(Guid.NewGuid(),
            MedicationReconciliationStatuses.ReviewedNoCurrentMedication, true));
        Assert.Throws<InvalidOperationException>(() => record.Review(Guid.NewGuid(),
            MedicationReconciliationStatuses.MedicationsRecorded, false));
        record.Review(Guid.NewGuid(), MedicationReconciliationStatuses.MedicationsRecorded, true);
        Assert.Equal(MedicationReconciliationStatuses.MedicationsRecorded, record.StatusCode);
    }

    [Fact]
    public void Medication_statement_preserves_source_and_effective_period()
    {
        var reconciliation = new PatientMedicationReconciliation(_organizationId, _branchId,
            _patientId, _recorderId, MedicationReconciliationStatuses.ReconciliationRequired,
            "PATIENT_INTERVIEW", null, null);
        var from = DateTimeOffset.UtcNow.AddDays(-30);
        var to = DateTimeOffset.UtcNow;
        var statement = new PatientMedicationStatement(_organizationId, _branchId, _patientId,
            reconciliation.Id, _recorderId, "Metformin", "LOCAL", "METFORMIN",
            MedicationStatementStatuses.Taking, "PATIENT_REPORTED", "500 mg", "ORAL",
            "BID", from, to);

        Assert.Equal("PATIENT_REPORTED", statement.SourceCode);
        Assert.Equal(from, statement.EffectiveFromUtc);
        Assert.Equal(to, statement.EffectiveToUtc);
        Assert.Throws<ArgumentException>(() => new PatientMedicationStatement(_organizationId,
            _branchId, _patientId, reconciliation.Id, _recorderId, "Metformin", null, null,
            MedicationStatementStatuses.Taking, "PATIENT_REPORTED", null, null, null, to, from));
    }
}
