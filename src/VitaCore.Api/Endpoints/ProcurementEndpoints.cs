using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VitaCore.Api.Identity;
using VitaCore.Domain.Auditing;
using VitaCore.Domain.Procurement;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Api.Endpoints;

public sealed record CreateProcurementVendorRequest(string VendorCode, string LegalName, string CategoryCode,
    string? ContactName, string? Email, string? Phone);
public sealed record ReviewProcurementVendorRequest(bool Approve, string Reason);
public sealed record CreateRequisitionLineRequest(string ItemDescription, decimal Quantity, string UnitCode, decimal EstimatedUnitPrice);
public sealed record CreatePurchaseRequisitionRequest(string RequisitionNumber, string DepartmentCode,
    string Purpose, DateOnly RequiredBy, IReadOnlyList<CreateRequisitionLineRequest> Lines);
public sealed record ReviewPurchaseRequisitionRequest(bool Approve, string Reason);
public sealed record CreatePurchaseOrderRequest(Guid RequisitionId, Guid VendorId,
    string PurchaseOrderNumber, DateOnly ExpectedDeliveryDate);
public sealed record IssuePurchaseOrderRequest(string? Note);
public sealed record CreateGoodsReceiptLineRequest(Guid PurchaseOrderLineId, decimal ReceivedQuantity);
public sealed record CreateGoodsReceiptRequest(Guid PurchaseOrderId, string ReceiptNumber,
    DateOnly ReceivedOn, IReadOnlyList<CreateGoodsReceiptLineRequest> Lines);

public static class ProcurementEndpoints
{
    public static IEndpointRouteBuilder MapProcurementEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/organizations/{organizationId:guid}/procurement")
            .WithTags("Procurement").RequireAuthorization();
        group.MapGet("/vendors", ListVendorsAsync).RequireAuthorization(AuthorizationPolicies.ProcurementRead);
        group.MapPost("/vendors", CreateVendorAsync).RequireAuthorization(AuthorizationPolicies.ProcurementManage);
        group.MapPost("/vendors/{vendorId:guid}/review", ReviewVendorAsync).RequireAuthorization(AuthorizationPolicies.VendorReview);
        group.MapGet("/requisitions", ListRequisitionsAsync).RequireAuthorization(AuthorizationPolicies.ProcurementRead);
        group.MapPost("/requisitions", CreateRequisitionAsync).RequireAuthorization(AuthorizationPolicies.RequisitionCreate);
        group.MapPost("/requisitions/{requisitionId:guid}/submit", SubmitRequisitionAsync).RequireAuthorization(AuthorizationPolicies.RequisitionSubmit);
        group.MapPost("/requisitions/{requisitionId:guid}/review", ReviewRequisitionAsync).RequireAuthorization(AuthorizationPolicies.RequisitionReview);
        group.MapGet("/purchase-orders", ListPurchaseOrdersAsync).RequireAuthorization(AuthorizationPolicies.ProcurementRead);
        group.MapPost("/purchase-orders", CreatePurchaseOrderAsync).RequireAuthorization(AuthorizationPolicies.PurchaseOrderCreate);
        group.MapPost("/purchase-orders/{purchaseOrderId:guid}/issue", IssuePurchaseOrderAsync).RequireAuthorization(AuthorizationPolicies.PurchaseOrderIssue);
        group.MapGet("/goods-receipts", ListGoodsReceiptsAsync).RequireAuthorization(AuthorizationPolicies.ProcurementRead);
        group.MapPost("/goods-receipts", CreateGoodsReceiptAsync).RequireAuthorization(AuthorizationPolicies.GoodsReceiptRecord);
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

    private static async Task<Guid?> ResolveActorAsync(HttpContext http, VitaCoreDbContext db,
        Guid organizationId, Guid branchId, CancellationToken ct)
    {
        if (!TryBranch(http, out var selected) || selected != branchId) return null;
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (!actor.HasValue) return null;
        var membership = await db.OrganizationMemberships.AnyAsync(x => x.OrganizationId == organizationId &&
            x.ExternalIdentityId == actor.Value && x.IsActive &&
            db.BranchMemberships.Any(b => b.OrganizationMembershipId == x.Id && b.BranchId == branchId && b.IsActive), ct);
        return membership ? actor : null;
    }

    private static async Task AddAuditAsync(HttpContext http, VitaCoreDbContext db,
        Guid organizationId, Guid actorId, string action, string resourceType, Guid resourceId)
    {
        db.AuditEvents.Add(new AuditEvent(actorId, organizationId, action, resourceType,
            resourceId.ToString(), "SUCCESS", http.TraceIdentifier));
        await Task.CompletedTask;
    }

    private static async Task<object> MapVendorAsync(ProcurementVendor vendor, VitaCoreDbContext db, CancellationToken ct)
    {
        var reviewedBy = vendor.ReviewedByIdentityId.HasValue
            ? await db.ExternalIdentities.Where(x => x.Id == vendor.ReviewedByIdentityId).Select(x => x.DisplayName).SingleOrDefaultAsync(ct)
            : null;
        return new { vendor.Id, vendor.VendorCode, vendor.LegalName, vendor.CategoryCode,
            vendor.ContactName, vendor.Email, vendor.Phone, vendor.StatusCode,
            vendor.CreatedByIdentityId, vendor.ReviewedByIdentityId, ReviewedBy = reviewedBy,
            vendor.ReviewReason, vendor.ReviewedAtUtc, vendor.Version };
    }

    private static async Task<object> MapRequisitionAsync(PurchaseRequisition req, VitaCoreDbContext db, CancellationToken ct)
    {
        var lines = await db.PurchaseRequisitionLines.AsNoTracking().Where(x =>
            x.RequisitionId == req.Id && x.OrganizationId == req.OrganizationId && x.BranchId == req.BranchId)
            .OrderBy(x => x.LineNumber).Select(x => new { x.Id, x.LineNumber, x.ItemDescription,
                x.Quantity, x.UnitCode, x.EstimatedUnitPrice }).ToListAsync(ct);
        return new { req.Id, req.RequisitionNumber, req.DepartmentCode, req.Purpose, req.RequiredBy,
            req.RequestedByIdentityId, req.StatusCode, req.EstimatedTotal, req.ReviewedByIdentityId,
            req.ReviewReason, req.ReviewedAtUtc, req.Version, Lines = lines };
    }

    private static async Task<object> MapPurchaseOrderAsync(PurchaseOrder order, VitaCoreDbContext db, CancellationToken ct)
    {
        var vendor = await db.ProcurementVendors.AsNoTracking().Where(x => x.Id == order.VendorId)
            .Select(x => x.LegalName).SingleOrDefaultAsync(ct);
        var lines = await db.PurchaseOrderLines.AsNoTracking().Where(x =>
            x.PurchaseOrderId == order.Id && x.OrganizationId == order.OrganizationId && x.BranchId == order.BranchId)
            .OrderBy(x => x.LineNumber).Select(x => new { x.Id, x.RequisitionLineId, x.LineNumber,
                x.ItemDescription, x.OrderedQuantity, x.ReceivedQuantity,
                RemainingQuantity = x.OrderedQuantity - x.ReceivedQuantity, x.UnitCode, x.UnitPrice }).ToListAsync(ct);
        return new { order.Id, order.RequisitionId, order.VendorId, VendorName = vendor,
            order.PurchaseOrderNumber, order.ExpectedDeliveryDate, order.StatusCode,
            order.CreatedByIdentityId, order.IssuedByIdentityId, order.IssuedAtUtc, order.Version,
            Lines = lines };
    }

    private static async Task<object> MapReceiptAsync(GoodsReceipt receipt, VitaCoreDbContext db, CancellationToken ct)
    {
        var lines = await db.GoodsReceiptLines.AsNoTracking().Where(x =>
            x.GoodsReceiptId == receipt.Id && x.OrganizationId == receipt.OrganizationId && x.BranchId == receipt.BranchId)
            .Select(x => new { x.Id, x.PurchaseOrderLineId, x.ReceivedQuantity }).ToListAsync(ct);
        return new { receipt.Id, receipt.PurchaseOrderId, receipt.ReceiptNumber, receipt.ReceivedOn,
            receipt.ReceivedAtUtc, receipt.ReceivedByIdentityId, receipt.IdempotencyKey, Lines = lines };
    }

    private static async Task<IResult> ListVendorsAsync(Guid organizationId, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var rows = await db.ProcurementVendors.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch).OrderBy(x => x.LegalName).Take(500).ToListAsync(ct);
        await AddAuditAsync(http, db, organizationId, actor.Value, "PROCUREMENT_VENDORS_ACCESSED", "VendorList", Guid.Empty);
        await db.SaveChangesAsync(ct);
        var result = new List<object>();
        foreach (var row in rows) result.Add(await MapVendorAsync(row, db, ct));
        return Results.Ok(result);
    }

    private static async Task<IResult> CreateVendorAsync(Guid organizationId, CreateProcurementVendorRequest request,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        ProcurementVendor vendor;
        try { vendor = new ProcurementVendor(organizationId, branch, request.VendorCode, request.LegalName,
            request.CategoryCode, request.ContactName, request.Email, request.Phone, actor.Value); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["vendor"] = [ex.Message] }); }
        db.ProcurementVendors.Add(vendor);
        await AddAuditAsync(http, db, organizationId, actor.Value, "PROCUREMENT_VENDOR_CREATED", "ProcurementVendor", vendor.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Results.Conflict(new { code = "VENDOR_CODE_CONFLICT" }); }
        return Results.Created($"/api/v1/organizations/{organizationId}/procurement/vendors/{vendor.Id}",
            await MapVendorAsync(vendor, db, ct));
    }

    private static async Task<IResult> ReviewVendorAsync(Guid organizationId, Guid vendorId,
        ReviewProcurementVendorRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var vendor = await db.ProcurementVendors.SingleOrDefaultAsync(x => x.Id == vendorId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (vendor is null) return Results.NotFound();
        try { vendor.Review(request.Approve, actor.Value, request.Reason); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { code = "VENDOR_NOT_REVIEWABLE", message = ex.Message }); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = [ex.Message] }); }
        await AddAuditAsync(http, db, organizationId, actor.Value, "PROCUREMENT_VENDOR_REVIEWED", "ProcurementVendor", vendor.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(new { code = "VENDOR_REVIEW_CONCURRENT_UPDATE" }); }
        return Results.Ok(await MapVendorAsync(vendor, db, ct));
    }

    private static async Task<IResult> ListRequisitionsAsync(Guid organizationId, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var rows = await db.PurchaseRequisitions.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch)
            .OrderByDescending(x => x.CreatedAtUtc).Take(500).ToListAsync(ct);
        await AddAuditAsync(http, db, organizationId, actor.Value, "PURCHASE_REQUISITIONS_ACCESSED", "RequisitionList", Guid.Empty);
        await db.SaveChangesAsync(ct);
        var result = new List<object>();
        foreach (var row in rows) result.Add(await MapRequisitionAsync(row, db, ct));
        return Results.Ok(result);
    }

    private static async Task<IResult> CreateRequisitionAsync(Guid organizationId,
        CreatePurchaseRequisitionRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault()?.Trim();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 120) return Results.BadRequest(new { code = "IDEMPOTENCY_KEY_REQUIRED" });
        if (request.Lines is null || request.Lines.Count is < 1 or > 100)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = ["A requisition requires between 1 and 100 lines."] });
        var department = request.DepartmentCode?.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(department) || !await db.ClinicalDepartments.AnyAsync(x =>
            x.OrganizationId == organizationId && x.BranchId == branch && x.DepartmentCode == department && x.IsActive, ct))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["departmentCode"] = ["An active department in the selected branch is required."] });
        var existing = await db.PurchaseRequisitions.AsNoTracking().SingleOrDefaultAsync(x =>
            x.OrganizationId == organizationId && x.BranchId == branch &&
            x.CreatedByIdentityId == actor.Value && x.IdempotencyKey == key, ct);
        if (existing is not null)
        {
            var prior = await db.PurchaseRequisitionLines.AsNoTracking().Where(x => x.RequisitionId == existing.Id)
                .OrderBy(x => x.LineNumber).ToListAsync(ct);
            var same = existing.RequisitionNumber == request.RequisitionNumber.Trim().ToUpperInvariant() &&
                existing.DepartmentCode == department && existing.Purpose == request.Purpose.Trim() &&
                existing.RequiredBy == request.RequiredBy && prior.Count == request.Lines.Count &&
                prior.Zip(request.Lines).All(pair => pair.First.ItemDescription == pair.Second.ItemDescription.Trim() &&
                    pair.First.Quantity == pair.Second.Quantity && pair.First.UnitCode == pair.Second.UnitCode.Trim().ToUpperInvariant() &&
                    pair.First.EstimatedUnitPrice == pair.Second.EstimatedUnitPrice);
            return same ? Results.Ok(await MapRequisitionAsync(existing, db, ct)) :
                Results.Conflict(new { code = "IDEMPOTENCY_KEY_REUSED" });
        }
        var total = decimal.Round(request.Lines.Sum(x => x.Quantity * x.EstimatedUnitPrice), 2, MidpointRounding.AwayFromZero);
        PurchaseRequisition requisition;
        try { requisition = new PurchaseRequisition(organizationId, branch, request.RequisitionNumber,
            department, request.Purpose, request.RequiredBy, actor.Value, actor.Value, key, total); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["requisition"] = [ex.Message] }); }
        db.PurchaseRequisitions.Add(requisition);
        try
        {
            for (var i = 0; i < request.Lines.Count; i++)
            {
                var line = request.Lines[i];
                db.PurchaseRequisitionLines.Add(new PurchaseRequisitionLine(organizationId, branch,
                    requisition.Id, i + 1, line.ItemDescription, line.Quantity, line.UnitCode, line.EstimatedUnitPrice));
            }
        }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = [ex.Message] }); }
        await AddAuditAsync(http, db, organizationId, actor.Value, "PURCHASE_REQUISITION_CREATED", "PurchaseRequisition", requisition.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Results.Conflict(new { code = "REQUISITION_NUMBER_OR_IDEMPOTENCY_CONFLICT" }); }
        return Results.Created($"/api/v1/organizations/{organizationId}/procurement/requisitions/{requisition.Id}",
            await MapRequisitionAsync(requisition, db, ct));
    }

    private static async Task<IResult> SubmitRequisitionAsync(Guid organizationId, Guid requisitionId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var req = await db.PurchaseRequisitions.SingleOrDefaultAsync(x => x.Id == requisitionId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (req is null) return Results.NotFound();
        if (req.RequestedByIdentityId != actor.Value) return Results.Forbid();
        if (req.StatusCode != ProcurementStatuses.Draft)
            return Results.Ok(await MapRequisitionAsync(req, db, ct));
        try { req.Submit(); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { code = "REQUISITION_NOT_DRAFT", message = ex.Message }); }
        await AddAuditAsync(http, db, organizationId, actor.Value, "PURCHASE_REQUISITION_SUBMITTED", "PurchaseRequisition", req.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(new { code = "REQUISITION_CONCURRENT_UPDATE" }); }
        return Results.Ok(await MapRequisitionAsync(req, db, ct));
    }

    private static async Task<IResult> ReviewRequisitionAsync(Guid organizationId, Guid requisitionId,
        ReviewPurchaseRequisitionRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var req = await db.PurchaseRequisitions.SingleOrDefaultAsync(x => x.Id == requisitionId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (req is null) return Results.NotFound();
        try { req.Review(request.Approve, actor.Value, request.Reason); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { code = "REQUISITION_NOT_REVIEWABLE", message = ex.Message }); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = [ex.Message] }); }
        await AddAuditAsync(http, db, organizationId, actor.Value, "PURCHASE_REQUISITION_REVIEWED", "PurchaseRequisition", req.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(new { code = "REQUISITION_CONCURRENT_UPDATE" }); }
        return Results.Ok(await MapRequisitionAsync(req, db, ct));
    }

    private static async Task<IResult> ListPurchaseOrdersAsync(Guid organizationId, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var rows = await db.PurchaseOrders.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch)
            .OrderByDescending(x => x.CreatedAtUtc).Take(500).ToListAsync(ct);
        await AddAuditAsync(http, db, organizationId, actor.Value, "PURCHASE_ORDERS_ACCESSED", "PurchaseOrderList", Guid.Empty);
        await db.SaveChangesAsync(ct);
        var result = new List<object>();
        foreach (var row in rows) result.Add(await MapPurchaseOrderAsync(row, db, ct));
        return Results.Ok(result);
    }

    private static async Task<IResult> CreatePurchaseOrderAsync(Guid organizationId,
        CreatePurchaseOrderRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault()?.Trim();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 120) return Results.BadRequest(new { code = "IDEMPOTENCY_KEY_REQUIRED" });
        var replay = await db.PurchaseOrders.AsNoTracking().SingleOrDefaultAsync(x =>
            x.OrganizationId == organizationId && x.BranchId == branch &&
            x.CreatedByIdentityId == actor.Value && x.IdempotencyKey == key, ct);
        if (replay is not null)
            return replay.RequisitionId == request.RequisitionId && replay.VendorId == request.VendorId &&
                replay.PurchaseOrderNumber == request.PurchaseOrderNumber.Trim().ToUpperInvariant() &&
                replay.ExpectedDeliveryDate == request.ExpectedDeliveryDate
                ? Results.Ok(await MapPurchaseOrderAsync(replay, db, ct))
                : Results.Conflict(new { code = "IDEMPOTENCY_KEY_REUSED" });
        var req = await db.PurchaseRequisitions.SingleOrDefaultAsync(x => x.Id == request.RequisitionId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.StatusCode == ProcurementStatuses.Approved, ct);
        if (req is null) return Results.Conflict(new { code = "REQUISITION_NOT_APPROVED" });
        var vendor = await db.ProcurementVendors.SingleOrDefaultAsync(x => x.Id == request.VendorId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.StatusCode == ProcurementStatuses.Active, ct);
        if (vendor is null) return Results.Conflict(new { code = "VENDOR_NOT_ACTIVE" });
        var reqLines = await db.PurchaseRequisitionLines.Where(x => x.RequisitionId == req.Id &&
            x.OrganizationId == organizationId && x.BranchId == branch).OrderBy(x => x.LineNumber).ToListAsync(ct);
        if (reqLines.Count == 0) return Results.Conflict(new { code = "REQUISITION_HAS_NO_LINES" });
        PurchaseOrder order;
        try { order = new PurchaseOrder(organizationId, branch, req.Id, vendor.Id,
            request.PurchaseOrderNumber, request.ExpectedDeliveryDate, actor.Value, key); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["purchaseOrder"] = [ex.Message] }); }
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.PurchaseOrders.Add(order);
        for (var i = 0; i < reqLines.Count; i++)
        {
            var line = reqLines[i];
            db.PurchaseOrderLines.Add(new PurchaseOrderLine(organizationId, branch, order.Id, line.Id,
                i + 1, line.ItemDescription, line.Quantity, line.UnitCode, line.EstimatedUnitPrice));
        }
        req.MarkOrdered();
        await AddAuditAsync(http, db, organizationId, actor.Value, "PURCHASE_ORDER_DRAFT_CREATED", "PurchaseOrder", order.Id);
        await AddAuditAsync(http, db, organizationId, actor.Value, "PURCHASE_REQUISITION_ORDERED", "PurchaseRequisition", req.Id);
        try { await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); }
        catch (DbUpdateConcurrencyException) { await transaction.RollbackAsync(ct); return Results.Conflict(new { code = "REQUISITION_CONCURRENT_UPDATE" }); }
        catch (DbUpdateException) { await transaction.RollbackAsync(ct); return Results.Conflict(new { code = "PURCHASE_ORDER_CONFLICT" }); }
        return Results.Created($"/api/v1/organizations/{organizationId}/procurement/purchase-orders/{order.Id}",
            await MapPurchaseOrderAsync(order, db, ct));
    }

    private static async Task<IResult> IssuePurchaseOrderAsync(Guid organizationId, Guid purchaseOrderId,
        IssuePurchaseOrderRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var order = await db.PurchaseOrders.SingleOrDefaultAsync(x => x.Id == purchaseOrderId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (order is null) return Results.NotFound();
        if (order.StatusCode is ProcurementStatuses.Issued or ProcurementStatuses.PartiallyReceived or ProcurementStatuses.Received)
            return Results.Ok(await MapPurchaseOrderAsync(order, db, ct));
        var vendorActive = await db.ProcurementVendors.AnyAsync(x => x.Id == order.VendorId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.StatusCode == ProcurementStatuses.Active, ct);
        if (!vendorActive) return Results.Conflict(new { code = "VENDOR_NOT_ACTIVE" });
        try { order.Issue(actor.Value); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { code = "PURCHASE_ORDER_NOT_DRAFT", message = ex.Message }); }
        await AddAuditAsync(http, db, organizationId, actor.Value, "PURCHASE_ORDER_ISSUED", "PurchaseOrder", order.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(new { code = "PURCHASE_ORDER_CONCURRENT_UPDATE" }); }
        return Results.Ok(await MapPurchaseOrderAsync(order, db, ct));
    }

    private static async Task<IResult> ListGoodsReceiptsAsync(Guid organizationId, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var rows = await db.GoodsReceipts.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch)
            .OrderByDescending(x => x.ReceivedAtUtc).Take(500).ToListAsync(ct);
        await AddAuditAsync(http, db, organizationId, actor.Value, "GOODS_RECEIPTS_ACCESSED", "GoodsReceiptList", Guid.Empty);
        await db.SaveChangesAsync(ct);
        var result = new List<object>();
        foreach (var row in rows) result.Add(await MapReceiptAsync(row, db, ct));
        return Results.Ok(result);
    }

    private static async Task<IResult> CreateGoodsReceiptAsync(Guid organizationId,
        CreateGoodsReceiptRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault()?.Trim();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 120) return Results.BadRequest(new { code = "IDEMPOTENCY_KEY_REQUIRED" });
        if (request.Lines is null || request.Lines.Count is < 1 or > 200)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = ["A goods receipt requires between 1 and 200 lines."] });
        var replay = await db.GoodsReceipts.AsNoTracking().SingleOrDefaultAsync(x =>
            x.OrganizationId == organizationId && x.BranchId == branch &&
            x.ReceivedByIdentityId == actor.Value && x.IdempotencyKey == key, ct);
        if (replay is not null)
        {
            var prior = await db.GoodsReceiptLines.AsNoTracking().Where(x => x.GoodsReceiptId == replay.Id)
                .OrderBy(x => x.PurchaseOrderLineId).ToListAsync(ct);
            var requested = request.Lines.OrderBy(x => x.PurchaseOrderLineId).ToList();
            var same = replay.PurchaseOrderId == request.PurchaseOrderId &&
                replay.ReceiptNumber == request.ReceiptNumber.Trim().ToUpperInvariant() &&
                replay.ReceivedOn == request.ReceivedOn && prior.Count == requested.Count &&
                prior.Zip(requested).All(pair => pair.First.PurchaseOrderLineId == pair.Second.PurchaseOrderLineId &&
                    pair.First.ReceivedQuantity == pair.Second.ReceivedQuantity);
            return same ? Results.Ok(await MapReceiptAsync(replay, db, ct)) :
                Results.Conflict(new { code = "IDEMPOTENCY_KEY_REUSED" });
        }
        var order = await db.PurchaseOrders.SingleOrDefaultAsync(x => x.Id == request.PurchaseOrderId &&
            x.OrganizationId == organizationId && x.BranchId == branch &&
            (x.StatusCode == ProcurementStatuses.Issued || x.StatusCode == ProcurementStatuses.PartiallyReceived), ct);
        if (order is null) return Results.Conflict(new { code = "PURCHASE_ORDER_NOT_RECEIVABLE" });
        var lineIds = request.Lines.Select(x => x.PurchaseOrderLineId).Distinct().ToArray();
        if (lineIds.Length != request.Lines.Count)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = ["A purchase order line can appear only once per receipt."] });
        var lines = await db.PurchaseOrderLines.Where(x => lineIds.Contains(x.Id) &&
            x.PurchaseOrderId == order.Id && x.OrganizationId == organizationId && x.BranchId == branch).ToListAsync(ct);
        if (lines.Count != lineIds.Length) return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = ["Every receipt line must belong to the selected purchase order."] });
        GoodsReceipt receipt;
        try { receipt = new GoodsReceipt(organizationId, branch, order.Id, request.ReceiptNumber,
            actor.Value, request.ReceivedOn, key); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["receipt"] = [ex.Message] }); }
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.GoodsReceipts.Add(receipt);
        try
        {
            foreach (var input in request.Lines)
            {
                var line = lines.Single(x => x.Id == input.PurchaseOrderLineId);
                line.RecordReceived(input.ReceivedQuantity);
                db.GoodsReceiptLines.Add(new GoodsReceiptLine(organizationId, branch, receipt.Id,
                    line.Id, input.ReceivedQuantity));
            }
        }
        catch (ArgumentException ex)
        {
            await transaction.RollbackAsync(ct);
            return Results.Conflict(new { code = "RECEIVED_QUANTITY_INVALID", message = ex.Message });
        }
        var allOrderLines = await db.PurchaseOrderLines.Where(x => x.PurchaseOrderId == order.Id).ToListAsync(ct);
        var fullyReceived = allOrderLines.All(x => x.ReceivedQuantity == x.OrderedQuantity);
        order.UpdateReceiptStatus(fullyReceived);
        var requisition = await db.PurchaseRequisitions.SingleAsync(x => x.Id == order.RequisitionId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        requisition.UpdateReceiptStatus(fullyReceived);
        await AddAuditAsync(http, db, organizationId, actor.Value, "GOODS_RECEIPT_RECORDED", "GoodsReceipt", receipt.Id);
        await AddAuditAsync(http, db, organizationId, actor.Value, "PURCHASE_ORDER_RECEIPT_UPDATED", "PurchaseOrder", order.Id);
        try { await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); }
        catch (DbUpdateConcurrencyException) { await transaction.RollbackAsync(ct); return Results.Conflict(new { code = "PURCHASE_ORDER_CONCURRENT_UPDATE" }); }
        catch (DbUpdateException) { await transaction.RollbackAsync(ct); return Results.Conflict(new { code = "GOODS_RECEIPT_CONFLICT" }); }
        return Results.Created($"/api/v1/organizations/{organizationId}/procurement/goods-receipts/{receipt.Id}",
            await MapReceiptAsync(receipt, db, ct));
    }
}
