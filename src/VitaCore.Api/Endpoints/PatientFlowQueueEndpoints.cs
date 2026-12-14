using System.Data;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VitaCore.Api.Identity;
using VitaCore.Domain.Auditing;
using VitaCore.Domain.Clinical;
using VitaCore.Domain.Queue;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Api.Endpoints;

public sealed record CheckInPatientQueueRequest(Guid PatientId, Guid DepartmentId, string VisitTypeCode);
public sealed record UpdatePatientQueueStatusRequest(string StatusCode, string? Reason);
public sealed record UpdatePatientQueuePriorityRequest(string PriorityCode, string Reason);
public sealed record PatientFlowQueueEntryResponse(Guid Id, Guid PatientId, Guid DepartmentId,
    string DepartmentCode, string DepartmentName, int QueueNumber, string Token, string VisitTypeCode,
    string PriorityCode, string StatusCode, DateTimeOffset CheckedInAtUtc, DateTimeOffset? CalledAtUtc,
    DateTimeOffset? StartedAtUtc, DateTimeOffset? CompletedAtUtc, DateTimeOffset? CancelledAtUtc,
    DateTimeOffset? PausedAtUtc, int WaitingMinutes, int Version);
public sealed record PatientFlowQueueEventResponse(Guid Id, string EventCode, string? FromStatusCode,
    string ToStatusCode, string? FromPriorityCode, string? ToPriorityCode, string? Reason,
    Guid ActorIdentityId, DateTimeOffset OccurredAtUtc);

public static class PatientFlowQueueEndpoints
{
    public static IEndpointRouteBuilder MapPatientFlowQueueEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/organizations/{organizationId:guid}/queue")
            .WithTags("Patient flow queue").RequireAuthorization();
        group.MapGet("/entries", ListEntriesAsync).RequireAuthorization(AuthorizationPolicies.QueueRead);
        group.MapPost("/check-ins", CheckInAsync).RequireAuthorization(AuthorizationPolicies.QueueCheckIn);
        group.MapPost("/departments/{departmentId:guid}/call-next", CallNextAsync)
            .RequireAuthorization(AuthorizationPolicies.QueueCallNext);
        group.MapPost("/entries/{queueEntryId:guid}/status", UpdateStatusAsync)
            .RequireAuthorization(AuthorizationPolicies.QueueManage);
        group.MapPost("/entries/{queueEntryId:guid}/priority", UpdatePriorityAsync)
            .RequireAuthorization(AuthorizationPolicies.QueueTriage);
        group.MapGet("/entries/{queueEntryId:guid}/events", ListEventsAsync)
            .RequireAuthorization(AuthorizationPolicies.QueueRead);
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
                x.SubjectObjectId == subject && x.IsActive)
            .Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
    }

    private static Task<bool> IsDepartmentMemberAsync(VitaCoreDbContext db, Guid organizationId,
        Guid branchId, Guid departmentId, Guid actorId, CancellationToken ct) =>
        db.ClinicalDepartmentMemberships.AnyAsync(x => x.OrganizationId == organizationId &&
            x.BranchId == branchId && x.DepartmentId == departmentId &&
            x.ExternalIdentityId == actorId && x.IsActive, ct);

    private static async Task AddAuditAsync(HttpContext http, VitaCoreDbContext db,
        Guid organizationId, Guid actorId, string action, string resourceType, Guid resourceId,
        CancellationToken ct)
    {
        db.AuditEvents.Add(new AuditEvent(actorId, organizationId, action, resourceType,
            resourceId.ToString(), "SUCCESS", http.TraceIdentifier));
        await Task.CompletedTask;
    }

    private static string TokenPrefix(string departmentCode)
    {
        var segments = departmentCode.Split('_', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (segments.Length > 1)
            return string.Concat(segments.Select(x => x[..1])).ToUpperInvariant();
        return departmentCode[..Math.Min(3, departmentCode.Length)].ToUpperInvariant();
    }

    private static PatientFlowQueueEntryResponse Map(PatientFlowQueueEntry entry,
        ClinicalDepartment department, DateTimeOffset now)
    {
        var waitedUntil = entry.CalledAtUtc ?? entry.PausedAtUtc ?? now;
        var elapsedSeconds = (waitedUntil - entry.CheckedInAtUtc).TotalSeconds - entry.TotalPausedSeconds;
        var waitingMinutes = Math.Max(0, (int)(elapsedSeconds / 60));
        return new PatientFlowQueueEntryResponse(entry.Id, entry.PatientId, entry.DepartmentId,
            department.DepartmentCode, department.DisplayName, entry.QueueNumber, entry.Token,
            entry.VisitTypeCode, entry.PriorityCode, entry.StatusCode, entry.CheckedInAtUtc,
            entry.CalledAtUtc, entry.StartedAtUtc, entry.CompletedAtUtc, entry.CancelledAtUtc,
            entry.PausedAtUtc, waitingMinutes, entry.Version);
    }

    private static PatientFlowQueueEventResponse Map(PatientFlowQueueEvent entry) =>
        new(entry.Id, entry.EventCode, entry.FromStatusCode, entry.ToStatusCode,
            entry.FromPriorityCode, entry.ToPriorityCode, entry.Reason, entry.ActorIdentityId, entry.OccurredAtUtc);

    private static IResult ConcurrencyConflict() =>
        Results.Conflict(new { code = "QUEUE_CONCURRENT_UPDATE", message = "The queue changed. Refresh and retry." });

    private static async Task<IResult> ListEntriesAsync(Guid organizationId, Guid? departmentId,
        string? statusCode, string? priorityCode, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var query = from entry in db.PatientFlowQueueEntries.AsNoTracking()
                    join department in db.ClinicalDepartments.AsNoTracking()
                        on entry.DepartmentId equals department.Id
                    where entry.OrganizationId == organizationId && entry.BranchId == branch &&
                        department.OrganizationId == organizationId && department.BranchId == branch
                    select new { Entry = entry, Department = department };
        if (departmentId.HasValue) query = query.Where(x => x.Entry.DepartmentId == departmentId.Value);
        if (!string.IsNullOrWhiteSpace(statusCode))
            query = query.Where(x => x.Entry.StatusCode == statusCode.Trim().ToUpperInvariant());
        if (!string.IsNullOrWhiteSpace(priorityCode))
            query = query.Where(x => x.Entry.PriorityCode == priorityCode.Trim().ToUpperInvariant());
        var rows = await query.OrderBy(x => x.Entry.StatusCode == PatientFlowQueueStatuses.Waiting ? 0 : 1)
            .ThenBy(x => x.Entry.PriorityCode == PatientFlowQueuePriorities.Urgent ? 0 :
                x.Entry.PriorityCode == PatientFlowQueuePriorities.Priority ? 1 : 2)
            .ThenBy(x => x.Entry.CheckedInAtUtc).Take(1000).ToListAsync(ct);
        db.AuditEvents.Add(new AuditEvent(actor.Value, organizationId, "PATIENT_FLOW_QUEUE_ACCESSED",
            "PatientFlowQueue", branch.ToString(), "SUCCESS", http.TraceIdentifier));
        await db.SaveChangesAsync(ct);
        var now = DateTimeOffset.UtcNow;
        return Results.Ok(rows.Select(x => Map(x.Entry, x.Department, now)));
    }

    private static async Task<IResult> CheckInAsync(Guid organizationId, CheckInPatientQueueRequest request,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var idempotencyKey = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            return Results.BadRequest(new { code = "IDEMPOTENCY_KEY_REQUIRED", message = "Idempotency-Key header is required." });
        idempotencyKey = idempotencyKey.Trim();
        if (idempotencyKey.Length > 120)
            return Results.BadRequest(new { code = "IDEMPOTENCY_KEY_INVALID", message = "Idempotency-Key must not exceed 120 characters." });

        var visitTypeCode = request.VisitTypeCode?.Trim().ToUpperInvariant();
        if (visitTypeCode is not ("CONSULTATION" or "FOLLOW_UP" or "REVIEW" or "PROCEDURE_REVIEW" or "LABORATORY" or "IMAGING" or "EMERGENCY"))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["visitTypeCode"] = ["Unsupported visit type."] });

        var existing = await db.PatientFlowQueueEntries.SingleOrDefaultAsync(x =>
            x.OrganizationId == organizationId && x.BranchId == branch &&
            x.CreatedByIdentityId == actor.Value && x.IdempotencyKey == idempotencyKey, ct);
        if (existing is not null)
        {
            if (existing.PatientId == request.PatientId && existing.DepartmentId == request.DepartmentId &&
                string.Equals(existing.VisitTypeCode, visitTypeCode, StringComparison.Ordinal))
            {
                var existingDepartment = await db.ClinicalDepartments.SingleAsync(x =>
                    x.Id == existing.DepartmentId && x.OrganizationId == organizationId && x.BranchId == branch, ct);
                return Results.Ok(Map(existing, existingDepartment, DateTimeOffset.UtcNow));
            }
            return Results.Conflict(new { code = "IDEMPOTENCY_KEY_REUSED", message = "Idempotency key was already used for a different queue entry." });
        }

        var patient = await db.Patients.SingleOrDefaultAsync(x => x.Id == request.PatientId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.IsActive, ct);
        if (patient is null) return Results.ValidationProblem(new Dictionary<string, string[]> {
            ["patientId"] = ["An active patient in the selected branch is required."]
        });
        var department = await db.ClinicalDepartments.SingleOrDefaultAsync(x =>
            x.Id == request.DepartmentId && x.OrganizationId == organizationId &&
            x.BranchId == branch && x.IsActive, ct);
        if (department is null) return Results.ValidationProblem(new Dictionary<string, string[]> {
            ["departmentId"] = ["An active department in the selected branch is required."]
        });

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var sequence = await db.PatientFlowQueueSequences.SingleOrDefaultAsync(x =>
                x.OrganizationId == organizationId && x.BranchId == branch && x.DepartmentId == department.Id, ct);
            if (sequence is null)
            {
                sequence = new PatientFlowQueueSequence(organizationId, branch, department.Id);
                db.PatientFlowQueueSequences.Add(sequence);
            }
            var number = sequence.IssueNextNumber();
            await db.SaveChangesAsync(ct);

            var token = $"{TokenPrefix(department.DepartmentCode)}-{number:D3}";
            var entry = new PatientFlowQueueEntry(organizationId, branch, department.Id, patient.Id,
                actor.Value, number, token, visitTypeCode, idempotencyKey);
            db.PatientFlowQueueEntries.Add(entry);
            db.PatientFlowQueueEvents.Add(new PatientFlowQueueEvent(organizationId, branch, entry.Id,
                actor.Value, "CHECKED_IN", null, PatientFlowQueueStatuses.Waiting, null,
                PatientFlowQueuePriorities.Routine, "Walk-in patient checked in."));
            await AddAuditAsync(http, db, organizationId, actor.Value, "PATIENT_QUEUE_CHECKED_IN",
                "PatientFlowQueueEntry", entry.Id, ct);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Results.Created($"/api/v1/organizations/{organizationId}/queue/entries/{entry.Id}",
                Map(entry, department, DateTimeOffset.UtcNow));
        }
        catch (DbUpdateConcurrencyException) { await transaction.RollbackAsync(ct); return ConcurrencyConflict(); }
        catch (DbUpdateException) { await transaction.RollbackAsync(ct); return Results.Conflict(new { code = "QUEUE_CHECKIN_CONFLICT", message = "Queue token or idempotency state conflicted. Retry with the same key." }); }
    }

    private static async Task<IResult> CallNextAsync(Guid organizationId, Guid departmentId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var department = await db.ClinicalDepartments.SingleOrDefaultAsync(x => x.Id == departmentId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.IsActive, ct);
        if (department is null) return Results.NotFound();
        if (!await IsDepartmentMemberAsync(db, organizationId, branch, departmentId, actor.Value, ct))
            return Results.Forbid();
        var entry = await db.PatientFlowQueueEntries.Where(x => x.OrganizationId == organizationId &&
                x.BranchId == branch && x.DepartmentId == departmentId &&
                x.StatusCode == PatientFlowQueueStatuses.Waiting)
            .OrderBy(x => x.PriorityCode == PatientFlowQueuePriorities.Urgent ? 0 :
                x.PriorityCode == PatientFlowQueuePriorities.Priority ? 1 : 2)
            .ThenBy(x => x.CheckedInAtUtc).FirstOrDefaultAsync(ct);
        if (entry is null) return Results.NoContent();
        var fromStatus = entry.StatusCode;
        var fromPriority = entry.PriorityCode;
        try { entry.Call(); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        db.PatientFlowQueueEvents.Add(new PatientFlowQueueEvent(organizationId, branch, entry.Id,
            actor.Value, "CALLED", fromStatus, entry.StatusCode, fromPriority, entry.PriorityCode, null));
        await AddAuditAsync(http, db, organizationId, actor.Value, "PATIENT_QUEUE_CALLED",
            "PatientFlowQueueEntry", entry.Id, ct);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return ConcurrencyConflict(); }
        return Results.Ok(Map(entry, department, DateTimeOffset.UtcNow));
    }

    private static async Task<IResult> UpdateStatusAsync(Guid organizationId, Guid queueEntryId,
        UpdatePatientQueueStatusRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var entry = await db.PatientFlowQueueEntries.SingleOrDefaultAsync(x => x.Id == queueEntryId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (entry is null) return Results.NotFound();
        if (!await IsDepartmentMemberAsync(db, organizationId, branch, entry.DepartmentId, actor.Value, ct))
            return Results.Forbid();
        var department = await db.ClinicalDepartments.SingleAsync(x => x.Id == entry.DepartmentId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        var fromStatus = entry.StatusCode;
        var priority = entry.PriorityCode;
        var target = request.StatusCode?.Trim().ToUpperInvariant();
        var eventCode = target switch
        {
            PatientFlowQueueStatuses.InConsultation => "CONSULTATION_STARTED",
            PatientFlowQueueStatuses.Completed => "CONSULTATION_COMPLETED",
            PatientFlowQueueStatuses.Paused => "PAUSED",
            PatientFlowQueueStatuses.Waiting => "RESUMED",
            PatientFlowQueueStatuses.Cancelled => "CANCELLED",
            _ => null
        };
        if (eventCode is null)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["statusCode"] = ["Use call-next for CALLED; this action supports consultation, pause/resume and cancellation transitions."] });
        if (target is PatientFlowQueueStatuses.Paused or PatientFlowQueueStatuses.Cancelled &&
            string.IsNullOrWhiteSpace(request.Reason))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["A reason is required for pause or cancellation."] });
        try
        {
            switch (target)
            {
                case PatientFlowQueueStatuses.InConsultation: entry.StartConsultation(); break;
                case PatientFlowQueueStatuses.Completed: entry.Complete(); break;
                case PatientFlowQueueStatuses.Paused: entry.Pause(); break;
                case PatientFlowQueueStatuses.Waiting: entry.Resume(); break;
                case PatientFlowQueueStatuses.Cancelled: entry.Cancel(request.Reason!); break;
            }
        }
        catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["statusCode"] = [ex.Message] }); }
        db.PatientFlowQueueEvents.Add(new PatientFlowQueueEvent(organizationId, branch, entry.Id,
            actor.Value, eventCode, fromStatus, entry.StatusCode, priority, entry.PriorityCode, request.Reason));
        await AddAuditAsync(http, db, organizationId, actor.Value, $"PATIENT_QUEUE_{eventCode}",
            "PatientFlowQueueEntry", entry.Id, ct);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return ConcurrencyConflict(); }
        return Results.Ok(Map(entry, department, DateTimeOffset.UtcNow));
    }

    private static async Task<IResult> UpdatePriorityAsync(Guid organizationId, Guid queueEntryId,
        UpdatePatientQueuePriorityRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var entry = await db.PatientFlowQueueEntries.SingleOrDefaultAsync(x => x.Id == queueEntryId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (entry is null) return Results.NotFound();
        if (!await IsDepartmentMemberAsync(db, organizationId, branch, entry.DepartmentId, actor.Value, ct))
            return Results.Forbid();
        var department = await db.ClinicalDepartments.SingleAsync(x => x.Id == entry.DepartmentId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        var fromPriority = entry.PriorityCode;
        var fromStatus = entry.StatusCode;
        try { entry.ChangePriority(request.PriorityCode, request.Reason); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["priorityCode"] = [ex.Message] }); }
        db.PatientFlowQueueEvents.Add(new PatientFlowQueueEvent(organizationId, branch, entry.Id,
            actor.Value, "PRIORITY_CHANGED", fromStatus, entry.StatusCode, fromPriority,
            entry.PriorityCode, request.Reason));
        await AddAuditAsync(http, db, organizationId, actor.Value, "PATIENT_QUEUE_PRIORITY_CHANGED",
            "PatientFlowQueueEntry", entry.Id, ct);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return ConcurrencyConflict(); }
        return Results.Ok(Map(entry, department, DateTimeOffset.UtcNow));
    }

    private static async Task<IResult> ListEventsAsync(Guid organizationId, Guid queueEntryId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var exists = await db.PatientFlowQueueEntries.AnyAsync(x => x.Id == queueEntryId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (!exists) return Results.NotFound();
        var rows = await db.PatientFlowQueueEvents.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch && x.QueueEntryId == queueEntryId)
            .OrderBy(x => x.OccurredAtUtc).Take(500).ToListAsync(ct);
        db.AuditEvents.Add(new AuditEvent(actor.Value, organizationId, "PATIENT_QUEUE_HISTORY_ACCESSED",
            "PatientFlowQueueEntry", queueEntryId.ToString(), "SUCCESS", http.TraceIdentifier));
        await db.SaveChangesAsync(ct);
        return Results.Ok(rows.Select(Map));
    }
}
