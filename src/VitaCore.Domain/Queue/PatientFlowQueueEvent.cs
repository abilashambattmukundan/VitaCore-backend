using VitaCore.Domain.Common;

namespace VitaCore.Domain.Queue;

public sealed class PatientFlowQueueEvent : Entity
{
    private PatientFlowQueueEvent() { }

    public PatientFlowQueueEvent(Guid organizationId, Guid branchId, Guid queueEntryId,
        Guid actorIdentityId, string eventCode, string? fromStatusCode, string toStatusCode,
        string? fromPriorityCode, string? toPriorityCode, string? reason,
        DateTimeOffset? occurredAtUtc = null)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || queueEntryId == Guid.Empty ||
            actorIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch, queue entry and actor are required.");
        EventCode = Required(eventCode, 60, nameof(eventCode)).ToUpperInvariant();
        if (EventCode is not ("CHECKED_IN" or "CALLED" or "CONSULTATION_STARTED" or "CONSULTATION_COMPLETED" or
            "PAUSED" or "RESUMED" or "CANCELLED" or "PRIORITY_CHANGED"))
            throw new ArgumentException("Unsupported queue event code.", nameof(eventCode));
        if (fromStatusCode is not null && !PatientFlowQueueStatuses.IsValid(fromStatusCode))
            throw new ArgumentException("Invalid source queue status.", nameof(fromStatusCode));
        if (!PatientFlowQueueStatuses.IsValid(toStatusCode))
            throw new ArgumentException("Invalid target queue status.", nameof(toStatusCode));
        if (fromPriorityCode is not null && !PatientFlowQueuePriorities.IsValid(fromPriorityCode))
            throw new ArgumentException("Invalid source queue priority.", nameof(fromPriorityCode));
        if (toPriorityCode is not null && !PatientFlowQueuePriorities.IsValid(toPriorityCode))
            throw new ArgumentException("Invalid target queue priority.", nameof(toPriorityCode));
        OrganizationId = organizationId;
        BranchId = branchId;
        QueueEntryId = queueEntryId;
        ActorIdentityId = actorIdentityId;
        FromStatusCode = fromStatusCode;
        ToStatusCode = toStatusCode;
        FromPriorityCode = fromPriorityCode;
        ToPriorityCode = toPriorityCode;
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (Reason?.Length > 1000) throw new ArgumentException("Event reason must not exceed 1000 characters.", nameof(reason));
        OccurredAtUtc = occurredAtUtc ?? DateTimeOffset.UtcNow;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid QueueEntryId { get; private set; }
    public Guid ActorIdentityId { get; private set; }
    public string EventCode { get; private set; } = string.Empty;
    public string? FromStatusCode { get; private set; }
    public string ToStatusCode { get; private set; } = string.Empty;
    public string? FromPriorityCode { get; private set; }
    public string? ToPriorityCode { get; private set; }
    public string? Reason { get; private set; }
    public DateTimeOffset OccurredAtUtc { get; private set; }

    private static string Required(string value, int max, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max)
            throw new ArgumentException($"A value up to {max} characters is required.", name);
        return value.Trim();
    }
}
