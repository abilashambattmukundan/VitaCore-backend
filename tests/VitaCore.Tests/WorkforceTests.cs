using VitaCore.Domain.Workforce;
using Xunit;

namespace VitaCore.Tests;

public sealed class WorkforceTests
{
    [Fact]
    public void Staff_profile_requires_a_supported_employment_type()
    {
        Assert.Throws<ArgumentException>(() => new StaffProfile(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "EMP-1",
            "Test Staff", "Nurse", "CASUAL", new DateOnly(2026, 1, 1)));
    }

    [Fact]
    public void Shift_template_rejects_identical_start_and_end()
    {
        var at = new TimeOnly(8, 0);
        Assert.Throws<ArgumentException>(() => new ShiftTemplate(
            Guid.NewGuid(), Guid.NewGuid(), "DAY", "Day shift", at, at, null));
    }

    [Fact]
    public void Shift_assignment_can_only_be_cancelled_once()
    {
        var assignment = new ShiftAssignment(Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 12, 15), Guid.NewGuid());
        assignment.Cancel("Coverage changed.");
        Assert.Equal(WorkforceStatuses.Cancelled, assignment.StatusCode);
        Assert.Equal(2, assignment.Version);
        Assert.Throws<InvalidOperationException>(() => assignment.Cancel("Duplicate cancellation."));
    }

    [Fact]
    public void Attendance_checkout_must_follow_checkin_and_is_single_use()
    {
        var checkIn = DateTimeOffset.Parse("2026-12-15T08:00:00Z");
        var attendance = new AttendanceRecord(Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2026, 12, 15),
            Guid.NewGuid(), "attendance-unique", checkIn);
        Assert.Throws<InvalidOperationException>(() => attendance.CheckOut(checkIn.AddMinutes(-1)));
        attendance.CheckOut(checkIn.AddHours(8));
        Assert.Equal(checkIn.AddHours(8), attendance.CheckedOutAtUtc);
        Assert.Throws<InvalidOperationException>(() => attendance.CheckOut(checkIn.AddHours(9)));
    }

    [Fact]
    public void Leave_request_requires_valid_dates_and_supported_type()
    {
        var org = Guid.NewGuid();
        var branch = Guid.NewGuid();
        var staff = Guid.NewGuid();
        var requester = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => new WorkforceLeaveRequest(org, branch, staff,
            "UNPAID_UNKNOWN", new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 21), "Reason", requester));
        Assert.Throws<ArgumentException>(() => new WorkforceLeaveRequest(org, branch, staff,
            "ANNUAL", new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 20), "Reason", requester));
    }

    [Fact]
    public void Leave_request_requires_reason_and_only_allows_one_review()
    {
        var requester = Guid.NewGuid();
        var leave = new WorkforceLeaveRequest(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "ANNUAL", new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 22),
            "Family commitment", requester);
        Assert.Throws<ArgumentException>(() => leave.Review(true, Guid.NewGuid(), " "));
        leave.Review(true, Guid.NewGuid(), "Approved after coverage check.");
        Assert.Equal(WorkforceStatuses.Approved, leave.StatusCode);
        Assert.Throws<InvalidOperationException>(() => leave.Review(false, Guid.NewGuid(), "Change decision"));
    }
}
