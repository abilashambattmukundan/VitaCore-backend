using VitaCore.Domain.Common;

namespace VitaCore.Domain.Workforce;

public static class WorkforceStatuses
{
    public const string Active = "ACTIVE";
    public const string OnLeave = "ON_LEAVE";
    public const string Inactive = "INACTIVE";
    public const string Scheduled = "SCHEDULED";
    public const string Cancelled = "CANCELLED";
    public const string Present = "PRESENT";
    public const string Late = "LATE";
    public const string Absent = "ABSENT";
    public const string Pending = "PENDING";
    public const string Approved = "APPROVED";
    public const string Rejected = "REJECTED";
}

public sealed class StaffProfile : Entity
{
    private StaffProfile() { }

    public StaffProfile(Guid organizationId, Guid branchId, Guid externalIdentityId,
        string employeeNumber, string displayName, string jobTitle, string employmentType,
        DateOnly joinedOn)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || externalIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch and identity are required.");
        OrganizationId = organizationId;
        BranchId = branchId;
        ExternalIdentityId = externalIdentityId;
        EmployeeNumber = Required(employeeNumber, 40, nameof(employeeNumber)).ToUpperInvariant();
        DisplayName = Required(displayName, 160, nameof(displayName));
        JobTitle = Required(jobTitle, 120, nameof(jobTitle));
        EmploymentType = Required(employmentType, 24, nameof(employmentType)).ToUpperInvariant();
        if (EmploymentType is not ("FULL_TIME" or "PART_TIME" or "CONTRACT" or "TEMPORARY"))
            throw new ArgumentException("Unsupported employment type.", nameof(employmentType));
        JoinedOn = joinedOn;
        StatusCode = WorkforceStatuses.Active;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid ExternalIdentityId { get; private set; }
    public string EmployeeNumber { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public string JobTitle { get; private set; } = string.Empty;
    public string EmploymentType { get; private set; } = string.Empty;
    public DateOnly JoinedOn { get; private set; }
    public string StatusCode { get; private set; } = WorkforceStatuses.Active;

    public void UpdateProfile(string displayName, string jobTitle, string employmentType)
    {
        DisplayName = Required(displayName, 160, nameof(displayName));
        JobTitle = Required(jobTitle, 120, nameof(jobTitle));
        var type = Required(employmentType, 24, nameof(employmentType)).ToUpperInvariant();
        if (type is not ("FULL_TIME" or "PART_TIME" or "CONTRACT" or "TEMPORARY"))
            throw new ArgumentException("Unsupported employment type.", nameof(employmentType));
        EmploymentType = type;
        MarkUpdated();
    }

    public void SetStatus(string statusCode)
    {
        if (statusCode is not (WorkforceStatuses.Active or WorkforceStatuses.OnLeave or WorkforceStatuses.Inactive))
            throw new ArgumentException("Unsupported staff status.", nameof(statusCode));
        StatusCode = statusCode;
        MarkUpdated();
    }

    private static string Required(string value, int max, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max)
            throw new ArgumentException($"A value up to {max} characters is required.", name);
        return value.Trim();
    }
}

public sealed class ShiftTemplate : Entity
{
    private ShiftTemplate() { }

    public ShiftTemplate(Guid organizationId, Guid branchId, string shiftCode,
        string displayName, TimeOnly startsAt, TimeOnly endsAt, string? departmentCode)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty)
            throw new ArgumentException("Organization and branch are required.");
        if (startsAt == endsAt) throw new ArgumentException("Shift start and end cannot be equal.");
        OrganizationId = organizationId;
        BranchId = branchId;
        ShiftCode = Required(shiftCode, 32, nameof(shiftCode)).ToUpperInvariant();
        DisplayName = Required(displayName, 100, nameof(displayName));
        StartsAt = startsAt;
        EndsAt = endsAt;
        DepartmentCode = string.IsNullOrWhiteSpace(departmentCode) ? null : Required(departmentCode, 60, nameof(departmentCode)).ToUpperInvariant();
        IsActive = true;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public string ShiftCode { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public TimeOnly StartsAt { get; private set; }
    public TimeOnly EndsAt { get; private set; }
    public string? DepartmentCode { get; private set; }
    public bool IsActive { get; private set; }

    public void Deactivate()
    {
        IsActive = false;
        MarkUpdated();
    }

    private static string Required(string value, int max, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max)
            throw new ArgumentException($"A value up to {max} characters is required.", name);
        return value.Trim();
    }
}

public sealed class ShiftAssignment : Entity
{
    private ShiftAssignment() { }

    public ShiftAssignment(Guid organizationId, Guid branchId, Guid staffProfileId,
        Guid shiftTemplateId, DateOnly shiftDate, Guid assignedByIdentityId)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || staffProfileId == Guid.Empty ||
            shiftTemplateId == Guid.Empty || assignedByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch, staff, shift and assigning identity are required.");
        OrganizationId = organizationId;
        BranchId = branchId;
        StaffProfileId = staffProfileId;
        ShiftTemplateId = shiftTemplateId;
        ShiftDate = shiftDate;
        AssignedByIdentityId = assignedByIdentityId;
        StatusCode = WorkforceStatuses.Scheduled;
        Version = 1;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid StaffProfileId { get; private set; }
    public Guid ShiftTemplateId { get; private set; }
    public DateOnly ShiftDate { get; private set; }
    public Guid AssignedByIdentityId { get; private set; }
    public string StatusCode { get; private set; } = WorkforceStatuses.Scheduled;
    public string? CancellationReason { get; private set; }
    public int Version { get; private set; }

    public void Cancel(string reason)
    {
        if (StatusCode != WorkforceStatuses.Scheduled)
            throw new InvalidOperationException("Only scheduled shifts can be cancelled.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 1000)
            throw new ArgumentException("A cancellation reason up to 1000 characters is required.", nameof(reason));
        CancellationReason = reason.Trim();
        StatusCode = WorkforceStatuses.Cancelled;
        Version++;
        MarkUpdated();
    }
}

public sealed class AttendanceRecord : Entity
{
    private AttendanceRecord() { }

    public AttendanceRecord(Guid organizationId, Guid branchId, Guid staffProfileId,
        Guid shiftAssignmentId, DateOnly attendanceDate, Guid recordedByIdentityId,
        string idempotencyKey, DateTimeOffset? checkedInAtUtc = null)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || staffProfileId == Guid.Empty ||
            shiftAssignmentId == Guid.Empty || recordedByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch, staff, shift and actor are required.");
        OrganizationId = organizationId;
        BranchId = branchId;
        StaffProfileId = staffProfileId;
        ShiftAssignmentId = shiftAssignmentId;
        AttendanceDate = attendanceDate;
        RecordedByIdentityId = recordedByIdentityId;
        IdempotencyKey = Required(idempotencyKey, 120, nameof(idempotencyKey));
        CheckedInAtUtc = checkedInAtUtc ?? DateTimeOffset.UtcNow;
        SourceCode = "MANUAL";
        StatusCode = WorkforceStatuses.Present;
        Version = 1;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid StaffProfileId { get; private set; }
    public Guid ShiftAssignmentId { get; private set; }
    public DateOnly AttendanceDate { get; private set; }
    public Guid RecordedByIdentityId { get; private set; }
    public string IdempotencyKey { get; private set; } = string.Empty;
    public string SourceCode { get; private set; } = "MANUAL";
    public string StatusCode { get; private set; } = WorkforceStatuses.Present;
    public DateTimeOffset CheckedInAtUtc { get; private set; }
    public DateTimeOffset? CheckedOutAtUtc { get; private set; }
    public int Version { get; private set; }

    public void CheckOut(DateTimeOffset? now = null)
    {
        if (CheckedOutAtUtc.HasValue) throw new InvalidOperationException("Attendance is already checked out.");
        var at = now ?? DateTimeOffset.UtcNow;
        if (at < CheckedInAtUtc) throw new InvalidOperationException("Check-out cannot precede check-in.");
        CheckedOutAtUtc = at;
        Version++;
        MarkUpdated(at);
    }

    private static string Required(string value, int max, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max)
            throw new ArgumentException($"A value up to {max} characters is required.", name);
        return value.Trim();
    }
}

public sealed class WorkforceLeaveRequest : Entity
{
    private WorkforceLeaveRequest() { }

    public WorkforceLeaveRequest(Guid organizationId, Guid branchId, Guid staffProfileId,
        string leaveTypeCode, DateOnly startsOn, DateOnly endsOn, string reason,
        Guid requestedByIdentityId)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || staffProfileId == Guid.Empty ||
            requestedByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch, staff and requester are required.");
        if (endsOn < startsOn) throw new ArgumentException("Leave end date must not precede start date.");
        OrganizationId = organizationId;
        BranchId = branchId;
        StaffProfileId = staffProfileId;
        LeaveTypeCode = Required(leaveTypeCode, 32, nameof(leaveTypeCode)).ToUpperInvariant();
        if (LeaveTypeCode is not ("ANNUAL" or "SICK" or "PERSONAL" or "MATERNITY_PATERNITY" or "COMPENSATORY"))
            throw new ArgumentException("Unsupported leave type.", nameof(leaveTypeCode));
        StartsOn = startsOn;
        EndsOn = endsOn;
        Reason = Required(reason, 1000, nameof(reason));
        RequestedByIdentityId = requestedByIdentityId;
        StatusCode = WorkforceStatuses.Pending;
        RequestedAtUtc = DateTimeOffset.UtcNow;
        Version = 1;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid StaffProfileId { get; private set; }
    public string LeaveTypeCode { get; private set; } = string.Empty;
    public DateOnly StartsOn { get; private set; }
    public DateOnly EndsOn { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public Guid RequestedByIdentityId { get; private set; }
    public string StatusCode { get; private set; } = WorkforceStatuses.Pending;
    public DateTimeOffset RequestedAtUtc { get; private set; }
    public Guid? ReviewedByIdentityId { get; private set; }
    public DateTimeOffset? ReviewedAtUtc { get; private set; }
    public string? ReviewReason { get; private set; }
    public int Version { get; private set; }

    public void Review(bool approve, Guid reviewerIdentityId, string reason, DateTimeOffset? now = null)
    {
        if (StatusCode != WorkforceStatuses.Pending)
            throw new InvalidOperationException("Only pending leave requests can be reviewed.");
        if (reviewerIdentityId == Guid.Empty) throw new ArgumentException("Reviewer identity is required.");
        ReviewedByIdentityId = reviewerIdentityId;
        ReviewedAtUtc = now ?? DateTimeOffset.UtcNow;
        ReviewReason = Required(reason, 1000, nameof(reason));
        StatusCode = approve ? WorkforceStatuses.Approved : WorkforceStatuses.Rejected;
        Version++;
        MarkUpdated(ReviewedAtUtc);
    }

    private static string Required(string value, int max, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max)
            throw new ArgumentException($"A value up to {max} characters is required.", name);
        return value.Trim();
    }
}
