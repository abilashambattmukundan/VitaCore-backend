using VitaCore.Domain.Queue;
using Xunit;

namespace VitaCore.Tests;

public sealed class PatientFlowQueueTests
{
    [Fact]
    public void Queue_sequence_issues_monotonic_numbers()
    {
        var sequence = new PatientFlowQueueSequence(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        Assert.Equal(1, sequence.IssueNextNumber());
        Assert.Equal(2, sequence.IssueNextNumber());
        Assert.Equal(3, sequence.IssueNextNumber());
        Assert.Equal(4, sequence.Version);
    }

    [Fact]
    public void Queue_entry_follows_call_consultation_completion_lifecycle()
    {
        var entry = CreateEntry();
        Assert.Equal(PatientFlowQueueStatuses.Waiting, entry.StatusCode);
        entry.Call();
        Assert.Equal(PatientFlowQueueStatuses.Called, entry.StatusCode);
        Assert.NotNull(entry.CalledAtUtc);
        entry.StartConsultation();
        Assert.Equal(PatientFlowQueueStatuses.InConsultation, entry.StatusCode);
        entry.Complete();
        Assert.Equal(PatientFlowQueueStatuses.Completed, entry.StatusCode);
        Assert.NotNull(entry.CompletedAtUtc);
        Assert.Throws<InvalidOperationException>(() => entry.Cancel("Too late to cancel."));
    }

    [Fact]
    public void Queue_entry_pause_resume_and_cancel_require_valid_transitions()
    {
        var entry = CreateEntry();
        entry.Pause();
        Assert.Equal(PatientFlowQueueStatuses.Paused, entry.StatusCode);
        Assert.Throws<InvalidOperationException>(() => entry.Call());
        entry.Resume();
        Assert.Equal(PatientFlowQueueStatuses.Waiting, entry.StatusCode);
        entry.Cancel("Patient left before being called.");
        Assert.Equal(PatientFlowQueueStatuses.Cancelled, entry.StatusCode);
        Assert.NotNull(entry.CancelledAtUtc);
        Assert.Throws<InvalidOperationException>(() => entry.Resume());
    }

    [Fact]
    public void Queue_priority_requires_reason_and_rejects_terminal_entries()
    {
        var entry = CreateEntry();
        Assert.Throws<ArgumentException>(() => entry.ChangePriority(PatientFlowQueuePriorities.Urgent, " "));
        entry.ChangePriority(PatientFlowQueuePriorities.Urgent, "Clinical triage assessment.");
        Assert.Equal(PatientFlowQueuePriorities.Urgent, entry.PriorityCode);
        entry.Call();
        entry.StartConsultation();
        entry.Complete();
        Assert.Throws<InvalidOperationException>(() =>
            entry.ChangePriority(PatientFlowQueuePriorities.Priority, "After completion."));
    }

    [Fact]
    public void Queue_entry_rejects_unknown_visit_types()
    {
        Assert.Throws<ArgumentException>(() => new PatientFlowQueueEntry(Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, "GM-001", "UNSUPPORTED", "key"));
    }

    private static PatientFlowQueueEntry CreateEntry() =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            1, "GM-001", "CONSULTATION", Guid.NewGuid().ToString("N"));
}
