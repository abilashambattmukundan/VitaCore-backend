using VitaCore.Domain.Common;

namespace VitaCore.Domain.Admissions;

public sealed class PatientAdmissionEvent : Entity
{
    private PatientAdmissionEvent() { }

    public PatientAdmissionEvent(Guid organizationId, Guid branchId, Guid admissionId,
        Guid actorIdentityId, string eventCode, string? fromStatusCode, string toStatusCode,
        Guid? fromWardId, Guid? fromBedId, Guid? toWardId, Guid? toBedId,
        string? reason, DateTimeOffset? occurredAtUtc = null)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || admissionId == Guid.Empty ||
            actorIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch, admission and actor are required.");
        OrganizationId = organizationId;
        BranchId = branchId;
        AdmissionId = admissionId;
        ActorIdentityId = actorIdentityId;
        EventCode = Required(eventCode, 60, nameof(eventCode)).ToUpperInvariant();
        if (EventCode is not ("ADMITTED" or "TRANSFERRED" or "DISCHARGE_REQUESTED" or "DISCHARGED"))
            throw new ArgumentException("Unsupported admission event code.", nameof(eventCode));
        if (fromStatusCode is not null && fromStatusCode is not (PatientAdmissionStatuses.Admitted or PatientAdmissionStatuses.DischargePending or PatientAdmissionStatuses.Discharged))
            throw new ArgumentException("Invalid source admission status.", nameof(fromStatusCode));
        FromStatusCode = fromStatusCode;
        ToStatusCode = Required(toStatusCode, 32, nameof(toStatusCode));
        if (ToStatusCode is not (PatientAdmissionStatuses.Admitted or PatientAdmissionStatuses.DischargePending or PatientAdmissionStatuses.Discharged))
            throw new ArgumentException("Invalid target admission status.", nameof(toStatusCode));
        FromWardId = fromWardId;
        FromBedId = fromBedId;
        ToWardId = toWardId;
        ToBedId = toBedId;
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (Reason?.Length > 1000) throw new ArgumentException("Event reason must not exceed 1000 characters.", nameof(reason));
        OccurredAtUtc = occurredAtUtc ?? DateTimeOffset.UtcNow;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid AdmissionId { get; private set; }
    public Guid ActorIdentityId { get; private set; }
    public string EventCode { get; private set; } = string.Empty;
    public string? FromStatusCode { get; private set; }
    public string ToStatusCode { get; private set; } = string.Empty;
    public Guid? FromWardId { get; private set; }
    public Guid? FromBedId { get; private set; }
    public Guid? ToWardId { get; private set; }
    public Guid? ToBedId { get; private set; }
    public string? Reason { get; private set; }
    public DateTimeOffset OccurredAtUtc { get; private set; }

    private static string Required(string value, int max, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max)
            throw new ArgumentException($"A value up to {max} characters is required.", name);
        return value.Trim();
    }
}
