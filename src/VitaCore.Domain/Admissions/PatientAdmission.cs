using VitaCore.Domain.Common;

namespace VitaCore.Domain.Admissions;

public static class PatientAdmissionStatuses
{
    public const string Admitted = "ADMITTED";
    public const string DischargePending = "DISCHARGE_PENDING";
    public const string Discharged = "DISCHARGED";
}

public sealed class PatientAdmission : Entity
{
    private PatientAdmission() { }

    public PatientAdmission(Guid organizationId, Guid branchId, Guid patientId, Guid wardId,
        Guid bedId, Guid admittedByIdentityId, string admissionNumber, string admissionReason,
        string idempotencyKey, DateTimeOffset? admittedAtUtc = null)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || patientId == Guid.Empty ||
            wardId == Guid.Empty || bedId == Guid.Empty || admittedByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch, patient, ward, bed and admitting identity are required.");
        OrganizationId = organizationId;
        BranchId = branchId;
        PatientId = patientId;
        WardId = wardId;
        BedId = bedId;
        AdmittedByIdentityId = admittedByIdentityId;
        AdmissionNumber = Required(admissionNumber, 48, nameof(admissionNumber));
        AdmissionReason = Required(admissionReason, 1000, nameof(admissionReason));
        IdempotencyKey = Required(idempotencyKey, 120, nameof(idempotencyKey));
        StatusCode = PatientAdmissionStatuses.Admitted;
        AdmittedAtUtc = admittedAtUtc ?? DateTimeOffset.UtcNow;
        Version = 1;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid WardId { get; private set; }
    public Guid BedId { get; private set; }
    public Guid AdmittedByIdentityId { get; private set; }
    public string AdmissionNumber { get; private set; } = string.Empty;
    public string AdmissionReason { get; private set; } = string.Empty;
    public string IdempotencyKey { get; private set; } = string.Empty;
    public string StatusCode { get; private set; } = PatientAdmissionStatuses.Admitted;
    public DateTimeOffset AdmittedAtUtc { get; private set; }
    public Guid? DischargeRequestedByIdentityId { get; private set; }
    public DateTimeOffset? DischargeRequestedAtUtc { get; private set; }
    public string? DischargeReason { get; private set; }
    public Guid? DischargedByIdentityId { get; private set; }
    public DateTimeOffset? DischargedAtUtc { get; private set; }
    public int Version { get; private set; }

    public void Transfer(Guid wardId, Guid bedId, string reason, DateTimeOffset? now = null)
    {
        if (StatusCode != PatientAdmissionStatuses.Admitted)
            throw new InvalidOperationException("Only an admitted patient can be transferred.");
        if (wardId == Guid.Empty || bedId == Guid.Empty)
            throw new ArgumentException("Target ward and bed are required.");
        _ = Required(reason, 1000, nameof(reason));
        WardId = wardId;
        BedId = bedId;
        BumpVersion(now);
    }

    public void RequestDischarge(Guid actorIdentityId, string reason, DateTimeOffset? now = null)
    {
        if (StatusCode != PatientAdmissionStatuses.Admitted)
            throw new InvalidOperationException("Only an admitted patient can request discharge.");
        if (actorIdentityId == Guid.Empty) throw new ArgumentException("Actor identity is required.");
        DischargeReason = Required(reason, 1000, nameof(reason));
        DischargeRequestedByIdentityId = actorIdentityId;
        DischargeRequestedAtUtc = now ?? DateTimeOffset.UtcNow;
        StatusCode = PatientAdmissionStatuses.DischargePending;
        BumpVersion(DischargeRequestedAtUtc);
    }

    public void CompleteDischarge(Guid actorIdentityId, DateTimeOffset? now = null)
    {
        if (StatusCode != PatientAdmissionStatuses.DischargePending)
            throw new InvalidOperationException("Discharge must be requested before it can be completed.");
        if (actorIdentityId == Guid.Empty) throw new ArgumentException("Actor identity is required.");
        DischargedByIdentityId = actorIdentityId;
        DischargedAtUtc = now ?? DateTimeOffset.UtcNow;
        StatusCode = PatientAdmissionStatuses.Discharged;
        BumpVersion(DischargedAtUtc);
    }

    private void BumpVersion(DateTimeOffset? now)
    {
        Version++;
        MarkUpdated(now);
    }

    private static string Required(string value, int max, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max)
            throw new ArgumentException($"A value up to {max} characters is required.", name);
        return value.Trim();
    }
}
