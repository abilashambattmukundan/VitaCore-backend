using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VitaCore.Api.Identity;
using VitaCore.Domain.Auditing;
using VitaCore.Domain.Workforce;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Api.Endpoints;

public sealed record CreateStaffProfileRequest(Guid ExternalIdentityId, string EmployeeNumber,
    string DisplayName, string JobTitle, string EmploymentType, DateOnly JoinedOn);
public sealed record CreateShiftTemplateRequest(string ShiftCode, string DisplayName,
    string StartsAt, string EndsAt, string? DepartmentCode);
public sealed record CreateShiftAssignmentRequest(Guid StaffProfileId, Guid ShiftTemplateId, DateOnly ShiftDate);
public sealed record CancelShiftAssignmentRequest(string Reason);
public sealed record CreateAttendanceRequest(Guid ShiftAssignmentId, DateOnly AttendanceDate);
public sealed record CreateLeaveRequest(Guid StaffProfileId, string LeaveTypeCode,
    DateOnly StartsOn, DateOnly EndsOn, string Reason);
public sealed record ReviewLeaveRequest(bool Approve, string Reason);

public static class WorkforceEndpoints
{
    public static IEndpointRouteBuilder MapWorkforceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/organizations/{organizationId:guid}/workforce")
            .WithTags("Workforce").RequireAuthorization();
        group.MapGet("/staff", ListStaffAsync).RequireAuthorization(AuthorizationPolicies.StaffRead);
        group.MapPost("/staff", CreateStaffAsync).RequireAuthorization(AuthorizationPolicies.StaffManage);
        group.MapGet("/shifts", ListShiftsAsync).RequireAuthorization(AuthorizationPolicies.ShiftRead);
        group.MapPost("/shifts", CreateShiftAsync).RequireAuthorization(AuthorizationPolicies.ShiftManage);
        group.MapGet("/assignments", ListAssignmentsAsync).RequireAuthorization(AuthorizationPolicies.ShiftRead);
        group.MapPost("/assignments", CreateAssignmentAsync).RequireAuthorization(AuthorizationPolicies.ShiftManage);
        group.MapPost("/assignments/{assignmentId:guid}/cancel", CancelAssignmentAsync).RequireAuthorization(AuthorizationPolicies.ShiftManage);
        group.MapGet("/attendance", ListAttendanceAsync).RequireAuthorization(AuthorizationPolicies.AttendanceRead);
        group.MapPost("/attendance/check-in", CheckInAsync).RequireAuthorization(AuthorizationPolicies.AttendanceManage);
        group.MapPost("/attendance/{attendanceId:guid}/check-out", CheckOutAsync).RequireAuthorization(AuthorizationPolicies.AttendanceManage);
        group.MapGet("/leave-requests", ListLeaveAsync).RequireAuthorization(AuthorizationPolicies.StaffRead);
        group.MapPost("/leave-requests", CreateLeaveAsync).RequireAuthorization(AuthorizationPolicies.StaffManage);
        group.MapPost("/leave-requests/{requestId:guid}/review", ReviewLeaveAsync).RequireAuthorization(AuthorizationPolicies.LeaveReview);
        return endpoints;
    }

    private static bool TryBranch(HttpContext http, out Guid branchId) =>
        Guid.TryParse(http.Request.Headers["X-Branch-Id"].FirstOrDefault(), out branchId);

    private static async Task<Guid?> CurrentIdentityAsync(HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        var tenant = http.User.FindFirstValue("tid");
        var subject = http.User.FindFirstValue("oid");
        if (string.IsNullOrWhiteSpace(tenant) || string.IsNullOrWhiteSpace(subject)) return null;
        return await db.ExternalIdentities.Where(x => x.IssuerTenantId == tenant &&
            x.SubjectObjectId == subject && x.IsActive).Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
    }

    private static async Task<bool> HasBranchMembershipAsync(VitaCoreDbContext db,
        Guid organizationId, Guid branchId, Guid identityId, CancellationToken ct) =>
        await db.ExternalIdentities.AnyAsync(identity => identity.Id == identityId && identity.IsActive, ct) &&
        await db.OrganizationMemberships.AnyAsync(x => x.OrganizationId == organizationId &&
            x.ExternalIdentityId == identityId && x.IsActive &&
            db.BranchMemberships.Any(b => b.OrganizationMembershipId == x.Id &&
                b.BranchId == branchId && b.IsActive), ct);

    private static async Task<bool> CanAccessAsync(HttpContext http, VitaCoreDbContext db,
        Guid organizationId, Guid branchId, CancellationToken ct)
    {
        var actor = await CurrentIdentityAsync(http, db, ct);
        return actor.HasValue && await HasBranchMembershipAsync(db, organizationId, branchId, actor.Value, ct);
    }

    private static async Task AddAuditAsync(HttpContext http, VitaCoreDbContext db,
        Guid organizationId, Guid actorId, string action, string resourceType, Guid resourceId)
    {
        db.AuditEvents.Add(new AuditEvent(actorId, organizationId, action, resourceType,
            resourceId.ToString(), "SUCCESS", http.TraceIdentifier));
        await Task.CompletedTask;
    }

    private static object Map(StaffProfile x) => new
    {
        x.Id, x.ExternalIdentityId, x.EmployeeNumber, x.DisplayName, x.JobTitle,
        x.EmploymentType, x.JoinedOn, x.StatusCode
    };
    private static object Map(ShiftTemplate x) => new
    {
        x.Id, x.ShiftCode, x.DisplayName, startsAt = x.StartsAt.ToString("HH:mm"),
        endsAt = x.EndsAt.ToString("HH:mm"), x.DepartmentCode, x.IsActive
    };
    private static object Map(ShiftAssignment x) => new
    {
        x.Id, x.StaffProfileId, x.ShiftTemplateId, x.ShiftDate, x.StatusCode, x.Version
    };
    private static object Map(AttendanceRecord x) => new
    {
        x.Id, x.StaffProfileId, x.ShiftAssignmentId, x.AttendanceDate, x.StatusCode,
        x.SourceCode, x.CheckedInAtUtc, x.CheckedOutAtUtc, x.Version
    };
    private static object Map(WorkforceLeaveRequest x) => new
    {
        x.Id, x.StaffProfileId, x.LeaveTypeCode, x.StartsOn, x.EndsOn, x.Reason,
        x.StatusCode, x.RequestedAtUtc, x.ReviewedByIdentityId, x.ReviewedAtUtc, x.ReviewReason, x.Version
    };

    private static async Task<IResult> ListStaffAsync(Guid organizationId, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch) || !await CanAccessAsync(http, db, organizationId, branch, ct)) return Results.Forbid();
        var rows = await db.StaffProfiles.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch)
            .OrderBy(x => x.EmployeeNumber).Take(500).ToListAsync(ct);
        return Results.Ok(rows.Select(Map));
    }

    private static async Task<IResult> CreateStaffAsync(Guid organizationId, CreateStaffProfileRequest request,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (!actor.HasValue || !await HasBranchMembershipAsync(db, organizationId, branch, actor.Value, ct)) return Results.Forbid();
        if (!await HasBranchMembershipAsync(db, organizationId, branch, request.ExternalIdentityId, ct))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["externalIdentityId"] = ["Staff identity must have active organization and branch membership."] });
        StaffProfile profile;
        try { profile = new StaffProfile(organizationId, branch, request.ExternalIdentityId,
            request.EmployeeNumber, request.DisplayName, request.JobTitle, request.EmploymentType, request.JoinedOn); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["staff"] = [ex.Message] }); }
        db.StaffProfiles.Add(profile);
        await AddAuditAsync(http, db, organizationId, actor.Value, "WORKFORCE_STAFF_CREATED", "StaffProfile", profile.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Results.Conflict(new { code = "STAFF_PROFILE_CONFLICT", message = "Employee number or identity is already registered in this branch." }); }
        return Results.Created($"/api/v1/organizations/{organizationId}/workforce/staff/{profile.Id}", Map(profile));
    }

    private static async Task<IResult> ListShiftsAsync(Guid organizationId, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch) || !await CanAccessAsync(http, db, organizationId, branch, ct)) return Results.Forbid();
        var rows = await db.ShiftTemplates.AsNoTracking().Where(x => x.OrganizationId == organizationId &&
            x.BranchId == branch && x.IsActive).OrderBy(x => x.ShiftCode).Take(200).ToListAsync(ct);
        return Results.Ok(rows.Select(Map));
    }

    private static async Task<IResult> CreateShiftAsync(Guid organizationId, CreateShiftTemplateRequest request,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (!actor.HasValue || !await HasBranchMembershipAsync(db, organizationId, branch, actor.Value, ct)) return Results.Forbid();
        if (!TimeOnly.TryParse(request.StartsAt, out var starts) || !TimeOnly.TryParse(request.EndsAt, out var ends))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["time"] = ["Start and end must be valid local times (HH:mm)."] });
        var normalizedDepartment = string.IsNullOrWhiteSpace(request.DepartmentCode)
            ? null : request.DepartmentCode.Trim().ToUpperInvariant();
        if (normalizedDepartment is not null && !await db.ClinicalDepartments.AnyAsync(x =>
            x.OrganizationId == organizationId && x.BranchId == branch &&
            x.DepartmentCode == normalizedDepartment && x.IsActive, ct))
            return Results.ValidationProblem(new Dictionary<string, string[]> {
                ["departmentCode"] = ["Department code must identify an active department in the selected branch."]
            });
        ShiftTemplate shift;
        try { shift = new ShiftTemplate(organizationId, branch, request.ShiftCode, request.DisplayName,
            starts, ends, normalizedDepartment); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["shift"] = [ex.Message] }); }
        db.ShiftTemplates.Add(shift);
        await AddAuditAsync(http, db, organizationId, actor.Value, "WORKFORCE_SHIFT_TEMPLATE_CREATED", "ShiftTemplate", shift.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Results.Conflict(new { code = "SHIFT_CODE_CONFLICT", message = "Shift code already exists in this branch." }); }
        return Results.Created($"/api/v1/organizations/{organizationId}/workforce/shifts/{shift.Id}", Map(shift));
    }

    private static async Task<IResult> ListAssignmentsAsync(Guid organizationId, DateOnly? from,
        DateOnly? to, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch) || !await CanAccessAsync(http, db, organizationId, branch, ct)) return Results.Forbid();
        if (from.HasValue && to.HasValue && to < from) return Results.BadRequest(new { code = "INVALID_DATE_RANGE" });
        var query = db.ShiftAssignments.AsNoTracking().Where(x => x.OrganizationId == organizationId && x.BranchId == branch);
        if (from.HasValue) query = query.Where(x => x.ShiftDate >= from.Value);
        if (to.HasValue) query = query.Where(x => x.ShiftDate <= to.Value);
        return Results.Ok((await query.OrderBy(x => x.ShiftDate).Take(500).ToListAsync(ct)).Select(Map));
    }

    private static async Task<IResult> CreateAssignmentAsync(Guid organizationId, CreateShiftAssignmentRequest request,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (!actor.HasValue || !await HasBranchMembershipAsync(db, organizationId, branch, actor.Value, ct)) return Results.Forbid();
        var staff = await db.StaffProfiles.SingleOrDefaultAsync(x => x.Id == request.StaffProfileId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.StatusCode == WorkforceStatuses.Active, ct);
        var shift = await db.ShiftTemplates.SingleOrDefaultAsync(x => x.Id == request.ShiftTemplateId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.IsActive, ct);
        if (staff is null || shift is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["assignment"] = ["Active staff and shift template must belong to the selected branch."] });
        var assignment = new ShiftAssignment(organizationId, branch, staff.Id, shift.Id, request.ShiftDate, actor.Value);
        db.ShiftAssignments.Add(assignment);
        await AddAuditAsync(http, db, organizationId, actor.Value, "WORKFORCE_SHIFT_ASSIGNED", "ShiftAssignment", assignment.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Results.Conflict(new { code = "SHIFT_ASSIGNMENT_CONFLICT", message = "Staff already has a shift assignment for this date." }); }
        return Results.Created($"/api/v1/organizations/{organizationId}/workforce/assignments/{assignment.Id}", Map(assignment));
    }

    private static async Task<IResult> CancelAssignmentAsync(Guid organizationId, Guid assignmentId,
        CancelShiftAssignmentRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (!actor.HasValue || !await HasBranchMembershipAsync(db, organizationId, branch, actor.Value, ct)) return Results.Forbid();
        var row = await db.ShiftAssignments.SingleOrDefaultAsync(x => x.Id == assignmentId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (row is null) return Results.NotFound();
        try { row.Cancel(request.Reason); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { code = "SHIFT_NOT_CANCELLABLE", message = ex.Message }); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = [ex.Message] }); }
        await AddAuditAsync(http, db, organizationId, actor.Value, "WORKFORCE_SHIFT_CANCELLED", "ShiftAssignment", row.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(new { code = "CONCURRENT_UPDATE" }); }
        return Results.Ok(Map(row));
    }

    private static async Task<IResult> ListAttendanceAsync(Guid organizationId, DateOnly? date,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch) || !await CanAccessAsync(http, db, organizationId, branch, ct)) return Results.Forbid();
        var query = db.AttendanceRecords.AsNoTracking().Where(x => x.OrganizationId == organizationId && x.BranchId == branch);
        if (date.HasValue) query = query.Where(x => x.AttendanceDate == date.Value);
        return Results.Ok((await query.OrderByDescending(x => x.CheckedInAtUtc).Take(500).ToListAsync(ct)).Select(Map));
    }

    private static async Task<IResult> CheckInAsync(Guid organizationId, CreateAttendanceRequest request,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (!actor.HasValue || !await HasBranchMembershipAsync(db, organizationId, branch, actor.Value, ct)) return Results.Forbid();
        var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(key) || key.Trim().Length > 120) return Results.BadRequest(new { code = "IDEMPOTENCY_KEY_REQUIRED", message = "Idempotency-Key must contain 1 to 120 characters." });
        var existing = await db.AttendanceRecords.AsNoTracking().SingleOrDefaultAsync(x =>
            x.OrganizationId == organizationId && x.BranchId == branch &&
            x.RecordedByIdentityId == actor.Value && x.IdempotencyKey == key, ct);
        if (existing is not null)
        {
            if (existing.ShiftAssignmentId != request.ShiftAssignmentId || existing.AttendanceDate != request.AttendanceDate)
                return Results.Conflict(new { code = "IDEMPOTENCY_KEY_REUSED" });
            return Results.Ok(Map(existing));
        }
        var assignment = await db.ShiftAssignments.SingleOrDefaultAsync(x => x.Id == request.ShiftAssignmentId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.StatusCode == WorkforceStatuses.Scheduled, ct);
        if (assignment is null || assignment.ShiftDate != request.AttendanceDate)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["shiftAssignmentId"] = ["An active shift assignment for the attendance date is required."] });
        var staff = await db.StaffProfiles.SingleOrDefaultAsync(x => x.Id == assignment.StaffProfileId &&
            x.OrganizationId == organizationId && x.BranchId == branch &&
            x.StatusCode == WorkforceStatuses.Active, ct);
        if (staff is null) return Results.Conflict(new { code = "STAFF_NOT_ACTIVE" });
        var record = new AttendanceRecord(organizationId, branch, staff.Id, assignment.Id,
            request.AttendanceDate, actor.Value, key);
        db.AttendanceRecords.Add(record);
        await AddAuditAsync(http, db, organizationId, actor.Value, "WORKFORCE_ATTENDANCE_CHECKED_IN", "AttendanceRecord", record.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Results.Conflict(new { code = "ATTENDANCE_ALREADY_RECORDED" }); }
        return Results.Created($"/api/v1/organizations/{organizationId}/workforce/attendance/{record.Id}", Map(record));
    }

    private static async Task<IResult> CheckOutAsync(Guid organizationId, Guid attendanceId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (!actor.HasValue || !await HasBranchMembershipAsync(db, organizationId, branch, actor.Value, ct)) return Results.Forbid();
        var row = await db.AttendanceRecords.SingleOrDefaultAsync(x => x.Id == attendanceId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (row is null) return Results.NotFound();
        try { row.CheckOut(); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { code = "ATTENDANCE_ALREADY_CHECKED_OUT", message = ex.Message }); }
        await AddAuditAsync(http, db, organizationId, actor.Value, "WORKFORCE_ATTENDANCE_CHECKED_OUT", "AttendanceRecord", row.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(new { code = "CONCURRENT_UPDATE" }); }
        return Results.Ok(Map(row));
    }

    private static async Task<IResult> ListLeaveAsync(Guid organizationId, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch) || !await CanAccessAsync(http, db, organizationId, branch, ct)) return Results.Forbid();
        var rows = await db.WorkforceLeaveRequests.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch)
            .OrderByDescending(x => x.RequestedAtUtc).Take(500).ToListAsync(ct);
        return Results.Ok(rows.Select(Map));
    }

    private static async Task<IResult> CreateLeaveAsync(Guid organizationId, CreateLeaveRequest request,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (!actor.HasValue || !await HasBranchMembershipAsync(db, organizationId, branch, actor.Value, ct)) return Results.Forbid();
        var staff = await db.StaffProfiles.SingleOrDefaultAsync(x => x.Id == request.StaffProfileId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.StatusCode == WorkforceStatuses.Active, ct);
        if (staff is null) return Results.NotFound();
        var overlapping = await db.WorkforceLeaveRequests.AnyAsync(x =>
            x.OrganizationId == organizationId && x.BranchId == branch && x.StaffProfileId == staff.Id &&
            (x.StatusCode == WorkforceStatuses.Pending || x.StatusCode == WorkforceStatuses.Approved) &&
            x.StartsOn <= request.EndsOn && x.EndsOn >= request.StartsOn, ct);
        if (overlapping) return Results.Conflict(new { code = "LEAVE_DATE_CONFLICT",
            message = "A pending or approved leave request already overlaps these dates." });
        WorkforceLeaveRequest leave;
        try { leave = new WorkforceLeaveRequest(organizationId, branch, staff.Id,
            request.LeaveTypeCode, request.StartsOn, request.EndsOn, request.Reason, actor.Value); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["leave"] = [ex.Message] }); }
        db.WorkforceLeaveRequests.Add(leave);
        await AddAuditAsync(http, db, organizationId, actor.Value, "WORKFORCE_LEAVE_REQUESTED", "WorkforceLeaveRequest", leave.Id);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/organizations/{organizationId}/workforce/leave-requests/{leave.Id}", Map(leave));
    }

    private static async Task<IResult> ReviewLeaveAsync(Guid organizationId, Guid requestId,
        ReviewLeaveRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (!actor.HasValue || !await HasBranchMembershipAsync(db, organizationId, branch, actor.Value, ct)) return Results.Forbid();
        var leave = await db.WorkforceLeaveRequests.SingleOrDefaultAsync(x => x.Id == requestId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (leave is null) return Results.NotFound();
        if (leave.RequestedByIdentityId == actor.Value)
            return Results.Conflict(new { code = "LEAVE_SELF_REVIEW_BLOCKED", message = "A requester cannot review their own leave request." });
        try { leave.Review(request.Approve, actor.Value, request.Reason); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { code = "LEAVE_NOT_PENDING", message = ex.Message }); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = [ex.Message] }); }
        await AddAuditAsync(http, db, organizationId, actor.Value, request.Approve ? "WORKFORCE_LEAVE_APPROVED" : "WORKFORCE_LEAVE_REJECTED", "WorkforceLeaveRequest", leave.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(new { code = "CONCURRENT_UPDATE" }); }
        return Results.Ok(Map(leave));
    }
}
