using VitaCore.Domain.Common;

namespace VitaCore.Domain.Admissions;

public sealed class HospitalBedStatusEvent : Entity
{
    private HospitalBedStatusEvent() { }

    public HospitalBedStatusEvent(Guid organizationId, Guid branchId, Guid bedId,
        Guid actorIdentityId, string fromStatusCode, string toStatusCode, string? reason,
        DateTimeOffset? occurredAtUtc = null)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || bedId == Guid.Empty ||
            actorIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch, bed and actor are required.");
        OrganizationId = organizationId;
        BranchId = branchId;
        BedId = bedId;
        ActorIdentityId = actorIdentityId;
        if (!HospitalBedStatuses.IsValid(fromStatusCode) || !HospitalBedStatuses.IsValid(toStatusCode))
            throw new ArgumentException("Invalid bed status transition.");
        FromStatusCode = fromStatusCode;
        ToStatusCode = toStatusCode;
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (Reason?.Length > 1000) throw new ArgumentException("Reason must not exceed 1000 characters.", nameof(reason));
        OccurredAtUtc = occurredAtUtc ?? DateTimeOffset.UtcNow;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid BedId { get; private set; }
    public Guid ActorIdentityId { get; private set; }
    public string FromStatusCode { get; private set; } = string.Empty;
    public string ToStatusCode { get; private set; } = string.Empty;
    public string? Reason { get; private set; }
    public DateTimeOffset OccurredAtUtc { get; private set; }
}
