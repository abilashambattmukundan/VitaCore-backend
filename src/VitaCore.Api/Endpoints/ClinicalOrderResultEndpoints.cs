using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VitaCore.Api.Identity;
using VitaCore.Domain.Auditing;
using VitaCore.Domain.Clinical;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Api.Endpoints;

public sealed record CreateClinicalOrderResultRequest(
    string ResultTypeCode, string StatusCode, string Display, string? ResultCode, string? Value,
    string? Unit, string? InterpretationCode, string? Summary, string SourceCode,
    string? SourceReference, DateTimeOffset? ObservedAtUtc);

public sealed record EnterClinicalOrderResultInErrorRequest(string Reason);
public sealed record AcknowledgeClinicalOrderResultRequest(string? Note);

public sealed record AmendClinicalOrderResultRequest(
    string ResultTypeCode, string Display, string? ResultCode, string? Value,
    string? Unit, string? InterpretationCode, string? Summary, string SourceCode,
    string? SourceReference, DateTimeOffset? ObservedAtUtc, string AmendmentReason);

public static class ClinicalOrderResultEndpoints
{
    public static IEndpointRouteBuilder MapClinicalOrderResultEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/organizations/{organizationId:guid}/orders/{orderId:guid}/results")
            .WithTags("Clinical order results").RequireAuthorization();
        group.MapGet("", ListAsync).RequireAuthorization(AuthorizationPolicies.OrderRead);
        group.MapPost("", CreateAsync).RequireAuthorization(AuthorizationPolicies.OrderDepartmentExecute);
        group.MapPost("/{resultId:guid}/amend", AmendAsync).RequireAuthorization(AuthorizationPolicies.OrderDepartmentExecute);
        group.MapPost("/{resultId:guid}/enter-in-error", EnterInErrorAsync).RequireAuthorization(AuthorizationPolicies.OrderDepartmentExecute);
        group.MapGet("/{resultId:guid}/acknowledgements", ListAcknowledgementsAsync).RequireAuthorization(AuthorizationPolicies.OrderRead);
        group.MapPost("/{resultId:guid}/acknowledgements", AcknowledgeAsync).RequireAuthorization(AuthorizationPolicies.OrderDepartmentReview);
        return endpoints;
    }

    private static object Map(ClinicalOrderResultAcknowledgement x) => new
    {
        x.Id, x.OrderId, x.ResultId, x.AcknowledgedByIdentityId, x.Note, x.AcknowledgedAtUtc
    };

    private static async Task<IResult> ListAcknowledgementsAsync(Guid organizationId, Guid orderId,
        Guid resultId, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var order = await db.ClinicalOrders.AsNoTracking().SingleOrDefaultAsync(x =>
            x.Id == orderId && x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (order is null) return Results.NotFound();
        var result = await db.ClinicalOrderResults.AsNoTracking().SingleOrDefaultAsync(x =>
            x.Id == resultId && x.OrderId == orderId && x.OrganizationId == organizationId &&
            x.BranchId == branch, ct);
        if (result is null) return Results.NotFound();
        if (!await IsDepartmentMemberAsync(organizationId, branch, order.DepartmentCode, actor.Value, db, ct))
            return Results.Forbid();
        var rows = await db.ClinicalOrderResultAcknowledgements.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.BranchId == branch &&
                x.OrderId == orderId && x.ResultId == resultId)
            .OrderBy(x => x.AcknowledgedAtUtc).Take(100).ToListAsync(ct);
        await AddAuditAsync(http, db, organizationId, actor.Value,
            "CLINICAL_ORDER_RESULT_ACKNOWLEDGEMENTS_ACCESSED", resultId, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(rows.Select(Map));
    }

    private static async Task<IResult> AcknowledgeAsync(Guid organizationId, Guid orderId,
        Guid resultId, AcknowledgeClinicalOrderResultRequest request, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var order = await db.ClinicalOrders.SingleOrDefaultAsync(x =>
            x.Id == orderId && x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (order is null) return Results.NotFound();
        var result = await db.ClinicalOrderResults.SingleOrDefaultAsync(x =>
            x.Id == resultId && x.OrderId == orderId && x.OrganizationId == organizationId &&
            x.BranchId == branch, ct);
        if (result is null) return Results.NotFound();
        if (!await IsDepartmentMemberAsync(organizationId, branch, order.DepartmentCode, actor.Value, db, ct))
            return Results.Forbid();
        if (result.RecordedByIdentityId == actor.Value)
            return Results.Conflict(new { code = "RESULT_SELF_ACKNOWLEDGEMENT_BLOCKED",
                message = "The result author cannot acknowledge their own result." });
        if (result.StatusCode is not (ClinicalOrderResultStatuses.Final or ClinicalOrderResultStatuses.Amended) ||
            order.ResultReference != result.Id.ToString())
            return Results.Conflict(new { code = "RESULT_NOT_CURRENT_FINAL",
                message = "Only the current final result can be acknowledged." });
        if (request.Note?.Trim().Length > 1000)
            return Results.ValidationProblem(new Dictionary<string, string[]> {
                ["note"] = ["Acknowledgement note must not exceed 1000 characters."]
            });
        if (await db.ClinicalOrderResultAcknowledgements.AnyAsync(x =>
            x.ResultId == resultId && x.AcknowledgedByIdentityId == actor.Value, ct))
            return Results.Conflict(new { code = "RESULT_ALREADY_ACKNOWLEDGED",
                message = "This identity has already acknowledged the current result." });
        var acknowledgement = new ClinicalOrderResultAcknowledgement(organizationId, branch,
            orderId, resultId, actor.Value, request.Note);
        db.ClinicalOrderResultAcknowledgements.Add(acknowledgement);
        await AddAuditAsync(http, db, organizationId, actor.Value,
            "CLINICAL_ORDER_RESULT_ACKNOWLEDGED", acknowledgement.Id, ct);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            return Results.Conflict(new { code = "RESULT_ALREADY_ACKNOWLEDGED",
                message = "This identity has already acknowledged the current result." });
        }
        return Results.Created($"/api/v1/organizations/{organizationId}/orders/{orderId}/results/{resultId}/acknowledgements",
            Map(acknowledgement));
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

    private static async Task<bool> IsDepartmentMemberAsync(Guid organizationId, Guid branchId,
        string? departmentCode, Guid identityId, VitaCoreDbContext db, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(departmentCode)) return false;
        var code = departmentCode.Trim().ToUpperInvariant();
        return await db.ClinicalDepartmentMemberships.AnyAsync(m =>
            m.OrganizationId == organizationId && m.BranchId == branchId &&
            m.ExternalIdentityId == identityId && m.IsActive &&
            db.ClinicalDepartments.Any(d => d.Id == m.DepartmentId && d.OrganizationId == organizationId &&
                d.BranchId == branchId && d.DepartmentCode == code && d.IsActive), ct);
    }

    private static async Task AddAuditAsync(HttpContext http, VitaCoreDbContext db, Guid organizationId,
        Guid actorId, string action, Guid resourceId, CancellationToken ct)
    {
        db.AuditEvents.Add(new AuditEvent(actorId, organizationId, action, "ClinicalOrderResult",
            resourceId.ToString(), "SUCCESS", http.TraceIdentifier));
        await Task.CompletedTask;
    }

    private static object Map(ClinicalOrderResult x) => new
    {
        x.Id, x.OrderId, x.PatientId, x.EncounterId, x.ResultTypeCode, x.StatusCode,
        x.Display, x.ResultCode, x.Value, x.Unit, x.InterpretationCode, x.Summary,
        x.SourceCode, x.SourceReference, x.ObservedAtUtc, x.RecordedAtUtc,
        x.RecordedByIdentityId, x.SupersedesResultId, x.AmendmentReason, x.Version
    };

    private static async Task<IResult> ListAsync(Guid organizationId, Guid orderId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var order = await db.ClinicalOrders.AsNoTracking().SingleOrDefaultAsync(x =>
            x.Id == orderId && x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (order is null) return Results.NotFound();
        var rows = await db.ClinicalOrderResults.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch && x.OrderId == orderId)
            .OrderBy(x => x.RecordedAtUtc).Take(200).ToListAsync(ct);
        await AddAuditAsync(http, db, organizationId, actor.Value, "CLINICAL_ORDER_RESULTS_ACCESSED", orderId, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(rows.Select(Map));
    }

    private static async Task<IResult> CreateAsync(Guid organizationId, Guid orderId,
        CreateClinicalOrderResultRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var order = await db.ClinicalOrders.SingleOrDefaultAsync(x => x.Id == orderId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (order is null) return Results.NotFound();
        if (order.StatusCode != ClinicalOrderStatuses.InProgress) return Results.Conflict(new { message = "Results can only be recorded while the order is in progress." });
        if (order.CategoryCode is not (ClinicalOrderCategories.Laboratory or ClinicalOrderCategories.Imaging or ClinicalOrderCategories.Procedure))
            return Results.Conflict(new { message = "This order category does not accept a clinical result record." });
        if (!await IsDepartmentMemberAsync(organizationId, branch, order.DepartmentCode, actor.Value, db, ct))
            return Results.Forbid();
        var finalExists = await db.ClinicalOrderResults.AnyAsync(x => x.OrderId == orderId &&
            x.OrganizationId == organizationId && x.BranchId == branch &&
            (x.StatusCode == ClinicalOrderResultStatuses.Final || x.StatusCode == ClinicalOrderResultStatuses.Amended) &&
            !db.ClinicalOrderResults.Any(next => next.SupersedesResultId == x.Id), ct);
        if (finalExists) return Results.Conflict(new { message = "A current final result already exists. Use the amendment workflow." });
        try
        {
            var row = new ClinicalOrderResult(organizationId, branch, order.PatientId, order.EncounterId,
                order.Id, actor.Value, request.ResultTypeCode, request.StatusCode, request.Display,
                request.ResultCode, request.Value, request.Unit, request.InterpretationCode,
                request.Summary, request.SourceCode, request.SourceReference, request.ObservedAtUtc,
                null, null);
            db.ClinicalOrderResults.Add(row);
            if (row.StatusCode == ClinicalOrderResultStatuses.Final)
            {
                var orderStatus = order.StatusCode;
                order.SetCurrentResultReference(actor.Value, row.Id.ToString());
                db.ClinicalOrderStatusEvents.Add(new ClinicalOrderStatusEvent(organizationId, order.Id,
                    actor.Value, orderStatus, orderStatus, "ORDER_RESULT_RECORDED", null, order.Version));
            }
            await AddAuditAsync(http, db, organizationId, actor.Value, "CLINICAL_ORDER_RESULT_RECORDED", row.Id, ct);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/organizations/{organizationId}/orders/{orderId}/results/{row.Id}", Map(row));
        }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["result"] = [ex.Message] }); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(new { message = "The order changed concurrently. Reload before recording another result." }); }
    }

    private static async Task<IResult> AmendAsync(Guid organizationId, Guid orderId, Guid resultId,
        AmendClinicalOrderResultRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var order = await db.ClinicalOrders.SingleOrDefaultAsync(x => x.Id == orderId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (order is null) return Results.NotFound();
        if (!await IsDepartmentMemberAsync(organizationId, branch, order.DepartmentCode, actor.Value, db, ct))
            return Results.Forbid();
        if (order.StatusCode is not (ClinicalOrderStatuses.InProgress or ClinicalOrderStatuses.Completed))
            return Results.Conflict(new { message = "Results can only be amended while an order is active or completed." });
        var prior = await db.ClinicalOrderResults.SingleOrDefaultAsync(x => x.Id == resultId &&
            x.OrderId == orderId && x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (prior is null) return Results.NotFound();
        if (order.StatusCode == ClinicalOrderStatuses.Completed && order.ResultReference != prior.Id.ToString())
            return Results.Conflict(new { message = "Only the current completed result can be amended." });
        if (request.ResultTypeCode != prior.ResultTypeCode)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["resultTypeCode"] = ["An amendment must preserve the original result type."] });
        if (prior.StatusCode == ClinicalOrderResultStatuses.EnteredInError ||
            await db.ClinicalOrderResults.AnyAsync(x => x.SupersedesResultId == prior.Id, ct))
            return Results.Conflict(new { message = "Only the current result can be amended." });
        try
        {
            var row = new ClinicalOrderResult(organizationId, branch, order.PatientId, order.EncounterId,
                order.Id, actor.Value, request.ResultTypeCode, ClinicalOrderResultStatuses.Amended,
                request.Display, request.ResultCode, request.Value, request.Unit, request.InterpretationCode,
                request.Summary, request.SourceCode, request.SourceReference, request.ObservedAtUtc,
                prior.Id, request.AmendmentReason);
            db.ClinicalOrderResults.Add(row);
            var orderStatus = order.StatusCode;
            order.SetCurrentResultReference(actor.Value, row.Id.ToString());
            db.ClinicalOrderStatusEvents.Add(new ClinicalOrderStatusEvent(organizationId, order.Id,
                actor.Value, orderStatus, orderStatus, "ORDER_RESULT_AMENDED", request.AmendmentReason, order.Version));
            await AddAuditAsync(http, db, organizationId, actor.Value, "CLINICAL_ORDER_RESULT_AMENDED", row.Id, ct);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/organizations/{organizationId}/orders/{orderId}/results/{row.Id}", Map(row));
        }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["amendment"] = [ex.Message] }); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(new { message = "The order or result changed concurrently. Reload before amending." }); }
    }
    private static async Task<IResult> EnterInErrorAsync(Guid organizationId, Guid orderId, Guid resultId,
        EnterClinicalOrderResultInErrorRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var order = await db.ClinicalOrders.SingleOrDefaultAsync(x => x.Id == orderId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (order is null) return Results.NotFound();
        if (order.StatusCode is not (ClinicalOrderStatuses.InProgress or ClinicalOrderStatuses.Completed))
            return Results.Conflict(new { message = "Only active or completed orders can have a result entered in error." });
        if (!await IsDepartmentMemberAsync(organizationId, branch, order.DepartmentCode, actor.Value, db, ct))
            return Results.Forbid();
        var prior = await db.ClinicalOrderResults.SingleOrDefaultAsync(x => x.Id == resultId &&
            x.OrderId == orderId && x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (prior is null) return Results.NotFound();
        if (prior.StatusCode == ClinicalOrderResultStatuses.EnteredInError ||
            await db.ClinicalOrderResults.AnyAsync(x => x.SupersedesResultId == prior.Id, ct))
            return Results.Conflict(new { message = "Only the current result can be entered in error." });
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 1000)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["A reason up to 1000 characters is required."] });
        if (order.StatusCode == ClinicalOrderStatuses.Completed && order.ResultReference != prior.Id.ToString())
            return Results.Conflict(new { message = "Only the current completed result can reopen the order." });
        try
        {
            var row = new ClinicalOrderResult(organizationId, branch, order.PatientId, order.EncounterId,
                order.Id, actor.Value, prior.ResultTypeCode, ClinicalOrderResultStatuses.EnteredInError,
                prior.Display, prior.ResultCode, prior.Value, prior.Unit, prior.InterpretationCode,
                prior.Summary, prior.SourceCode, prior.SourceReference, prior.ObservedAtUtc,
                prior.Id, request.Reason.Trim());
            var from = order.StatusCode;
            var previousVersion = order.Version;
            order.InvalidateCurrentResultReference(actor.Value, prior.Id.ToString(), request.Reason.Trim());
            if (order.Version != previousVersion)
                db.ClinicalOrderStatusEvents.Add(new ClinicalOrderStatusEvent(organizationId, order.Id,
                    actor.Value, from, order.StatusCode, "ORDER_RESULT_ENTERED_IN_ERROR",
                    request.Reason.Trim(), order.Version));
            db.ClinicalOrderResults.Add(row);
            await AddAuditAsync(http, db, organizationId, actor.Value, "CLINICAL_ORDER_RESULT_ENTERED_IN_ERROR", row.Id, ct);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/organizations/{organizationId}/orders/{orderId}/results/{row.Id}", Map(row));
        }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["result"] = [ex.Message] }); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(new { message = "The order or result changed concurrently. Reload before retrying." }); }
    }
}
