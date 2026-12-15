using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VitaCore.Api.Identity;
using VitaCore.Application.Clinical;
using VitaCore.Domain.Auditing;
using VitaCore.Domain.Clinical;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Api.Endpoints;

public sealed record CreateClinicalOrderRequest(
    Guid PatientId,
    Guid EncounterId,
    string OrderNumber,
    string CategoryCode,
    string Display,
    string PriorityCode,
    string? CodeSystem,
    string? OrderCode,
    string? Indication,
    string? Instructions,
    string? DepartmentCode,
    string? MedicationDoseValue,
    string? MedicationDoseUnit,
    string? MedicationRouteCode,
    string? MedicationFrequencyCode,
    string? MedicationDuration,
    decimal? MedicationQuantity,
    string? MedicationQuantityUnit);

public sealed record ClinicalOrderResponse(
    Guid Id, Guid PatientId, Guid EncounterId, string OrderNumber, string CategoryCode,
    string Display, string PriorityCode, string? CodeSystem, string? OrderCode, string? Indication,
    string? Instructions, string? DepartmentCode, string StatusCode, string SafetyAssessmentStatusCode,
    string? SafetyAssessmentReference, string? ResultReference, Guid? SupersedesOrderId, string? ReplacementReason, Guid RequestedByIdentityId,
    Guid? AssignedToIdentityId, Guid? AcceptedByIdentityId, Guid? CompletedByIdentityId,
    Guid? AuthorizedByIdentityId, DateTimeOffset CreatedAtUtc, DateTimeOffset? SubmittedAtUtc,
    DateTimeOffset? AcceptedAtUtc, DateTimeOffset? StartedAtUtc, DateTimeOffset? CompletedAtUtc,
    DateTimeOffset? CancelledAtUtc, DateTimeOffset? RejectedAtUtc, DateTimeOffset? AuthorizedAtUtc,
    int Version);

public sealed record ClinicalOrderStatusEventResponse(
    Guid Id, string FromStatusCode, string ToStatusCode, string ActionCode,
    string? Reason, int OrderVersion, Guid ActorIdentityId, DateTimeOffset OccurredAtUtc);

public sealed record ClinicalOrderTransitionRequest(string? Reason, string? ResultReference);
public sealed record ReplaceClinicalOrderRequest(string OrderNumber, string Reason);
public sealed record AssignClinicalOrderRequest(string DepartmentCode, Guid? AssignedToIdentityId);

public static class ClinicalOrderEndpoints
{
    public static IEndpointRouteBuilder MapClinicalOrderEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/organizations/{organizationId:guid}/orders")
            .WithTags("Clinical orders").RequireAuthorization();
        group.MapGet("", ListAsync).RequireAuthorization(AuthorizationPolicies.OrderRead);
        group.MapPost("", CreateAsync).RequireAuthorization(AuthorizationPolicies.OrderCreate);
        group.MapGet("/{orderId:guid}", GetAsync).RequireAuthorization(AuthorizationPolicies.OrderRead);
        group.MapGet("/{orderId:guid}/replacement-chain", ReplacementChainAsync).RequireAuthorization(AuthorizationPolicies.OrderRead);
        group.MapPost("/{orderId:guid}/submit", SubmitAsync).RequireAuthorization(AuthorizationPolicies.OrderSubmit);
        group.MapPost("/{orderId:guid}/assign", AssignAsync).RequireAuthorization(AuthorizationPolicies.OrderDepartmentAccept);
        group.MapPost("/{orderId:guid}/accept", AcceptAsync).RequireAuthorization(AuthorizationPolicies.OrderDepartmentAccept);
        group.MapPost("/{orderId:guid}/start", StartAsync).RequireAuthorization(AuthorizationPolicies.OrderDepartmentExecute);
        group.MapPost("/{orderId:guid}/complete", CompleteAsync).RequireAuthorization(AuthorizationPolicies.OrderDepartmentExecute);
        group.MapPost("/{orderId:guid}/reject", RejectAsync).RequireAuthorization(AuthorizationPolicies.OrderDepartmentAccept);
        group.MapPost("/{orderId:guid}/cancel", CancelAsync).RequireAuthorization(AuthorizationPolicies.OrderCancel);
        group.MapPost("/{orderId:guid}/replace", ReplaceAsync).RequireAuthorization(
            AuthorizationPolicies.OrderReplace, AuthorizationPolicies.OrderCancel, AuthorizationPolicies.OrderCreate);
        group.MapPost("/{orderId:guid}/medication-safety-assessments", MedicationSafetyAssessmentAsync)
            .RequireAuthorization(AuthorizationPolicies.MedicationSafetyReview);
        group.MapPost("/{orderId:guid}/authorize-medication", AuthorizeMedicationAsync)
            .RequireAuthorization(AuthorizationPolicies.MedicationAuthorize);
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

    private static async Task<ClinicalOrder?> FindOrderAsync(Guid organizationId, Guid orderId,
        Guid branchId, VitaCoreDbContext db, CancellationToken ct) =>
        await db.ClinicalOrders.SingleOrDefaultAsync(x => x.Id == orderId &&
            x.OrganizationId == organizationId && x.BranchId == branchId, ct);

    private static ClinicalOrderResponse Map(ClinicalOrder x) =>
        new(x.Id, x.PatientId, x.EncounterId, x.OrderNumber, x.CategoryCode, x.Display, x.PriorityCode,
            x.CodeSystem, x.OrderCode, x.Indication, x.Instructions, x.DepartmentCode, x.StatusCode,
            x.SafetyAssessmentStatusCode, x.SafetyAssessmentReference, x.ResultReference,
            x.SupersedesOrderId, x.ReplacementReason, x.RequestedByIdentityId, x.AssignedToIdentityId, x.AcceptedByIdentityId, x.CompletedByIdentityId,
            x.AuthorizedByIdentityId, x.CreatedAtUtc, x.SubmittedAtUtc, x.AcceptedAtUtc, x.StartedAtUtc,
            x.CompletedAtUtc, x.CancelledAtUtc, x.RejectedAtUtc, x.AuthorizedAtUtc, x.Version);

    private static async Task AddAuditAsync(HttpContext http, VitaCoreDbContext db, Guid organizationId,
        string action, ClinicalOrder order, Guid actorId, string? reason, CancellationToken ct)
    {
        db.AuditEvents.Add(new AuditEvent(actorId, organizationId, action, "ClinicalOrder",
            order.Id.ToString(), "SUCCESS", http.TraceIdentifier));
        db.ClinicalOrderStatusEvents.Add(new ClinicalOrderStatusEvent(organizationId, order.Id,
            actorId, order.StatusCode, order.StatusCode, action, reason, order.Version));
        await Task.CompletedTask;
    }

    private static async Task<IResult> ListAsync(Guid organizationId, HttpContext http, VitaCoreDbContext db,
        Guid? patientId, Guid? encounterId, string? category, string? status, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var query = db.ClinicalOrders.AsNoTracking().Where(x => x.OrganizationId == organizationId && x.BranchId == branch);
        if (patientId.HasValue) query = query.Where(x => x.PatientId == patientId.Value);
        if (encounterId.HasValue) query = query.Where(x => x.EncounterId == encounterId.Value);
        if (!string.IsNullOrWhiteSpace(category)) query = query.Where(x => x.CategoryCode == category.Trim().ToUpperInvariant());
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(x => x.StatusCode == status.Trim().ToUpperInvariant());
        var rows = await query.OrderByDescending(x => x.CreatedAtUtc).Take(100).ToListAsync(ct);
        return Results.Ok(rows.Select(Map));
    }

    private static async Task<IResult> CreateAsync(Guid organizationId, CreateClinicalOrderRequest request,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        if (!string.IsNullOrWhiteSpace(request.DepartmentCode))
        {
            var departmentExists = await db.ClinicalDepartments.AnyAsync(x => x.OrganizationId == organizationId &&
                x.BranchId == branch && x.DepartmentCode == request.DepartmentCode.Trim().ToUpperInvariant() && x.IsActive, ct);
            if (!departmentExists) return Results.ValidationProblem(new Dictionary<string, string[]> {
                ["departmentCode"] = ["An active department in this branch is required."]
            });
        }
        var idempotencyKey = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(idempotencyKey)) return Results.BadRequest(new { code = "IDEMPOTENCY_KEY_REQUIRED", message = "Idempotency-Key header is required." });
        var existing = await db.ClinicalOrders.SingleOrDefaultAsync(x => x.OrganizationId == organizationId &&
            x.BranchId == branch && x.RequestedByIdentityId == actor.Value && x.IdempotencyKey == idempotencyKey, ct);
        if (existing is not null)
        {
            if (existing.PatientId != request.PatientId || existing.EncounterId != request.EncounterId ||
                existing.CategoryCode != request.CategoryCode || existing.Display != request.Display.Trim())
                return Results.Conflict(new { code = "IDEMPOTENCY_KEY_REUSED", message = "This idempotency key was already used for a different order." });
            return Results.Ok(Map(existing));
        }
        var encounter = await db.ClinicalEncounters.SingleOrDefaultAsync(x => x.Id == request.EncounterId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (encounter is null || encounter.PatientId != request.PatientId) return Results.NotFound();
        if (encounter.StatusCode != ClinicalEncounterStatuses.InProgress)
            return Results.Conflict(new { code = "ENCOUNTER_CLOSED", message = "Orders can only be created for an in-progress encounter." });
        if (!await db.Patients.AnyAsync(x => x.Id == request.PatientId && x.OrganizationId == organizationId &&
            x.BranchId == branch && x.IsActive, ct)) return Results.NotFound();
        ClinicalOrder order;
        try
        {
            order = new ClinicalOrder(organizationId, branch, request.PatientId, request.EncounterId,
                actor.Value, request.OrderNumber, request.CategoryCode, request.Display, request.PriorityCode,
                request.CodeSystem, request.OrderCode, request.Indication, request.Instructions, idempotencyKey,
                request.DepartmentCode, request.MedicationDoseValue, request.MedicationDoseUnit,
                request.MedicationRouteCode, request.MedicationFrequencyCode, request.MedicationDuration,
                request.MedicationQuantity, request.MedicationQuantityUnit);
        }
        catch (ArgumentException ex)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["order"] = [ex.Message] });
        }
        db.ClinicalOrders.Add(order);
        db.ClinicalOrderStatusEvents.Add(new ClinicalOrderStatusEvent(organizationId, order.Id,
            actor.Value, "NONE", ClinicalOrderStatuses.Draft, "ORDER_CREATED", null, order.Version));
        db.AuditEvents.Add(new AuditEvent(actor.Value, organizationId, "CLINICAL_ORDER_CREATED",
            "ClinicalOrder", order.Id.ToString(), "SUCCESS", http.TraceIdentifier));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Results.Conflict(new { code = "ORDER_CONFLICT", message = "Order number or idempotency key already exists." }); }
        return Results.Created($"/api/v1/organizations/{organizationId}/orders/{order.Id}", Map(order));
    }

    private static async Task<IResult> GetAsync(Guid organizationId, Guid orderId, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var order = await FindOrderAsync(organizationId, orderId, branch, db, ct);
        if (order is null) return Results.NotFound();
        var events = await db.ClinicalOrderStatusEvents.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.OrderId == orderId)
            .OrderBy(x => x.OccurredAtUtc).ToListAsync(ct);
        return Results.Ok(new { order = Map(order), history = events.Select(x =>
            new ClinicalOrderStatusEventResponse(x.Id, x.FromStatusCode, x.ToStatusCode, x.ActionCode,
                x.Reason, x.OrderVersion, x.ActorIdentityId, x.OccurredAtUtc)) });
    }

    private static async Task<IResult> SubmitAsync(Guid organizationId, Guid orderId, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct) =>
        await TransitionAsync(organizationId, orderId, http, db, "ORDER_SUBMITTED",
            (order, actor) => order.Submit(), ct);

    private static async Task<IResult> AssignAsync(Guid organizationId, Guid orderId,
        AssignClinicalOrderRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var order = await FindOrderAsync(organizationId, orderId, branch, db, ct);
        if (order is null) return Results.NotFound();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        if (order.StatusCode is ClinicalOrderStatuses.Completed or ClinicalOrderStatuses.Cancelled or ClinicalOrderStatuses.Rejected)
            return Results.Conflict(new { code = "ORDER_TERMINAL", message = "A terminal order cannot be reassigned." });
        if (string.IsNullOrWhiteSpace(request.DepartmentCode)) return Results.ValidationProblem(new Dictionary<string, string[]> { ["departmentCode"] = ["Department code is required."] });
        var department = await db.ClinicalDepartments.SingleOrDefaultAsync(x =>
            x.OrganizationId == organizationId && x.BranchId == branch &&
            x.DepartmentCode == request.DepartmentCode.Trim().ToUpperInvariant() && x.IsActive, ct);
        if (department is null) return Results.ValidationProblem(new Dictionary<string, string[]> {
            ["departmentCode"] = ["An active department in this branch is required."]
        });
        if (!await IsDepartmentMemberAsync(organizationId, branch, request.DepartmentCode, actor.Value, db, ct))
            return Results.Forbid();
        if (request.AssignedToIdentityId.HasValue)
        {
            var hasBranchMembership = await db.OrganizationMemberships.AnyAsync(m =>
                m.ExternalIdentityId == request.AssignedToIdentityId.Value &&
                m.OrganizationId == organizationId && m.IsActive &&
                db.ExternalIdentities.Any(e => e.Id == request.AssignedToIdentityId.Value && e.IsActive) &&
                db.BranchMemberships.Any(bm => bm.OrganizationMembershipId == m.Id &&
                    bm.BranchId == branch && bm.IsActive), ct);
            if (!hasBranchMembership) return Results.Forbid();
            if (!await IsDepartmentMemberAsync(organizationId, branch, request.DepartmentCode,
                request.AssignedToIdentityId.Value, db, ct)) return Results.Forbid();
        }
        var from = order.StatusCode;
        try { order.Assign(request.DepartmentCode, request.AssignedToIdentityId); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["departmentCode"] = [ex.Message] }); }
        db.ClinicalOrderStatusEvents.Add(new ClinicalOrderStatusEvent(organizationId, order.Id,
            actor.Value, from, order.StatusCode, "ORDER_ASSIGNED", null, order.Version));
        db.AuditEvents.Add(new AuditEvent(actor.Value, organizationId, "CLINICAL_ORDER_ASSIGNED", "ClinicalOrder",
            order.Id.ToString(), "SUCCESS", http.TraceIdentifier));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(new { code = "ORDER_VERSION_CONFLICT", message = "Order changed concurrently. Refresh before retrying." }); }
        return Results.Ok(Map(order));
    }

    private static async Task<IResult> AcceptAsync(Guid organizationId, Guid orderId, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct) =>
        await TransitionAsync(organizationId, orderId, http, db, "ORDER_ACCEPTED",
            (order, actor) => order.Accept(actor), ct, requireDepartmentMembership: true);

    private static async Task<IResult> StartAsync(Guid organizationId, Guid orderId, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct) =>
        await TransitionAsync(organizationId, orderId, http, db, "ORDER_STARTED",
            (order, actor) => order.Start(), ct, requireDepartmentMembership: true);

    private static async Task<IResult> CompleteAsync(Guid organizationId, Guid orderId,
        ClinicalOrderTransitionRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var order = await FindOrderAsync(organizationId, orderId, branch, db, ct);
        if (order is null) return Results.NotFound();
        if (order.CategoryCode is ClinicalOrderCategories.Laboratory or ClinicalOrderCategories.Imaging)
        {
            if (!Guid.TryParse(request.ResultReference, out var resultId))
                return Results.ValidationProblem(new Dictionary<string, string[]> {
                    ["resultReference"] = ["A final internal result record is required to complete this order."]
                });
            var result = await db.ClinicalOrderResults.SingleOrDefaultAsync(x => x.Id == resultId &&
                x.OrderId == orderId && x.OrganizationId == organizationId && x.BranchId == branch &&
                x.PatientId == order.PatientId && x.EncounterId == order.EncounterId, ct);
            if (result is null || !ClinicalOrderResultStatuses.IsFinal(result.StatusCode) || order.ResultReference != resultId.ToString())
                return Results.Conflict(new { message = "A final result belonging to this order is required." });
            var superseded = await db.ClinicalOrderResults.AnyAsync(x => x.SupersedesResultId == result.Id, ct);
            if (superseded) return Results.Conflict(new { message = "The selected result has been superseded. Use the latest final result." });
        }
        return await TransitionAsync(organizationId, orderId, http, db, "ORDER_COMPLETED",
            (current, actor) => current.Complete(actor, request.ResultReference), ct, request.Reason, true);
    }

    private static async Task<IResult> RejectAsync(Guid organizationId, Guid orderId,
        ClinicalOrderTransitionRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct) =>
        await TransitionAsync(organizationId, orderId, http, db, "ORDER_REJECTED",
            (order, actor) => order.Reject(actor, request.Reason ?? string.Empty), ct, request.Reason, true);

    private static async Task<IResult> ReplacementChainAsync(Guid organizationId, Guid orderId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var selected = await FindOrderAsync(organizationId, orderId, branch, db, ct);
        if (selected is null) return Results.NotFound();

        const int maximumChainLength = 100;
        var chain = new List<ClinicalOrder> { selected };
        var seen = new HashSet<Guid> { selected.Id };

        var root = selected;
        while (root.SupersedesOrderId.HasValue)
        {
            if (chain.Count >= maximumChainLength)
                return Results.Conflict(new { code = "ORDER_REPLACEMENT_CHAIN_LIMIT", message = "The replacement chain exceeds the supported history limit." });
            var parent = await FindOrderAsync(organizationId, root.SupersedesOrderId.Value, branch, db, ct);
            if (parent is null || parent.PatientId != selected.PatientId || parent.EncounterId != selected.EncounterId)
                return Results.Conflict(new { code = "ORDER_REPLACEMENT_CHAIN_BROKEN", message = "The replacement chain contains a missing or mismatched source order." });
            if (!seen.Add(parent.Id))
                return Results.Conflict(new { code = "ORDER_REPLACEMENT_CHAIN_CYCLE", message = "A cycle was detected in the replacement chain." });
            chain.Insert(0, parent);
            root = parent;
        }

        var current = selected;
        while (true)
        {
            if (chain.Count >= maximumChainLength)
            {
                var hasMore = await db.ClinicalOrders.AnyAsync(x => x.OrganizationId == organizationId &&
                    x.BranchId == branch && x.SupersedesOrderId == current.Id, ct);
                if (hasMore)
                    return Results.Conflict(new { code = "ORDER_REPLACEMENT_CHAIN_LIMIT", message = "The replacement chain exceeds the supported history limit." });
                break;
            }

            var next = await db.ClinicalOrders.AsNoTracking().SingleOrDefaultAsync(x =>
                x.OrganizationId == organizationId && x.BranchId == branch &&
                x.SupersedesOrderId == current.Id, ct);
            if (next is null) break;
            if (next.PatientId != selected.PatientId || next.EncounterId != selected.EncounterId ||
                !seen.Add(next.Id))
                return Results.Conflict(new { code = "ORDER_REPLACEMENT_CHAIN_INVALID", message = "The replacement chain contains a cycle or crosses patient/encounter boundaries." });
            chain.Add(next);
            current = next;
        }

        var orderIds = chain.Select(x => x.Id).ToArray();
        var events = await db.ClinicalOrderStatusEvents.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && orderIds.Contains(x.OrderId))
            .OrderBy(x => x.OccurredAtUtc).Take(1000).ToListAsync(ct);
        db.AuditEvents.Add(new AuditEvent(actor.Value, organizationId, "CLINICAL_ORDER_REPLACEMENT_CHAIN_ACCESSED",
            "ClinicalOrder", selected.Id.ToString(), "SUCCESS", http.TraceIdentifier));
        await db.SaveChangesAsync(ct);

        return Results.Ok(new
        {
            selectedOrderId = selected.Id,
            orders = chain.Select(Map),
            history = events.Select(x => new ClinicalOrderStatusEventResponse(
                x.Id, x.FromStatusCode, x.ToStatusCode, x.ActionCode, x.Reason,
                x.OrderVersion, x.ActorIdentityId, x.OccurredAtUtc))
        });
    }

    private static async Task<IResult> ReplaceAsync(Guid organizationId, Guid orderId,
        ReplaceClinicalOrderRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var idempotencyKey = http.Request.Headers["Idempotency-Key"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(idempotencyKey))
            return Results.BadRequest(new { code = "IDEMPOTENCY_KEY_REQUIRED", message = "Idempotency-Key is required." });
        var prior = await FindOrderAsync(organizationId, orderId, branch, db, ct);
        if (prior is null) return Results.NotFound();
        var replay = await db.ClinicalOrders.SingleOrDefaultAsync(x => x.OrganizationId == organizationId &&
            x.BranchId == branch && x.IdempotencyKey == idempotencyKey, ct);
        if (replay is not null)
            return replay.SupersedesOrderId == prior.Id
                ? Results.Ok(Map(replay))
                : Results.Conflict(new { code = "IDEMPOTENCY_KEY_CONFLICT", message = "The idempotency key belongs to a different order." });
        if (string.IsNullOrWhiteSpace(request.OrderNumber) || string.IsNullOrWhiteSpace(request.Reason) ||
            request.Reason.Trim().Length > 1000)
            return Results.ValidationProblem(new Dictionary<string, string[]> {
                ["replacement"] = ["A new order number and a reason up to 1000 characters are required."]
            });
        if (prior.StatusCode is ClinicalOrderStatuses.Completed or ClinicalOrderStatuses.Cancelled or ClinicalOrderStatuses.Rejected)
            return Results.Conflict(new { message = "Only a draft, submitted, accepted or in-progress order can be replaced." });
        if (await db.ClinicalOrders.AnyAsync(x => x.SupersedesOrderId == prior.Id, ct))
            return Results.Conflict(new { message = "This order already has a replacement." });
        if (!string.IsNullOrWhiteSpace(prior.DepartmentCode) &&
            !await IsDepartmentMemberAsync(organizationId, branch, prior.DepartmentCode, actor.Value, db, ct))
            return Results.Forbid();

        ClinicalOrder replacement;
        var previousStatus = prior.StatusCode;
        try
        {
            replacement = new ClinicalOrder(organizationId, branch, prior.PatientId, prior.EncounterId,
                actor.Value, request.OrderNumber.Trim(), prior.CategoryCode, prior.Display, prior.PriorityCode,
                prior.CodeSystem, prior.OrderCode, prior.Indication, prior.Instructions, idempotencyKey.Trim(),
                prior.DepartmentCode, prior.MedicationDoseValue, prior.MedicationDoseUnit,
                prior.MedicationRouteCode, prior.MedicationFrequencyCode, prior.MedicationDuration,
                prior.MedicationQuantity, prior.MedicationQuantityUnit, prior.Id, request.Reason.Trim());
            prior.Cancel(actor.Value, request.Reason.Trim());
        }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["replacement"] = [ex.Message] }); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }

        db.ClinicalOrders.Add(replacement);
        db.ClinicalOrderStatusEvents.Add(new ClinicalOrderStatusEvent(organizationId, prior.Id,
            actor.Value, previousStatus, ClinicalOrderStatuses.Cancelled, "ORDER_REPLACED",
            request.Reason.Trim(), prior.Version));
        db.ClinicalOrderStatusEvents.Add(new ClinicalOrderStatusEvent(organizationId, replacement.Id,
            actor.Value, "NONE", ClinicalOrderStatuses.Draft, "ORDER_REPLACEMENT_CREATED",
            request.Reason.Trim(), replacement.Version));
        db.AuditEvents.Add(new AuditEvent(actor.Value, organizationId, "CLINICAL_ORDER_REPLACED",
            "ClinicalOrder", prior.Id.ToString(), "SUCCESS", http.TraceIdentifier));
        db.AuditEvents.Add(new AuditEvent(actor.Value, organizationId, "CLINICAL_ORDER_REPLACEMENT_CREATED",
            "ClinicalOrder", replacement.Id.ToString(), "SUCCESS", http.TraceIdentifier));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Results.Conflict(new { code = "ORDER_REPLACEMENT_CONFLICT", message = "The replacement number, idempotency key or source-order link is already in use." }); }
        return Results.Created($"/api/v1/organizations/{organizationId}/orders/{replacement.Id}", Map(replacement));
    }

    private static async Task<IResult> CancelAsync(Guid organizationId, Guid orderId,
        ClinicalOrderTransitionRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct) =>
        await TransitionAsync(organizationId, orderId, http, db, "ORDER_CANCELLED",
            (order, actor) => order.Cancel(actor, request.Reason ?? string.Empty), ct, request.Reason);

    private static async Task<IResult> TransitionAsync(Guid organizationId, Guid orderId,
        HttpContext http, VitaCoreDbContext db, string action,
        Action<ClinicalOrder, Guid> transition, CancellationToken ct, string? reason = null, bool requireDepartmentMembership = false)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var order = await FindOrderAsync(organizationId, orderId, branch, db, ct);
        if (order is null) return Results.NotFound();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        if (requireDepartmentMembership && !await IsDepartmentMemberAsync(organizationId, branch,
            order.DepartmentCode, actor.Value, db, ct)) return Results.Forbid();
        var from = order.StatusCode;
        try { transition(order, actor.Value); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { code = "INVALID_ORDER_TRANSITION", message = ex.Message }); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["transition"] = [ex.Message] }); }
        db.ClinicalOrderStatusEvents.Add(new ClinicalOrderStatusEvent(organizationId, order.Id, actor.Value,
            from, order.StatusCode, action, reason, order.Version));
        db.AuditEvents.Add(new AuditEvent(actor.Value, organizationId, action, "ClinicalOrder",
            order.Id.ToString(), "SUCCESS", http.TraceIdentifier));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(new { code = "ORDER_VERSION_CONFLICT", message = "Order changed concurrently. Refresh before retrying." }); }
        return Results.Ok(Map(order));
    }

    private static async Task<IResult> MedicationSafetyAssessmentAsync(Guid organizationId, Guid orderId,
        HttpContext http, VitaCoreDbContext db, IMedicationSafetyAssessmentProvider provider, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var order = await FindOrderAsync(organizationId, orderId, branch, db, ct);
        if (order is null) return Results.NotFound();
        if (order.CategoryCode != ClinicalOrderCategories.Medication)
            return Results.Conflict(new { code = "NOT_MEDICATION_ORDER" });
        if (order.StatusCode != ClinicalOrderStatuses.Draft)
            return Results.Conflict(new { code = "MEDICATION_ORDER_NOT_DRAFT" });

        var allergyReview = await db.PatientAllergyReconciliations.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.BranchId == branch && x.PatientId == order.PatientId)
            .OrderByDescending(x => x.RecordedAtUtc).FirstOrDefaultAsync(ct);
        if (allergyReview is null || allergyReview.StatusCode == PatientAllergyReconciliationStatuses.ReconciliationRequired)
            return Results.Conflict(new { code = "ALLERGY_RECONCILIATION_REQUIRED", message = "A current, explicitly reviewed allergy reconciliation is required." });

        var medicationReview = await db.PatientMedicationReconciliations.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.BranchId == branch && x.PatientId == order.PatientId)
            .OrderByDescending(x => x.ReconciledAtUtc).FirstOrDefaultAsync(ct);
        if (medicationReview is null || !MedicationReconciliationStatuses.IsReviewed(medicationReview.StatusCode))
            return Results.Conflict(new { code = "MEDICATION_RECONCILIATION_REQUIRED", message = "A current, explicitly reviewed medication reconciliation is required." });

        var allergies = await db.PatientAllergyStatements.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch && x.PatientId == order.PatientId &&
            x.ClinicalStatusCode == "ACTIVE" && x.VerificationStatusCode != "ENTERED_IN_ERROR")
            .Select(x => new MedicationSafetyAllergyInput(x.SubstanceDisplay, x.SubstanceCodeSystem,
                x.SubstanceCode, x.Reaction, x.SeverityCode, x.VerificationStatusCode)).ToListAsync(ct);
        if (allergyReview.StatusCode == PatientAllergyReconciliationStatuses.ReviewedNoKnownAllergies && allergies.Count != 0)
            return Results.Conflict(new { code = "ALLERGY_REVIEW_STALE", message = "Active allergy assertions conflict with the reviewed no-known-allergies decision." });
        if (allergyReview.StatusCode == PatientAllergyReconciliationStatuses.AllergiesRecorded &&
            (allergies.Count == 0 || allergies.Any(x => x.VerificationStatusCode != "VERIFIED")))
            return Results.Conflict(new { code = "ALLERGY_REVIEW_STALE", message = "Recorded allergies must remain present and verified before safety review." });

        var currentMedicationStatuses = new[] { MedicationStatementStatuses.Taking,
            MedicationStatementStatuses.Reported, MedicationStatementStatuses.OnHold };
        var medications = await db.PatientMedicationStatements.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch && x.PatientId == order.PatientId &&
            x.ReconciliationId == medicationReview.Id && currentMedicationStatuses.Contains(x.StatusCode))
            .Select(x => new MedicationSafetyMedicationInput(x.MedicationDisplay, x.MedicationCodeSystem,
                x.MedicationCode, x.StatusCode, x.Dose, x.Route, x.Frequency)).ToListAsync(ct);
        if (medicationReview.StatusCode == "REVIEWED_NO_CURRENT_MEDICATION" && medications.Count != 0)
            return Results.Conflict(new { code = "MEDICATION_REVIEW_STALE", message = "Current medication statements conflict with the reviewed no-current-medication decision." });
        if (medicationReview.StatusCode == "MEDICATIONS_RECORDED" && medications.Count == 0)
            return Results.Conflict(new { code = "MEDICATION_REVIEW_STALE", message = "The reviewed medication list is no longer available." });

        var input = new MedicationSafetyAssessmentInput(organizationId, branch, order.PatientId,
            order.Id, actor.Value, order.Display, order.CodeSystem, order.OrderCode,
            order.MedicationDoseValue, order.MedicationDoseUnit, order.MedicationRouteCode,
            order.MedicationFrequencyCode, order.MedicationDuration, order.MedicationQuantity,
            order.MedicationQuantityUnit, allergyReview.StatusCode, medicationReview.StatusCode,
            allergies, medications);
        var outcome = await provider.AssessAsync(input, ct);
        if (outcome.StatusCode == "UNAVAILABLE" || string.IsNullOrWhiteSpace(outcome.AssessmentReference))
            return Results.Problem(statusCode: 503, title: "Medication safety review is unavailable.",
                detail: outcome.Message ?? "A governed medication safety provider is not configured or did not return a traceable assessment.",
                extensions: new Dictionary<string, object?> { ["code"] = outcome.ReasonCode ?? "SAFETY_REVIEW_UNAVAILABLE" });
        try { order.RecordSafetyAssessment(outcome.StatusCode, outcome.AssessmentReference, outcome.AssessedAtUtc); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["assessment"] = [ex.Message] }); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { code = "SAFETY_ASSESSMENT_REJECTED", message = ex.Message }); }
        db.AuditEvents.Add(new AuditEvent(actor.Value, organizationId, "MEDICATION_SAFETY_ASSESSMENT_RECORDED",
            "ClinicalOrder", order.Id.ToString(), "SUCCESS", http.TraceIdentifier));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(new { code = "ORDER_VERSION_CONFLICT", message = "Order changed during safety review. Reload and retry." }); }
        var response = new { order = Map(order), assessment = new {
            outcome.StatusCode, outcome.AssessmentReference, outcome.ReasonCode,
            outcome.Message, outcome.RuleSetVersion, outcome.AssessedAtUtc } };
        return outcome.StatusCode == "PASSED" ? Results.Ok(response) : Results.Conflict(response);
    }

    private static async Task<IResult> AuthorizeMedicationAsync(Guid organizationId, Guid orderId,
        HttpContext http, VitaCoreDbContext db, IPrescriberPrivilegeVerifier verifier, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var order = await FindOrderAsync(organizationId, orderId, branch, db, ct);
        if (order is null) return Results.NotFound();
        if (order.CategoryCode != ClinicalOrderCategories.Medication)
            return Results.Conflict(new { code = "NOT_MEDICATION_ORDER" });
        var verification = await verifier.VerifyAsync(organizationId, branch, actor.Value, ct);
        if (!verification.IsAvailable)
            return Results.Problem(statusCode: 503, title: "Prescriber privilege verification is unavailable.",
                detail: verification.Message ?? "No credential and scoped prescriber-privilege verification service is configured.",
                extensions: new Dictionary<string, object?> { ["code"] = verification.ReasonCode ?? "PRESCRIBER_PRIVILEGE_UNAVAILABLE" });
        if (!verification.IsAuthorized)
            return Results.Forbid();
        try { order.AuthorizeMedication(actor.Value); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { code = "MEDICATION_AUTHORIZATION_BLOCKED", message = ex.Message }); }
        db.AuditEvents.Add(new AuditEvent(actor.Value, organizationId, "MEDICATION_ORDER_AUTHORIZED",
            "ClinicalOrder", order.Id.ToString(), "SUCCESS", http.TraceIdentifier));
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(new { code = "ORDER_VERSION_CONFLICT", message = "Order changed during authorization. Reload and retry." }); }
        return Results.Ok(Map(order));
    }

}
