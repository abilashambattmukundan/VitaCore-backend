using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VitaCore.Api.Identity;
using VitaCore.Domain.Auditing;
using VitaCore.Domain.Clinical;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Api.Endpoints;

public sealed record CreateClinicalEncounterRequest(Guid PatientId, string EncounterNumber, string EncounterType, string Reason, DateTimeOffset? OccurredAtUtc);
public sealed record ClinicalObservationRequest(string Code, string Display, decimal? NumericValue, string? TextValue, string? Unit, DateTimeOffset? EffectiveAtUtc);
public sealed record ClinicalNoteRequest(string NoteType, string? Subjective, string? Objective, string? Assessment, string? Plan);
public sealed record ClinicalDiagnosisRequest(string CodingSystem, string Code, string Display, string CategoryCode, bool IsPrimary);
public sealed record ClinicalMedicationPlanRequest(string MedicationDisplay, string? MedicationCode, string? Dose, string? Route, string? Frequency, string? Duration, decimal? Quantity, string? Instructions);
public sealed record ClinicalEncounterResponse(Guid Id, Guid PatientId, string EncounterNumber, string EncounterType, string Reason, DateTimeOffset OccurredAtUtc, string StatusCode, DateTimeOffset? CompletedAtUtc, DateTimeOffset? CancelledAtUtc);
public sealed record ClinicalObservationResponse(Guid Id, Guid EncounterId, Guid RecordedByIdentityId, string Code, string Display, decimal? NumericValue, string? TextValue, string? Unit, DateTimeOffset EffectiveAtUtc);
public sealed record ClinicalNoteResponse(Guid Id, Guid EncounterId, Guid AuthoredByIdentityId, Guid? SignedByIdentityId, string NoteType, string? Subjective, string? Objective, string? Assessment, string? Plan, string StatusCode, DateTimeOffset? SignedAtUtc);
public sealed record ClinicalDiagnosisResponse(Guid Id, Guid EncounterId, Guid RecordedByIdentityId, string CodingSystem, string Code, string Display, string CategoryCode, bool IsPrimary);
public sealed record ClinicalMedicationPlanResponse(Guid Id, Guid EncounterId, Guid AuthoredByIdentityId, string MedicationDisplay, string? MedicationCode, string? Dose, string? Route, string? Frequency, string? Duration, decimal? Quantity, string? Instructions, string StatusCode);

public static class ClinicalEndpoints
{
    public static IEndpointRouteBuilder MapClinicalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/organizations/{organizationId:guid}/clinical")
            .WithTags("Clinical records").RequireAuthorization();
        group.MapGet("/encounters", ListEncountersAsync).RequireAuthorization(AuthorizationPolicies.ClinicalRead);
        group.MapPost("/encounters", CreateEncounterAsync).RequireAuthorization(AuthorizationPolicies.ClinicalManage);
        group.MapGet("/encounters/{encounterId:guid}", GetEncounterAsync).RequireAuthorization(AuthorizationPolicies.ClinicalRead);
        group.MapPost("/encounters/{encounterId:guid}/complete", CompleteEncounterAsync).RequireAuthorization(AuthorizationPolicies.ClinicalManage);
        group.MapPost("/encounters/{encounterId:guid}/cancel", CancelEncounterAsync).RequireAuthorization(AuthorizationPolicies.ClinicalManage);
        group.MapGet("/encounters/{encounterId:guid}/observations", ListObservationsAsync).RequireAuthorization(AuthorizationPolicies.ClinicalRead);
        group.MapPost("/encounters/{encounterId:guid}/observations", AddObservationAsync).RequireAuthorization(AuthorizationPolicies.ClinicalManage);
        group.MapGet("/encounters/{encounterId:guid}/notes", ListNotesAsync).RequireAuthorization(AuthorizationPolicies.ClinicalRead);
        group.MapPost("/encounters/{encounterId:guid}/notes", AddNoteAsync).RequireAuthorization(AuthorizationPolicies.ClinicalManage);
        group.MapPut("/encounters/{encounterId:guid}/notes/{noteId:guid}", UpdateNoteAsync).RequireAuthorization(AuthorizationPolicies.ClinicalManage);
        group.MapPost("/encounters/{encounterId:guid}/notes/{noteId:guid}/sign", SignNoteAsync).RequireAuthorization(AuthorizationPolicies.ClinicalManage);
        group.MapGet("/encounters/{encounterId:guid}/diagnoses", ListDiagnosesAsync).RequireAuthorization(AuthorizationPolicies.ClinicalRead);
        group.MapPost("/encounters/{encounterId:guid}/diagnoses", AddDiagnosisAsync).RequireAuthorization(AuthorizationPolicies.ClinicalManage);
        group.MapGet("/encounters/{encounterId:guid}/medication-plans", ListMedicationPlansAsync).RequireAuthorization(AuthorizationPolicies.ClinicalRead);
        group.MapPost("/encounters/{encounterId:guid}/medication-plans", AddMedicationPlanAsync).RequireAuthorization(AuthorizationPolicies.ClinicalManage);
        return endpoints;
    }

    private static bool TryBranch(HttpContext http, out Guid branchId) =>
        Guid.TryParse(http.Request.Headers["X-Branch-Id"].FirstOrDefault(), out branchId);

    private static async Task<Guid?> CurrentIdentityAsync(HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        var tenant = http.User.FindFirstValue("tid");
        var subject = http.User.FindFirstValue("oid");
        if (string.IsNullOrWhiteSpace(tenant) || string.IsNullOrWhiteSpace(subject)) return null;
        return await db.ExternalIdentities.Where(x => x.IssuerTenantId == tenant && x.SubjectObjectId == subject && x.IsActive)
            .Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
    }

    private static async Task<ClinicalEncounter?> FindEncounterAsync(Guid organizationId, Guid encounterId,
        Guid branchId, VitaCoreDbContext db, CancellationToken ct) =>
        await db.ClinicalEncounters.SingleOrDefaultAsync(x => x.Id == encounterId &&
            x.OrganizationId == organizationId && x.BranchId == branchId, ct);

    private static async Task AddAuditAsync(HttpContext http, VitaCoreDbContext db, Guid organizationId,
        string action, string type, Guid id, CancellationToken ct)
    {
        var actor = await CurrentIdentityAsync(http, db, ct);
        db.AuditEvents.Add(new AuditEvent(actor, organizationId, action, type, id.ToString(), "SUCCESS", http.TraceIdentifier));
    }

    private static ClinicalEncounterResponse Map(ClinicalEncounter x) =>
        new(x.Id, x.PatientId, x.EncounterNumber, x.EncounterType, x.Reason, x.OccurredAtUtc, x.StatusCode, x.CompletedAtUtc, x.CancelledAtUtc);

    private static async Task<IResult> ListEncountersAsync(Guid organizationId, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var rows = await db.ClinicalEncounters.AsNoTracking().Where(x => x.OrganizationId == organizationId && x.BranchId == branch)
            .OrderByDescending(x => x.OccurredAtUtc).Take(100).ToListAsync(ct);
        return Results.Ok(rows.Select(Map));
    }

    private static async Task<IResult> CreateEncounterAsync(Guid organizationId, CreateClinicalEncounterRequest request,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var patientExists = await db.Patients.AnyAsync(x => x.Id == request.PatientId && x.OrganizationId == organizationId &&
            x.BranchId == branch && x.IsActive, ct);
        if (!patientExists) return Results.NotFound();
        if (await db.ClinicalEncounters.AnyAsync(x => x.OrganizationId == organizationId && x.EncounterNumber == request.EncounterNumber.Trim().ToUpper(), ct))
            return Results.Conflict(new { message = "Encounter number already exists in this organization." });
        ClinicalEncounter encounter;
        try { encounter = new ClinicalEncounter(organizationId, branch, request.PatientId, request.EncounterNumber,
            request.EncounterType, request.Reason, request.OccurredAtUtc ?? DateTimeOffset.UtcNow); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["encounter"] = [ex.Message] }); }
        db.ClinicalEncounters.Add(encounter);
        await AddAuditAsync(http, db, organizationId, "CLINICAL_ENCOUNTER_CREATED", "ClinicalEncounter", encounter.Id, ct);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/organizations/{organizationId}/clinical/encounters/{encounter.Id}", Map(encounter));
    }

    private static async Task<IResult> GetEncounterAsync(Guid organizationId, Guid encounterId, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var item = await FindEncounterAsync(organizationId, encounterId, branch, db, ct);
        return item is null ? Results.NotFound() : Results.Ok(Map(item));
    }

    private static async Task<IResult> CompleteEncounterAsync(Guid organizationId, Guid encounterId, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var item = await FindEncounterAsync(organizationId, encounterId, branch, db, ct);
        if (item is null) return Results.NotFound();
        var hasSignedNote = await db.ClinicalNotes.AnyAsync(x => x.OrganizationId == organizationId && x.EncounterId == encounterId && x.StatusCode == "SIGNED", ct);
        if (!hasSignedNote) return Results.Conflict(new { message = "At least one signed clinical note is required before completion." });
        try { item.Complete(); } catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        await AddAuditAsync(http, db, organizationId, "CLINICAL_ENCOUNTER_COMPLETED", "ClinicalEncounter", item.Id, ct);
        await db.SaveChangesAsync(ct); return Results.Ok(Map(item));
    }

    private static async Task<IResult> CancelEncounterAsync(Guid organizationId, Guid encounterId, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var item = await FindEncounterAsync(organizationId, encounterId, branch, db, ct);
        if (item is null) return Results.NotFound();
        try { item.Cancel(); } catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        await AddAuditAsync(http, db, organizationId, "CLINICAL_ENCOUNTER_CANCELLED", "ClinicalEncounter", item.Id, ct);
        await db.SaveChangesAsync(ct); return Results.Ok(Map(item));
    }

    private static async Task<IResult> ListObservationsAsync(Guid organizationId, Guid encounterId, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        if (await FindEncounterAsync(organizationId, encounterId, branch, db, ct) is null) return Results.NotFound();
        var rows = await db.ClinicalObservations.AsNoTracking().Where(x => x.OrganizationId == organizationId && x.EncounterId == encounterId)
            .OrderByDescending(x => x.EffectiveAtUtc).ToListAsync(ct);
        return Results.Ok(rows.Select(x => new ClinicalObservationResponse(x.Id, x.EncounterId, x.RecordedByIdentityId, x.Code, x.Display, x.NumericValue, x.TextValue, x.Unit, x.EffectiveAtUtc)));
    }

    private static async Task<IResult> AddObservationAsync(Guid organizationId, Guid encounterId, ClinicalObservationRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var encounter = await FindEncounterAsync(organizationId, encounterId, branch, db, ct);
        if (encounter is null) return Results.NotFound();
        if (encounter.StatusCode != ClinicalEncounterStatuses.InProgress) return Results.Conflict(new { message = "Observations cannot be added to a closed encounter." });
        var actor = await CurrentIdentityAsync(http, db, ct); if (actor is null) return Results.Forbid();
        ClinicalObservation row;
        try { row = new ClinicalObservation(organizationId, encounterId, actor.Value, request.Code, request.Display, request.NumericValue, request.TextValue, request.Unit, request.EffectiveAtUtc ?? DateTimeOffset.UtcNow); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["observation"] = [ex.Message] }); }
        db.ClinicalObservations.Add(row);
        await AddAuditAsync(http, db, organizationId, "CLINICAL_OBSERVATION_RECORDED", "ClinicalObservation", row.Id, ct);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/organizations/{organizationId}/clinical/encounters/{encounterId}/observations/{row.Id}",
            new ClinicalObservationResponse(row.Id, row.EncounterId, row.RecordedByIdentityId, row.Code, row.Display, row.NumericValue, row.TextValue, row.Unit, row.EffectiveAtUtc));
    }

    private static async Task<IResult> ListNotesAsync(Guid organizationId, Guid encounterId, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        if (await FindEncounterAsync(organizationId, encounterId, branch, db, ct) is null) return Results.NotFound();
        var rows = await db.ClinicalNotes.AsNoTracking().Where(x => x.OrganizationId == organizationId && x.EncounterId == encounterId).OrderByDescending(x => x.CreatedAtUtc).ToListAsync(ct);
        return Results.Ok(rows.Select(x => new ClinicalNoteResponse(x.Id, x.EncounterId, x.AuthoredByIdentityId, x.SignedByIdentityId, x.NoteType, x.Subjective, x.Objective, x.Assessment, x.Plan, x.StatusCode, x.SignedAtUtc)));
    }

    private static async Task<IResult> AddNoteAsync(Guid organizationId, Guid encounterId, ClinicalNoteRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var encounter = await FindEncounterAsync(organizationId, encounterId, branch, db, ct);
        if (encounter is null) return Results.NotFound();
        if (encounter.StatusCode != ClinicalEncounterStatuses.InProgress) return Results.Conflict(new { message = "Notes cannot be added to a closed encounter." });
        var actor = await CurrentIdentityAsync(http, db, ct); if (actor is null) return Results.Forbid();
        ClinicalNote row;
        try { row = new ClinicalNote(organizationId, encounterId, actor.Value, request.NoteType, request.Subjective, request.Objective, request.Assessment, request.Plan); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["note"] = [ex.Message] }); }
        db.ClinicalNotes.Add(row);
        await AddAuditAsync(http, db, organizationId, "CLINICAL_NOTE_DRAFT_CREATED", "ClinicalNote", row.Id, ct);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/organizations/{organizationId}/clinical/encounters/{encounterId}/notes/{row.Id}",
            new ClinicalNoteResponse(row.Id, row.EncounterId, row.AuthoredByIdentityId, row.SignedByIdentityId, row.NoteType, row.Subjective, row.Objective, row.Assessment, row.Plan, row.StatusCode, row.SignedAtUtc));
    }

    private static async Task<IResult> UpdateNoteAsync(Guid organizationId, Guid encounterId, Guid noteId,
        ClinicalNoteRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var encounter = await FindEncounterAsync(organizationId, encounterId, branch, db, ct);
        if (encounter is null) return Results.NotFound();
        if (encounter.StatusCode != ClinicalEncounterStatuses.InProgress)
            return Results.Conflict(new { message = "Notes cannot be updated after the encounter is closed." });
        var note = await db.ClinicalNotes.SingleOrDefaultAsync(x => x.Id == noteId &&
            x.OrganizationId == organizationId && x.EncounterId == encounterId, ct);
        if (note is null) return Results.NotFound();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        if (note.AuthoredByIdentityId != actor.Value) return Results.Forbid();
        try { note.UpdateDraft(request.Subjective, request.Objective, request.Assessment, request.Plan); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["note"] = [ex.Message] }); }
        await AddAuditAsync(http, db, organizationId, "CLINICAL_NOTE_DRAFT_UPDATED", "ClinicalNote", note.Id, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new ClinicalNoteResponse(note.Id, note.EncounterId, note.AuthoredByIdentityId,
            note.SignedByIdentityId, note.NoteType, note.Subjective, note.Objective, note.Assessment,
            note.Plan, note.StatusCode, note.SignedAtUtc));
    }

    private static async Task<IResult> SignNoteAsync(Guid organizationId, Guid encounterId, Guid noteId, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var encounter = await FindEncounterAsync(organizationId, encounterId, branch, db, ct);
        if (encounter is null) return Results.NotFound();
        if (encounter.StatusCode != ClinicalEncounterStatuses.InProgress) return Results.Conflict(new { message = "Notes cannot be signed after the encounter is closed." });
        var note = await db.ClinicalNotes.SingleOrDefaultAsync(x => x.Id == noteId && x.OrganizationId == organizationId && x.EncounterId == encounterId, ct);
        if (note is null) return Results.NotFound();
        var actor = await CurrentIdentityAsync(http, db, ct); if (actor is null) return Results.Forbid();
        try { note.Sign(actor.Value); } catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        await AddAuditAsync(http, db, organizationId, "CLINICAL_NOTE_SIGNED", "ClinicalNote", note.Id, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new ClinicalNoteResponse(note.Id, note.EncounterId, note.AuthoredByIdentityId, note.SignedByIdentityId, note.NoteType, note.Subjective, note.Objective, note.Assessment, note.Plan, note.StatusCode, note.SignedAtUtc));
    }

    private static async Task<IResult> ListDiagnosesAsync(Guid organizationId, Guid encounterId, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        if (await FindEncounterAsync(organizationId, encounterId, branch, db, ct) is null) return Results.NotFound();
        var rows = await db.ClinicalDiagnoses.AsNoTracking().Where(x => x.OrganizationId == organizationId && x.EncounterId == encounterId).OrderByDescending(x => x.IsPrimary).ToListAsync(ct);
        return Results.Ok(rows.Select(x => new ClinicalDiagnosisResponse(x.Id, x.EncounterId, x.RecordedByIdentityId, x.CodingSystem, x.Code, x.Display, x.CategoryCode, x.IsPrimary)));
    }

    private static async Task<IResult> AddDiagnosisAsync(Guid organizationId, Guid encounterId, ClinicalDiagnosisRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var encounter = await FindEncounterAsync(organizationId, encounterId, branch, db, ct);
        if (encounter is null) return Results.NotFound();
        if (encounter.StatusCode != ClinicalEncounterStatuses.InProgress) return Results.Conflict(new { message = "Diagnoses cannot be added to a closed encounter." });
        var actor = await CurrentIdentityAsync(http, db, ct); if (actor is null) return Results.Forbid();
        if (request.IsPrimary && await db.ClinicalDiagnoses.AnyAsync(x => x.OrganizationId == organizationId && x.EncounterId == encounterId && x.IsPrimary, ct))
            return Results.Conflict(new { message = "A primary diagnosis already exists for this encounter." });
        ClinicalDiagnosis row;
        try { row = new ClinicalDiagnosis(organizationId, encounterId, actor.Value, request.CodingSystem, request.Code, request.Display, request.CategoryCode, request.IsPrimary); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["diagnosis"] = [ex.Message] }); }
        db.ClinicalDiagnoses.Add(row);
        await AddAuditAsync(http, db, organizationId, "CLINICAL_DIAGNOSIS_RECORDED", "ClinicalDiagnosis", row.Id, ct);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/organizations/{organizationId}/clinical/encounters/{encounterId}/diagnoses/{row.Id}",
            new ClinicalDiagnosisResponse(row.Id, row.EncounterId, row.RecordedByIdentityId, row.CodingSystem, row.Code, row.Display, row.CategoryCode, row.IsPrimary));
    }

    private static async Task<IResult> ListMedicationPlansAsync(Guid organizationId, Guid encounterId, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        if (await FindEncounterAsync(organizationId, encounterId, branch, db, ct) is null) return Results.NotFound();
        var rows = await db.ClinicalMedicationPlans.AsNoTracking().Where(x => x.OrganizationId == organizationId && x.EncounterId == encounterId).OrderBy(x => x.CreatedAtUtc).ToListAsync(ct);
        return Results.Ok(rows.Select(x => new ClinicalMedicationPlanResponse(x.Id, x.EncounterId, x.AuthoredByIdentityId, x.MedicationDisplay, x.MedicationCode, x.Dose, x.Route, x.Frequency, x.Duration, x.Quantity, x.Instructions, x.StatusCode)));
    }

    private static async Task<IResult> AddMedicationPlanAsync(Guid organizationId, Guid encounterId, ClinicalMedicationPlanRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var encounter = await FindEncounterAsync(organizationId, encounterId, branch, db, ct);
        if (encounter is null) return Results.NotFound();
        if (encounter.StatusCode != ClinicalEncounterStatuses.InProgress) return Results.Conflict(new { message = "Medication plans cannot be added to a closed encounter." });
        var actor = await CurrentIdentityAsync(http, db, ct); if (actor is null) return Results.Forbid();
        ClinicalMedicationPlan row;
        try { row = new ClinicalMedicationPlan(organizationId, encounterId, actor.Value, request.MedicationDisplay, request.MedicationCode, request.Dose, request.Route, request.Frequency, request.Duration, request.Quantity, request.Instructions); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["medicationPlan"] = [ex.Message] }); }
        db.ClinicalMedicationPlans.Add(row);
        await AddAuditAsync(http, db, organizationId, "CLINICAL_MEDICATION_PLAN_DRAFTED", "ClinicalMedicationPlan", row.Id, ct);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/organizations/{organizationId}/clinical/encounters/{encounterId}/medication-plans/{row.Id}",
            new ClinicalMedicationPlanResponse(row.Id, row.EncounterId, row.AuthoredByIdentityId, row.MedicationDisplay, row.MedicationCode, row.Dose, row.Route, row.Frequency, row.Duration, row.Quantity, row.Instructions, row.StatusCode));
    }
}