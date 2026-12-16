using VitaCore.Domain.Common;

namespace VitaCore.Domain.Queue;

public static class PatientFlowQueueStatuses
{
    public const string Waiting = "WAITING";
    public const string Called = "CALLED";
    public const string InConsultation = "IN_CONSULTATION";
    public const string Paused = "PAUSED";
    public const string Completed = "COMPLETED";
    public const string Cancelled = "CANCELLED";

    public static bool IsValid(string value) =>
        value is Waiting or Called or InConsultation or Paused or Completed or Cancelled;
}

public static class PatientFlowQueuePriorities
{
    public const string Routine = "ROUTINE";
    public const string Priority = "PRIORITY";
    public const string Urgent = "URGENT";

    public static bool IsValid(string value) => value is Routine or Priority or Urgent;
}

public sealed class PatientFlowQueueEntry : Entity
{
    private PatientFlowQueueEntry() { }

    public PatientFlowQueueEntry(Guid organizationId, Guid branchId, Guid departmentId,
        Guid patientId, Guid createdByIdentityId, int queueNumber, string token,
        string visitTypeCode, string idempotencyKey, DateTimeOffset? checkedInAtUtc = null)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || departmentId == Guid.Empty ||
            patientId == Guid.Empty || createdByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch, department, patient and creator are required.");
        if (queueNumber <= 0) throw new ArgumentOutOfRangeException(nameof(queueNumber));
        OrganizationId = organizationId;
        BranchId = branchId;
        DepartmentId = departmentId;
        PatientId = patientId;
        CreatedByIdentityId = createdByIdentityId;
        QueueNumber = queueNumber;
        Token = Required(token, 32, nameof(token)).ToUpperInvariant();
        VisitTypeCode = Required(visitTypeCode, 32, nameof(visitTypeCode)).ToUpperInvariant();
        if (VisitTypeCode is not ("CONSULTATION" or "FOLLOW_UP" or "REVIEW" or "PROCEDURE_REVIEW" or "LABORATORY" or "IMAGING" or "EMERGENCY"))
            throw new ArgumentException("Unsupported queue visit type.", nameof(visitTypeCode));
        IdempotencyKey = Required(idempotencyKey, 120, nameof(idempotencyKey));
        PriorityCode = PatientFlowQueuePriorities.Routine;
        StatusCode = PatientFlowQueueStatuses.Waiting;
        CheckedInAtUtc = checkedInAtUtc ?? DateTimeOffset.UtcNow;
        TotalPausedSeconds = 0;
        Version = 1;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid DepartmentId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid CreatedByIdentityId { get; private set; }
    public int QueueNumber { get; private set; }
    public string Token { get; private set; } = string.Empty;
    public string VisitTypeCode { get; private set; } = string.Empty;
    public string IdempotencyKey { get; private set; } = string.Empty;
    public string PriorityCode { get; private set; } = PatientFlowQueuePriorities.Routine;
    public string StatusCode { get; private set; } = PatientFlowQueueStatuses.Waiting;
    public DateTimeOffset CheckedInAtUtc { get; private set; }
    public DateTimeOffset? CalledAtUtc { get; private set; }
    public DateTimeOffset? StartedAtUtc { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public DateTimeOffset? CancelledAtUtc { get; private set; }
    public DateTimeOffset? PausedAtUtc { get; private set; }
    public int TotalPausedSeconds { get; private set; }
    public int Version { get; private set; }

    public void Call(DateTimeOffset? now = null)
    {
        RequireStatus(PatientFlowQueueStatuses.Waiting);
        CalledAtUtc ??= now ?? DateTimeOffset.UtcNow;
        Transition(PatientFlowQueueStatuses.Called, CalledAtUtc);
    }

    public void StartConsultation(DateTimeOffset? now = null)
    {
        RequireStatus(PatientFlowQueueStatuses.Called);
        StartedAtUtc = now ?? DateTimeOffset.UtcNow;
        Transition(PatientFlowQueueStatuses.InConsultation, StartedAtUtc);
    }

    public void Complete(DateTimeOffset? now = null)
    {
        RequireStatus(PatientFlowQueueStatuses.InConsultation);
        CompletedAtUtc = now ?? DateTimeOffset.UtcNow;
        Transition(PatientFlowQueueStatuses.Completed, CompletedAtUtc);
    }

    public void Pause(DateTimeOffset? now = null)
    {
        if (StatusCode is not (PatientFlowQueueStatuses.Waiting or PatientFlowQueueStatuses.Called))
            throw new InvalidOperationException("Only waiting or called queue entries can be paused.");
        PausedAtUtc = now ?? DateTimeOffset.UtcNow;
        Transition(PatientFlowQueueStatuses.Paused, PausedAtUtc);
    }

    public void Resume(DateTimeOffset? now = null)
    {
        RequireStatus(PatientFlowQueueStatuses.Paused);
        var resumedAt = now ?? DateTimeOffset.UtcNow;
        if (CalledAtUtc is null && PausedAtUtc.HasValue)
        {
            var pausedSeconds = Math.Max(0, (int)(resumedAt - PausedAtUtc.Value).TotalSeconds);
            TotalPausedSeconds = checked(TotalPausedSeconds + pausedSeconds);
        }
        PausedAtUtc = null;
        Transition(PatientFlowQueueStatuses.Waiting, resumedAt);
    }

    public void Cancel(string reason, DateTimeOffset? now = null)
    {
        if (StatusCode is not (PatientFlowQueueStatuses.Waiting or PatientFlowQueueStatuses.Called or PatientFlowQueueStatuses.Paused))
            throw new InvalidOperationException("Only a waiting, called or paused queue entry can be cancelled.");
        _ = Required(reason, 1000, nameof(reason));
        CancelledAtUtc = now ?? DateTimeOffset.UtcNow;
        Transition(PatientFlowQueueStatuses.Cancelled, CancelledAtUtc);
    }

    public void ChangePriority(string priorityCode, string reason, DateTimeOffset? now = null)
    {
        if (StatusCode is PatientFlowQueueStatuses.Completed or PatientFlowQueueStatuses.Cancelled)
            throw new InvalidOperationException("A terminal queue entry cannot be reprioritized.");
        var normalized = Required(priorityCode, 16, nameof(priorityCode)).ToUpperInvariant();
        if (!PatientFlowQueuePriorities.IsValid(normalized))
            throw new ArgumentException("Unsupported queue priority.", nameof(priorityCode));
        _ = Required(reason, 1000, nameof(reason));
        PriorityCode = normalized;
        BumpVersion(now);
    }

    private void RequireStatus(string expected)
    {
        if (StatusCode != expected)
            throw new InvalidOperationException($"Queue entry must be {expected} before this transition.");
    }

    private void Transition(string statusCode, DateTimeOffset? now)
    {
        if (!PatientFlowQueueStatuses.IsValid(statusCode))
            throw new ArgumentException("Invalid queue status.", nameof(statusCode));
        StatusCode = statusCode;
        BumpVersion(now);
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
