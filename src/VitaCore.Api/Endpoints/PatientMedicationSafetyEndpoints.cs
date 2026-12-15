using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VitaCore.Api.Identity;
using VitaCore.Domain.Auditing;
using VitaCore.Domain.Clinical;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Api.Endpoints;

public sealed record CreateAllergyStatementRequest(string SubstanceDisplay, string? SubstanceCodeSystem,
    string? SubstanceCode, string Reaction, string SeverityCode, string ClinicalStatusCode,
    string SourceCode, DateTimeOffset? OnsetAtUtc);
public sealed record CreateAllergyReconciliationRequest(string SourceCode, string? SourceReference, string? Notes);
public sealed record ReviewAllergyReconciliationRequest(string DecisionCode);
public sealed record EnterAllergyInErrorRequest(string Reason);
public sealed record ReviewMedicationReconciliationRequest(string DecisionCode);
public sealed record CreateMedicationReconciliationRequest(string StatusCode, string SourceCode,
    string? SourceReference, string? Notes);
public sealed record CreateMedicationStatementRequest(string MedicationDisplay, string? MedicationCodeSystem,
    string? MedicationCode, string StatusCode, string SourceCode, string? Dose, string? Route,
    string? Frequency, DateTimeOffset? EffectiveFromUtc, DateTimeOffset? EffectiveToUtc);

public static class PatientMedicationSafetyEndpoints
{
    public static IEndpointRouteBuilder MapPatientMedicationSafetyEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/organizations/{organizationId:guid}/patients/{patientId:guid}")
            .WithTags("Patient medication safety").RequireAuthorization();
        group.MapGet("/allergies", ListAllergiesAsync).RequireAuthorization(AuthorizationPolicies.AllergyRead);
        group.MapPost("/allergies", AddAllergyAsync).RequireAuthorization(AuthorizationPolicies.AllergyManage);
        group.MapPost("/allergies/{allergyId:guid}/verify", VerifyAllergyAsync).RequireAuthorization(AuthorizationPolicies.AllergyVerify);
        group.MapPost("/allergies/{allergyId:guid}/entered-in-error", EnterAllergyInErrorAsync).RequireAuthorization(AuthorizationPolicies.AllergyManage);
        group.MapGet("/allergy-reconciliation", ListAllergyReconciliationsAsync).RequireAuthorization(AuthorizationPolicies.AllergyRead);
        group.MapPost("/allergy-reconciliation", CreateAllergyReconciliationAsync).RequireAuthorization(AuthorizationPolicies.AllergyManage);
        group.MapPost("/allergy-reconciliation/{reconciliationId:guid}/review", ReviewAllergyReconciliationAsync).RequireAuthorization(AuthorizationPolicies.AllergyVerify);
        group.MapGet("/medication-reconciliation", ListReconciliationsAsync).RequireAuthorization(AuthorizationPolicies.MedicationReconcile);
        group.MapPost("/medication-reconciliation", CreateReconciliationAsync).RequireAuthorization(AuthorizationPolicies.MedicationReconcile);
        group.MapPost("/medication-reconciliation/{reconciliationId:guid}/review", ReviewReconciliationAsync).RequireAuthorization(AuthorizationPolicies.MedicationReconcileReview);
        group.MapGet("/medication-reconciliation/{reconciliationId:guid}/statements", ListMedicationStatementsAsync).RequireAuthorization(AuthorizationPolicies.MedicationReconcile);
        group.MapPost("/medication-reconciliation/{reconciliationId:guid}/statements", AddMedicationStatementAsync).RequireAuthorization(AuthorizationPolicies.MedicationReconcile);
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

    private static async Task<bool> PatientExistsAsync(Guid organizationId, Guid patientId, Guid branchId,
        VitaCoreDbContext db, CancellationToken ct) =>
        await db.Patients.AnyAsync(x => x.Id == patientId && x.OrganizationId == organizationId &&
            x.BranchId == branchId && x.IsActive, ct);

    private static async Task AddAuditAsync(HttpContext http, VitaCoreDbContext db, Guid organizationId,
        Guid actorId, string action, string resourceType, Guid resourceId, CancellationToken ct)
    {
        db.AuditEvents.Add(new AuditEvent(actorId, organizationId, action, resourceType,
            resourceId.ToString(), "SUCCESS", http.TraceIdentifier));
        await Task.CompletedTask;
    }

    private static async Task EnsureAllergyReviewRequiredAsync(Guid organizationId, Guid branchId,
        Guid patientId, Guid actorId, Guid changedStatementId, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        var latest = await db.PatientAllergyReconciliations.Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branchId && x.PatientId == patientId)
            .OrderByDescending(x => x.RecordedAtUtc).FirstOrDefaultAsync(ct);
        if (latest?.StatusCode == PatientAllergyReconciliationStatuses.ReconciliationRequired) return;
        var review = new PatientAllergyReconciliation(organizationId, branchId, patientId, actorId,
            "ALLERGY_CHANGE", changedStatementId.ToString(), "An allergy assertion changed after the previous review. Re-review is required.");
        db.PatientAllergyReconciliations.Add(review);
        await AddAuditAsync(http, db, organizationId, actorId, "PATIENT_ALLERGY_RECONCILIATION_REQUIRED",
            "PatientAllergyReconciliation", review.Id, ct);
    }

    private static object Map(PatientAllergyStatement x) => new
    {
        x.Id, x.PatientId, x.SubstanceDisplay, x.SubstanceCodeSystem, x.SubstanceCode,
        x.Reaction, x.SeverityCode, x.ClinicalStatusCode, x.VerificationStatusCode,
        x.SourceCode, x.RecordedByIdentityId, x.VerifiedByIdentityId,
        x.OnsetAtUtc, x.RecordedAtUtc, x.VerifiedAtUtc,
        x.EnteredInErrorByIdentityId, x.EnteredInErrorAtUtc, x.EnteredInErrorReason
    };

    private static object Map(PatientAllergyReconciliation x) => new
    {
        x.Id, x.PatientId, x.StatusCode, x.SourceCode, x.SourceReference, x.Notes,
        x.RecordedByIdentityId, x.ReviewedByIdentityId, x.RecordedAtUtc, x.ReviewedAtUtc, x.Version
    };

    private static object Map(PatientMedicationReconciliation x) => new
    {
        x.Id, x.PatientId, x.StatusCode, x.SourceCode, x.SourceReference, x.Notes,
        x.RecordedByIdentityId, x.ReviewedByIdentityId, x.ReconciledAtUtc,
        x.ReviewedAtUtc, x.Version
    };

    private static object Map(PatientMedicationStatement x) => new
    {
        x.Id, x.ReconciliationId, x.MedicationDisplay, x.MedicationCodeSystem,
        x.MedicationCode, x.StatusCode, x.SourceCode, x.Dose, x.Route, x.Frequency,
        x.EffectiveFromUtc, x.EffectiveToUtc, x.RecordedByIdentityId
    };

    private static async Task<IResult> ListAllergiesAsync(Guid organizationId, Guid patientId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        if (!await PatientExistsAsync(organizationId, patientId, branch, db, ct)) return Results.NotFound();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var rows = await db.PatientAllergyStatements.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch && x.PatientId == patientId)
            .OrderByDescending(x => x.RecordedAtUtc).Take(200).ToListAsync(ct);
        var reviewStatus = await db.PatientAllergyReconciliations.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch && x.PatientId == patientId)
            .OrderByDescending(x => x.RecordedAtUtc).Select(x => x.StatusCode).FirstOrDefaultAsync(ct);
        await AddAuditAsync(http, db, organizationId, actor.Value, "PATIENT_ALLERGY_HISTORY_ACCESSED",
            "Patient", patientId, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { items = rows.Select(Map), reconciliationStatus = reviewStatus ?? "UNKNOWN",
            reconciliationRequired = reviewStatus is not (PatientAllergyReconciliationStatuses.ReviewedNoKnownAllergies or
                PatientAllergyReconciliationStatuses.AllergiesRecorded) });
    }

    private static async Task<IResult> AddAllergyAsync(Guid organizationId, Guid patientId,
        CreateAllergyStatementRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        if (!await PatientExistsAsync(organizationId, patientId, branch, db, ct)) return Results.NotFound();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        try
        {
            var row = new PatientAllergyStatement(organizationId, branch, patientId, actor.Value,
                request.SubstanceDisplay, request.Reaction, request.SeverityCode, request.ClinicalStatusCode,
                request.SourceCode, request.SubstanceCodeSystem, request.SubstanceCode, request.OnsetAtUtc);
            db.PatientAllergyStatements.Add(row);
            await EnsureAllergyReviewRequiredAsync(organizationId, branch, patientId, actor.Value, row.Id, http, db, ct);
            await AddAuditAsync(http, db, organizationId, actor.Value, "PATIENT_ALLERGY_RECORDED",
                "PatientAllergyStatement", row.Id, ct);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/organizations/{organizationId}/patients/{patientId}/allergies/{row.Id}", Map(row));
        }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["allergy"] = [ex.Message] }); }
    }

    private static async Task<IResult> VerifyAllergyAsync(Guid organizationId, Guid patientId, Guid allergyId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var row = await db.PatientAllergyStatements.SingleOrDefaultAsync(x => x.Id == allergyId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.PatientId == patientId, ct);
        if (row is null) return Results.NotFound();
        try { row.Verify(actor.Value); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["allergy"] = [ex.Message] }); }
        await EnsureAllergyReviewRequiredAsync(organizationId, branch, patientId, actor.Value, row.Id, http, db, ct);
        await AddAuditAsync(http, db, organizationId, actor.Value, "PATIENT_ALLERGY_VERIFIED",
            "PatientAllergyStatement", row.Id, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(Map(row));
    }

    private static async Task<IResult> EnterAllergyInErrorAsync(Guid organizationId, Guid patientId, Guid allergyId,
        EnterAllergyInErrorRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var row = await db.PatientAllergyStatements.SingleOrDefaultAsync(x => x.Id == allergyId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.PatientId == patientId, ct);
        if (row is null) return Results.NotFound();
        try { row.MarkEnteredInError(actor.Value, request.Reason); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = [ex.Message] }); }
        await EnsureAllergyReviewRequiredAsync(organizationId, branch, patientId, actor.Value, row.Id, http, db, ct);
        await AddAuditAsync(http, db, organizationId, actor.Value, "PATIENT_ALLERGY_ENTERED_IN_ERROR",
            "PatientAllergyStatement", row.Id, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(Map(row));
    }

    private static async Task<IResult> ListAllergyReconciliationsAsync(Guid organizationId, Guid patientId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        if (!await PatientExistsAsync(organizationId, patientId, branch, db, ct)) return Results.NotFound();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var rows = await db.PatientAllergyReconciliations.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch && x.PatientId == patientId)
            .OrderByDescending(x => x.RecordedAtUtc).Take(50).ToListAsync(ct);
        await AddAuditAsync(http, db, organizationId, actor.Value, "PATIENT_ALLERGY_RECONCILIATION_ACCESSED",
            "Patient", patientId, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { items = rows.Select(Map), currentStatus = rows.FirstOrDefault()?.StatusCode ?? "UNKNOWN" });
    }

    private static async Task<IResult> CreateAllergyReconciliationAsync(Guid organizationId, Guid patientId,
        CreateAllergyReconciliationRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        if (!await PatientExistsAsync(organizationId, patientId, branch, db, ct)) return Results.NotFound();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var openReviewExists = await db.PatientAllergyReconciliations.AnyAsync(x =>
            x.OrganizationId == organizationId && x.BranchId == branch && x.PatientId == patientId &&
            x.StatusCode == PatientAllergyReconciliationStatuses.ReconciliationRequired, ct);
        if (openReviewExists) return Results.Conflict(new { message = "An allergy reconciliation is already awaiting review." });
        try
        {
            var row = new PatientAllergyReconciliation(organizationId, branch, patientId, actor.Value,
                request.SourceCode, request.SourceReference, request.Notes);
            db.PatientAllergyReconciliations.Add(row);
            await AddAuditAsync(http, db, organizationId, actor.Value, "PATIENT_ALLERGY_RECONCILIATION_CREATED",
                "PatientAllergyReconciliation", row.Id, ct);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/organizations/{organizationId}/patients/{patientId}/allergy-reconciliation/{row.Id}", Map(row));
        }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["allergyReconciliation"] = [ex.Message] }); }
    }

    private static async Task<IResult> ReviewAllergyReconciliationAsync(Guid organizationId, Guid patientId,
        Guid reconciliationId, ReviewAllergyReconciliationRequest request, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var row = await db.PatientAllergyReconciliations.SingleOrDefaultAsync(x => x.Id == reconciliationId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.PatientId == patientId, ct);
        if (row is null) return Results.NotFound();
        var activeAllergies = db.PatientAllergyStatements.Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch && x.PatientId == patientId &&
            x.ClinicalStatusCode == AllergyClinicalStatuses.Active &&
            x.VerificationStatusCode != AllergyVerificationStatuses.EnteredInError);
        var hasActiveAllergy = await activeAllergies.AnyAsync(ct);
        var hasVerifiedActiveAllergy = await activeAllergies.AnyAsync(x =>
            x.VerificationStatusCode == AllergyVerificationStatuses.Verified, ct);
        var hasUnverifiedActiveAllergy = await activeAllergies.AnyAsync(x =>
            x.VerificationStatusCode == AllergyVerificationStatuses.Unverified, ct);
        try { row.Review(actor.Value, request.DecisionCode, hasActiveAllergy,
            hasVerifiedActiveAllergy, hasUnverifiedActiveAllergy); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["decisionCode"] = [ex.Message] }); }
        await AddAuditAsync(http, db, organizationId, actor.Value, "PATIENT_ALLERGY_RECONCILIATION_REVIEWED",
            "PatientAllergyReconciliation", row.Id, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(Map(row));
    }

    private static async Task<IResult> ListReconciliationsAsync(Guid organizationId, Guid patientId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        if (!await PatientExistsAsync(organizationId, patientId, branch, db, ct)) return Results.NotFound();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var rows = await db.PatientMedicationReconciliations.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch && x.PatientId == patientId)
            .OrderByDescending(x => x.ReconciledAtUtc).Take(50).ToListAsync(ct);
        await AddAuditAsync(http, db, organizationId, actor.Value, "MEDICATION_RECONCILIATION_HISTORY_ACCESSED",
            "Patient", patientId, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { items = rows.Select(Map), authorizationReady = rows.Any(x =>
            MedicationReconciliationStatuses.IsReviewed(x.StatusCode)) });
    }

    private static async Task<IResult> CreateReconciliationAsync(Guid organizationId, Guid patientId,
        CreateMedicationReconciliationRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        if (!await PatientExistsAsync(organizationId, patientId, branch, db, ct)) return Results.NotFound();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        try
        {
            var row = new PatientMedicationReconciliation(organizationId, branch, patientId, actor.Value,
                request.StatusCode, request.SourceCode, request.SourceReference, request.Notes);
            db.PatientMedicationReconciliations.Add(row);
            await AddAuditAsync(http, db, organizationId, actor.Value, "MEDICATION_RECONCILIATION_CREATED",
                "PatientMedicationReconciliation", row.Id, ct);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/organizations/{organizationId}/patients/{patientId}/medication-reconciliation/{row.Id}", Map(row));
        }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["reconciliation"] = [ex.Message] }); }
    }

    private static async Task<IResult> ReviewReconciliationAsync(Guid organizationId, Guid patientId,
        Guid reconciliationId, ReviewMedicationReconciliationRequest request, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var row = await db.PatientMedicationReconciliations.SingleOrDefaultAsync(x => x.Id == reconciliationId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.PatientId == patientId, ct);
        if (row is null) return Results.NotFound();
        var currentMedicationStatuses = new[] { MedicationStatementStatuses.Taking,
            MedicationStatementStatuses.Reported, MedicationStatementStatuses.OnHold };
        var hasCurrentMedication = await db.PatientMedicationStatements.AnyAsync(x =>
            x.OrganizationId == organizationId && x.BranchId == branch && x.PatientId == patientId &&
            x.ReconciliationId == reconciliationId && currentMedicationStatuses.Contains(x.StatusCode), ct);
        try { row.Review(actor.Value, request.DecisionCode, hasCurrentMedication); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["decisionCode"] = [ex.Message] }); }
        await AddAuditAsync(http, db, organizationId, actor.Value, "MEDICATION_RECONCILIATION_REVIEWED",
            "PatientMedicationReconciliation", row.Id, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(Map(row));
    }

    private static async Task<IResult> ListMedicationStatementsAsync(Guid organizationId, Guid patientId,
        Guid reconciliationId, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var reconciliationExists = await db.PatientMedicationReconciliations.AnyAsync(x =>
            x.Id == reconciliationId && x.OrganizationId == organizationId && x.BranchId == branch && x.PatientId == patientId, ct);
        if (!reconciliationExists) return Results.NotFound();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var rows = await db.PatientMedicationStatements.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch && x.PatientId == patientId &&
            x.ReconciliationId == reconciliationId).OrderBy(x => x.CreatedAtUtc).Take(200).ToListAsync(ct);
        await AddAuditAsync(http, db, organizationId, actor.Value, "MEDICATION_STATEMENTS_ACCESSED",
            "PatientMedicationReconciliation", reconciliationId, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(rows.Select(Map));
    }

    private static async Task<IResult> AddMedicationStatementAsync(Guid organizationId, Guid patientId,
        Guid reconciliationId, CreateMedicationStatementRequest request, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var reconciliation = await db.PatientMedicationReconciliations.SingleOrDefaultAsync(x =>
            x.Id == reconciliationId && x.OrganizationId == organizationId && x.BranchId == branch &&
            x.PatientId == patientId, ct);
        if (reconciliation is null) return Results.NotFound();
        if (MedicationReconciliationStatuses.IsReviewed(reconciliation.StatusCode))
            return Results.Conflict(new { message = "Reviewed reconciliation snapshots are immutable. Start a new reconciliation to record changes." });
        try
        {
            var row = new PatientMedicationStatement(organizationId, branch, patientId, reconciliationId,
                actor.Value, request.MedicationDisplay, request.MedicationCodeSystem, request.MedicationCode,
                request.StatusCode, request.SourceCode, request.Dose, request.Route, request.Frequency,
                request.EffectiveFromUtc, request.EffectiveToUtc);
            db.PatientMedicationStatements.Add(row);
            await AddAuditAsync(http, db, organizationId, actor.Value, "MEDICATION_STATEMENT_RECORDED",
                "PatientMedicationStatement", row.Id, ct);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/organizations/{organizationId}/patients/{patientId}/medication-reconciliation/{reconciliationId}/statements/{row.Id}", Map(row));
        }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["medicationStatement"] = [ex.Message] }); }
    }
}
