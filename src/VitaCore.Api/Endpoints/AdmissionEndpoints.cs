using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VitaCore.Api.Identity;
using VitaCore.Domain.Admissions;
using VitaCore.Domain.Auditing;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Api.Endpoints;

public sealed record CreateHospitalWardRequest(string WardCode, string DisplayName);
public sealed record CreateHospitalBedRequest(Guid WardId, string BedCode, string RoomNumber, string BedTypeCode);
public sealed record SetHospitalBedStatusRequest(string StatusCode, string? Reason);
public sealed record CreatePatientAdmissionRequest(Guid PatientId, Guid WardId, Guid BedId,
    string AdmissionNumber, string AdmissionReason);
public sealed record TransferPatientAdmissionRequest(Guid TargetWardId, Guid TargetBedId, string Reason);
public sealed record RequestPatientDischargeRequest(string Reason);

public sealed record HospitalWardResponse(Guid Id, string WardCode, string DisplayName, bool IsActive);
public sealed record HospitalBedResponse(Guid Id, Guid WardId, string BedCode, string RoomNumber,
    string BedTypeCode, string StatusCode, int Version);
public sealed record PatientAdmissionResponse(Guid Id, Guid PatientId, Guid WardId, Guid BedId,
    string AdmissionNumber, string AdmissionReason, string StatusCode, DateTimeOffset AdmittedAtUtc,
    DateTimeOffset? DischargeRequestedAtUtc, string? DischargeReason, DateTimeOffset? DischargedAtUtc,
    int Version);
public sealed record PatientAdmissionEventResponse(Guid Id, string EventCode, string? FromStatusCode,
    string ToStatusCode, Guid? FromWardId, Guid? FromBedId, Guid? ToWardId, Guid? ToBedId,
    string? Reason, Guid ActorIdentityId, DateTimeOffset OccurredAtUtc);

public static class AdmissionEndpoints
{
    public static IEndpointRouteBuilder MapAdmissionEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/organizations/{organizationId:guid}")
            .WithTags("Admissions and beds").RequireAuthorization();

        group.MapGet("/wards", ListWardsAsync).RequireAuthorization(AuthorizationPolicies.AdtRead);
        group.MapPost("/wards", CreateWardAsync).RequireAuthorization(AuthorizationPolicies.AdtManage);
        group.MapGet("/beds", ListBedsAsync).RequireAuthorization(AuthorizationPolicies.AdtRead);
        group.MapPost("/beds", CreateBedAsync).RequireAuthorization(AuthorizationPolicies.BedManage);
        group.MapPost("/beds/{bedId:guid}/status", SetBedStatusAsync).RequireAuthorization(AuthorizationPolicies.BedManage);
        group.MapPost("/beds/{bedId:guid}/cleaned", MarkBedCleanAsync).RequireAuthorization(AuthorizationPolicies.HousekeepingManage);
        group.MapGet("/admissions", ListAdmissionsAsync).RequireAuthorization(AuthorizationPolicies.AdtRead);
        group.MapPost("/admissions", CreateAdmissionAsync).RequireAuthorization(AuthorizationPolicies.AdtManage);
        group.MapPost("/admissions/{admissionId:guid}/transfer", TransferAsync).RequireAuthorization(AuthorizationPolicies.AdtManage);
        group.MapPost("/admissions/{admissionId:guid}/request-discharge", RequestDischargeAsync).RequireAuthorization(AuthorizationPolicies.AdtManage);
        group.MapPost("/admissions/{admissionId:guid}/discharge", CompleteDischargeAsync).RequireAuthorization(AuthorizationPolicies.AdtManage);
        group.MapGet("/admissions/{admissionId:guid}/events", ListAdmissionEventsAsync).RequireAuthorization(AuthorizationPolicies.AdtRead);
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

    private static async Task AddAuditAsync(HttpContext http, VitaCoreDbContext db,
        Guid organizationId, Guid actorId, string action, string resourceType, Guid resourceId,
        CancellationToken ct)
    {
        db.AuditEvents.Add(new AuditEvent(actorId, organizationId, action, resourceType,
            resourceId.ToString(), "SUCCESS", http.TraceIdentifier));
        await Task.CompletedTask;
    }

    private static IResult ConcurrencyConflict() =>
        Results.Conflict(new { code = "CONCURRENT_UPDATE", message = "The resource changed. Refresh and retry." });

    private static object Map(HospitalWard x) => new HospitalWardResponse(x.Id, x.WardCode, x.DisplayName, x.IsActive);
    private static object Map(HospitalBed x) => new HospitalBedResponse(x.Id, x.WardId, x.BedCode,
        x.RoomNumber, x.BedTypeCode, x.StatusCode, x.Version);
    private static object Map(PatientAdmission x) => new PatientAdmissionResponse(x.Id, x.PatientId,
        x.WardId, x.BedId, x.AdmissionNumber, x.AdmissionReason, x.StatusCode, x.AdmittedAtUtc,
        x.DischargeRequestedAtUtc, x.DischargeReason, x.DischargedAtUtc, x.Version);
    private static object Map(PatientAdmissionEvent x) => new PatientAdmissionEventResponse(x.Id,
        x.EventCode, x.FromStatusCode, x.ToStatusCode, x.FromWardId, x.FromBedId, x.ToWardId,
        x.ToBedId, x.Reason, x.ActorIdentityId, x.OccurredAtUtc);

    private static async Task<IResult> ListWardsAsync(Guid organizationId, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var rows = await db.HospitalWards.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.BranchId == branch)
            .OrderBy(x => x.WardCode).Take(200).ToListAsync(ct);
        return Results.Ok(rows.Select(Map));
    }

    private static async Task<IResult> CreateWardAsync(Guid organizationId,
        CreateHospitalWardRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        HospitalWard ward;
        try { ward = new HospitalWard(organizationId, branch, actor.Value, request.WardCode, request.DisplayName); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["ward"] = [ex.Message] }); }
        db.HospitalWards.Add(ward);
        await AddAuditAsync(http, db, organizationId, actor.Value, "WARD_CREATED", "HospitalWard", ward.Id, ct);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Results.Conflict(new { code = "WARD_CODE_EXISTS", message = "Ward code already exists in this branch." }); }
        return Results.Created($"/api/v1/organizations/{organizationId}/wards/{ward.Id}", Map(ward));
    }

    private static async Task<IResult> ListBedsAsync(Guid organizationId, Guid? wardId,
        string? statusCode, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var query = db.HospitalBeds.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.BranchId == branch);
        if (wardId.HasValue) query = query.Where(x => x.WardId == wardId.Value);
        if (!string.IsNullOrWhiteSpace(statusCode)) query = query.Where(x => x.StatusCode == statusCode.Trim().ToUpperInvariant());
        var rows = await query.OrderBy(x => x.BedCode).Take(1000).ToListAsync(ct);
        return Results.Ok(rows.Select(Map));
    }

    private static async Task<IResult> CreateBedAsync(Guid organizationId,
        CreateHospitalBedRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var ward = await db.HospitalWards.SingleOrDefaultAsync(x => x.Id == request.WardId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.IsActive, ct);
        if (ward is null) return Results.ValidationProblem(new Dictionary<string, string[]> {
            ["wardId"] = ["An active ward in the selected branch is required."]
        });
        HospitalBed bed;
        try { bed = new HospitalBed(organizationId, branch, ward.Id, actor.Value,
            request.BedCode, request.RoomNumber, request.BedTypeCode); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["bed"] = [ex.Message] }); }
        db.HospitalBeds.Add(bed);
        await AddAuditAsync(http, db, organizationId, actor.Value, "BED_CREATED", "HospitalBed", bed.Id, ct);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Results.Conflict(new { code = "BED_CODE_EXISTS", message = "Bed code already exists in this branch." }); }
        return Results.Created($"/api/v1/organizations/{organizationId}/beds/{bed.Id}", Map(bed));
    }

    private static async Task<IResult> SetBedStatusAsync(Guid organizationId, Guid bedId,
        SetHospitalBedStatusRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var bed = await db.HospitalBeds.SingleOrDefaultAsync(x => x.Id == bedId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (bed is null) return Results.NotFound();
        if (await db.PatientAdmissions.AnyAsync(x => x.BedId == bedId &&
            x.StatusCode != PatientAdmissionStatuses.Discharged, ct))
            return Results.Conflict(new { code = "BED_HAS_ACTIVE_ADMISSION", message = "A bed with an active admission cannot be reserved or placed in maintenance." });
        if (string.IsNullOrWhiteSpace(request.StatusCode))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["statusCode"] = ["Bed status is required."] });
        if (request.Reason?.Trim().Length > 1000)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["Reason must not exceed 1000 characters."] });
        var from = bed.StatusCode;
        try
        {
            if (request.StatusCode.Trim().ToUpperInvariant() == HospitalBedStatuses.Available)
                bed.ReturnToAvailable();
            else
            {
                if (string.IsNullOrWhiteSpace(request.Reason))
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["A reason is required for maintenance or reservation."] });
                bed.SetUnavailable(request.StatusCode.Trim().ToUpperInvariant());
            }
        }
        catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["statusCode"] = [ex.Message] }); }
        db.HospitalBedStatusEvents.Add(new HospitalBedStatusEvent(organizationId, branch, bedId,
            actor.Value, from, bed.StatusCode, request.Reason));
        await AddAuditAsync(http, db, organizationId, actor.Value, "BED_STATUS_CHANGED", "HospitalBed", bedId, ct);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return ConcurrencyConflict(); }
        return Results.Ok(Map(bed));
    }

    private static async Task<IResult> MarkBedCleanAsync(Guid organizationId, Guid bedId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var bed = await db.HospitalBeds.SingleOrDefaultAsync(x => x.Id == bedId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (bed is null) return Results.NotFound();
        if (await db.PatientAdmissions.AnyAsync(x => x.BedId == bedId &&
            x.StatusCode != PatientAdmissionStatuses.Discharged, ct))
            return Results.Conflict(new { code = "BED_HAS_ACTIVE_ADMISSION", message = "A bed cannot be marked clean while an active admission references it." });
        var from = bed.StatusCode;
        try { bed.MarkClean(); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        db.HospitalBedStatusEvents.Add(new HospitalBedStatusEvent(organizationId, branch, bedId,
            actor.Value, from, bed.StatusCode, "Housekeeping completed bed cleaning."));
        await AddAuditAsync(http, db, organizationId, actor.Value, "BED_CLEANING_COMPLETED", "HospitalBed", bedId, ct);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return ConcurrencyConflict(); }
        return Results.Ok(Map(bed));
    }

    private static async Task<IResult> ListAdmissionsAsync(Guid organizationId, string? statusCode,
        Guid? patientId, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var query = db.PatientAdmissions.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.BranchId == branch);
        if (!string.IsNullOrWhiteSpace(statusCode)) query = query.Where(x => x.StatusCode == statusCode.Trim().ToUpperInvariant());
        if (patientId.HasValue) query = query.Where(x => x.PatientId == patientId.Value);
        var rows = await query.OrderByDescending(x => x.AdmittedAtUtc).Take(1000).ToListAsync(ct);
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        db.AuditEvents.Add(new AuditEvent(actor.Value, organizationId, "PATIENT_ADMISSIONS_ACCESSED",
            "PatientAdmissionCollection", branch.ToString(), "SUCCESS", http.TraceIdentifier));
        await db.SaveChangesAsync(ct);
        return Results.Ok(rows.Select(Map));
    }

    private static async Task<IResult> CreateAdmissionAsync(Guid organizationId,
        CreatePatientAdmissionRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var idempotencyKey = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            return Results.BadRequest(new { code = "IDEMPOTENCY_KEY_REQUIRED", message = "Idempotency-Key header is required." });
        if (idempotencyKey.Trim().Length > 120)
            return Results.BadRequest(new { code = "IDEMPOTENCY_KEY_INVALID", message = "Idempotency-Key must not exceed 120 characters." });
        idempotencyKey = idempotencyKey.Trim();
        var existing = await db.PatientAdmissions.SingleOrDefaultAsync(x =>
            x.OrganizationId == organizationId && x.AdmittedByIdentityId == actor.Value &&
            x.IdempotencyKey == idempotencyKey, ct);
        if (existing is not null)
        {
            if (existing.PatientId == request.PatientId && existing.WardId == request.WardId &&
                existing.BedId == request.BedId &&
                string.Equals(existing.AdmissionNumber, request.AdmissionNumber?.Trim(), StringComparison.Ordinal) &&
                string.Equals(existing.AdmissionReason, request.AdmissionReason?.Trim(), StringComparison.Ordinal))
                return Results.Ok(Map(existing));
            return Results.Conflict(new { code = "IDEMPOTENCY_KEY_REUSED", message = "Idempotency key was already used for a different admission." });
        }
        var patient = await db.Patients.SingleOrDefaultAsync(x => x.Id == request.PatientId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.IsActive, ct);
        if (patient is null) return Results.ValidationProblem(new Dictionary<string, string[]> {
            ["patientId"] = ["An active patient in the selected branch is required."]
        });
        if (await db.PatientAdmissions.AnyAsync(x => x.OrganizationId == organizationId &&
            x.BranchId == branch && x.PatientId == request.PatientId &&
            x.StatusCode != PatientAdmissionStatuses.Discharged, ct))
            return Results.Conflict(new { code = "PATIENT_ALREADY_ADMITTED", message = "Patient already has an active admission in this branch." });
        var ward = await db.HospitalWards.SingleOrDefaultAsync(x => x.Id == request.WardId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.IsActive, ct);
        var bed = await db.HospitalBeds.SingleOrDefaultAsync(x => x.Id == request.BedId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.WardId == request.WardId, ct);
        if (ward is null || bed is null)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["bedId"] = ["An active ward and bed in the selected branch are required."] });
        var fromBedStatus = bed.StatusCode;
        try { bed.Occupy(); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { code = "BED_NOT_AVAILABLE", message = ex.Message }); }
        PatientAdmission admission;
        try { admission = new PatientAdmission(organizationId, branch, patient.Id, ward.Id, bed.Id,
            actor.Value, request.AdmissionNumber, request.AdmissionReason, idempotencyKey.Trim()); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["admission"] = [ex.Message] }); }
        db.PatientAdmissions.Add(admission);
        db.PatientAdmissionEvents.Add(new PatientAdmissionEvent(organizationId, branch, admission.Id,
            actor.Value, "ADMITTED", null, PatientAdmissionStatuses.Admitted, null, null,
            ward.Id, bed.Id, request.AdmissionReason));
        db.HospitalBedStatusEvents.Add(new HospitalBedStatusEvent(organizationId, branch, bed.Id,
            actor.Value, fromBedStatus, bed.StatusCode, $"Admission {admission.AdmissionNumber} placed."));
        await AddAuditAsync(http, db, organizationId, actor.Value, "PATIENT_ADMITTED", "PatientAdmission", admission.Id, ct);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return ConcurrencyConflict(); }
        catch (DbUpdateException) { return Results.Conflict(new { code = "ADMISSION_CONFLICT", message = "Admission or bed state conflicted with another transaction." }); }
        return Results.Created($"/api/v1/organizations/{organizationId}/admissions/{admission.Id}", Map(admission));
    }

    private static async Task<IResult> TransferAsync(Guid organizationId, Guid admissionId,
        TransferPatientAdmissionRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var admission = await db.PatientAdmissions.SingleOrDefaultAsync(x => x.Id == admissionId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (admission is null) return Results.NotFound();
        if (admission.BedId == request.TargetBedId)
            return Results.Conflict(new { code = "SAME_BED_TRANSFER", message = "Choose a different target bed." });
        var targetWard = await db.HospitalWards.SingleOrDefaultAsync(x => x.Id == request.TargetWardId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.IsActive, ct);
        var targetBed = await db.HospitalBeds.SingleOrDefaultAsync(x => x.Id == request.TargetBedId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.WardId == request.TargetWardId, ct);
        if (targetWard is null || targetBed is null)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["targetBedId"] = ["An active target ward and bed are required."] });
        var oldWardId = admission.WardId;
        var oldBedId = admission.BedId;
        var oldBed = await db.HospitalBeds.SingleOrDefaultAsync(x => x.Id == oldBedId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (oldBed is null) return Results.Conflict(new { code = "SOURCE_BED_MISSING", message = "Current bed record is missing." });
        var oldStatus = oldBed.StatusCode;
        var newStatus = targetBed.StatusCode;
        try
        {
            targetBed.Occupy();
            oldBed.BeginCleaning();
            admission.Transfer(targetWard.Id, targetBed.Id, request.Reason);
        }
        catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = [ex.Message] }); }
        db.PatientAdmissionEvents.Add(new PatientAdmissionEvent(organizationId, branch, admission.Id,
            actor.Value, "TRANSFERRED", PatientAdmissionStatuses.Admitted, PatientAdmissionStatuses.Admitted,
            oldWardId, oldBedId, targetWard.Id, targetBed.Id, request.Reason));
        db.HospitalBedStatusEvents.Add(new HospitalBedStatusEvent(organizationId, branch, oldBed.Id,
            actor.Value, oldStatus, oldBed.StatusCode, request.Reason));
        db.HospitalBedStatusEvents.Add(new HospitalBedStatusEvent(organizationId, branch, targetBed.Id,
            actor.Value, newStatus, targetBed.StatusCode, request.Reason));
        await AddAuditAsync(http, db, organizationId, actor.Value, "PATIENT_TRANSFERRED", "PatientAdmission", admission.Id, ct);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return ConcurrencyConflict(); }
        catch (DbUpdateException) { return Results.Conflict(new { code = "BED_TRANSFER_CONFLICT", message = "Target bed was claimed by another transaction." }); }
        return Results.Ok(Map(admission));
    }

    private static async Task<IResult> RequestDischargeAsync(Guid organizationId, Guid admissionId,
        RequestPatientDischargeRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var admission = await db.PatientAdmissions.SingleOrDefaultAsync(x => x.Id == admissionId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (admission is null) return Results.NotFound();
        var from = admission.StatusCode;
        try { admission.RequestDischarge(actor.Value, request.Reason); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = [ex.Message] }); }
        db.PatientAdmissionEvents.Add(new PatientAdmissionEvent(organizationId, branch, admission.Id,
            actor.Value, "DISCHARGE_REQUESTED", from, admission.StatusCode, admission.WardId,
            admission.BedId, admission.WardId, admission.BedId, request.Reason));
        await AddAuditAsync(http, db, organizationId, actor.Value, "DISCHARGE_REQUESTED", "PatientAdmission", admission.Id, ct);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return ConcurrencyConflict(); }
        return Results.Ok(Map(admission));
    }

    private static async Task<IResult> CompleteDischargeAsync(Guid organizationId, Guid admissionId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var admission = await db.PatientAdmissions.SingleOrDefaultAsync(x => x.Id == admissionId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (admission is null) return Results.NotFound();
        var bed = await db.HospitalBeds.SingleOrDefaultAsync(x => x.Id == admission.BedId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (bed is null) return Results.Conflict(new { code = "ADMISSION_BED_MISSING", message = "Admission bed is missing." });
        var fromStatus = admission.StatusCode;
        var bedFrom = bed.StatusCode;
        try { admission.CompleteDischarge(actor.Value); bed.BeginCleaning(); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        db.PatientAdmissionEvents.Add(new PatientAdmissionEvent(organizationId, branch, admission.Id,
            actor.Value, "DISCHARGED", fromStatus, admission.StatusCode, admission.WardId,
            admission.BedId, null, null, admission.DischargeReason));
        db.HospitalBedStatusEvents.Add(new HospitalBedStatusEvent(organizationId, branch, bed.Id,
            actor.Value, bedFrom, bed.StatusCode, "Patient discharged; housekeeping required."));
        await AddAuditAsync(http, db, organizationId, actor.Value, "PATIENT_DISCHARGED", "PatientAdmission", admission.Id, ct);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return ConcurrencyConflict(); }
        return Results.Ok(Map(admission));
    }

    private static async Task<IResult> ListAdmissionEventsAsync(Guid organizationId, Guid admissionId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var admissionExists = await db.PatientAdmissions.AnyAsync(x => x.Id == admissionId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (!admissionExists) return Results.NotFound();
        var rows = await db.PatientAdmissionEvents.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.BranchId == branch && x.AdmissionId == admissionId)
            .OrderBy(x => x.OccurredAtUtc).Take(500).ToListAsync(ct);
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        db.AuditEvents.Add(new AuditEvent(actor.Value, organizationId, "PATIENT_ADMISSION_HISTORY_ACCESSED",
            "PatientAdmission", admissionId.ToString(), "SUCCESS", http.TraceIdentifier));
        await db.SaveChangesAsync(ct);
        return Results.Ok(rows.Select(Map));
    }
}
