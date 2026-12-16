using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VitaCore.Api.Identity;
using VitaCore.Domain.Auditing;
using VitaCore.Domain.Accounting;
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


public sealed record CreateSupplierInvoiceLineRequest(Guid PurchaseOrderLineId, string Description,
    decimal Quantity, string UnitCode, decimal UnitPrice, decimal TaxAmount);
public sealed record CreateSupplierInvoiceRequest(Guid PurchaseOrderId, string InvoiceNumber,
    DateOnly InvoiceDate, DateOnly DueDate, string CurrencyCode,
    IReadOnlyList<CreateSupplierInvoiceLineRequest> Lines);
public sealed record ApproveSupplierInvoiceRequest(string Reason);
public sealed record ResolveSupplierInvoiceMatchExceptionRequest(string Reason);
public sealed record ReplaceSupplierInvoiceLinesRequest(IReadOnlyList<CreateSupplierInvoiceLineRequest> Lines);
public sealed record SupplierInvoiceJournalLineMappingRequest(Guid InvoiceLineId, Guid DebitLedgerAccountId, Guid? TaxLedgerAccountId);
public sealed record CreateSupplierInvoiceJournalRequest(Guid FiscalPeriodId, string JournalNumber,
    DateOnly JournalDate, Guid PayableLedgerAccountId, IReadOnlyList<SupplierInvoiceJournalLineMappingRequest> Lines);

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
        group.MapGet("/invoices", ListSupplierInvoicesAsync).RequireAuthorization(AuthorizationPolicies.SupplierInvoiceRead);
        group.MapPost("/invoices", CreateSupplierInvoiceAsync).RequireAuthorization(AuthorizationPolicies.SupplierInvoiceCapture);
        group.MapPut("/invoices/{invoiceId:guid}/lines", ReplaceSupplierInvoiceLinesAsync).RequireAuthorization(AuthorizationPolicies.SupplierInvoiceCapture);
        group.MapPost("/invoices/{invoiceId:guid}/match", MatchSupplierInvoiceAsync).RequireAuthorization(AuthorizationPolicies.SupplierInvoiceMatch);
        group.MapPost("/invoices/{invoiceId:guid}/exceptions/{exceptionId:guid}/resolve", ResolveSupplierInvoiceMatchExceptionAsync).RequireAuthorization(AuthorizationPolicies.SupplierInvoiceExceptionResolve);
        group.MapPost("/invoices/{invoiceId:guid}/approve", ApproveSupplierInvoiceAsync).RequireAuthorization(AuthorizationPolicies.SupplierInvoiceApprove);
        group.MapPost("/invoices/{invoiceId:guid}/journal", CreateSupplierInvoiceJournalAsync).RequireAuthorization(AuthorizationPolicies.SupplierInvoiceJournalHandoff);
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
            order.PurchaseOrderNumber, order.ExpectedDeliveryDate, order.CurrencyCode, order.StatusCode,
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
        var baseCurrency = await db.AccountingBaseCurrencies.AsNoTracking().SingleOrDefaultAsync(x => x.OrganizationId == organizationId, ct);
        if (baseCurrency is null) return Results.Conflict(new { code = "ACCOUNTING_BASE_CURRENCY_NOT_CONFIGURED" });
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
            request.PurchaseOrderNumber, request.ExpectedDeliveryDate, actor.Value, key, baseCurrency.BaseCurrencyCode); }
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

    private static async Task<object> MapSupplierInvoiceAsync(SupplierInvoice invoice, VitaCoreDbContext db, CancellationToken ct)
    {
        var lines = await db.SupplierInvoiceLines.AsNoTracking().Where(x => x.InvoiceId == invoice.Id &&
            x.OrganizationId == invoice.OrganizationId && x.BranchId == invoice.BranchId)
            .OrderBy(x => x.LineNumber).ToListAsync(ct);
        var lineDtos = lines.Select(x => new { x.Id, x.PurchaseOrderLineId, x.LineNumber,
            x.Description, x.Quantity, x.UnitCode, x.UnitPrice, x.TaxAmount, x.LineSubtotal }).ToList();
        var exceptionRows = await db.SupplierInvoiceMatchExceptions.AsNoTracking().Where(x =>
            x.InvoiceId == invoice.Id && x.OrganizationId == invoice.OrganizationId && x.BranchId == invoice.BranchId)
            .OrderByDescending(x => x.CreatedAtUtc).ToListAsync(ct);
        var exceptions = exceptionRows.Select(x => new { x.Id, x.InvoiceLineId,
            LineNumber = x.InvoiceLineId.HasValue ? lines.FirstOrDefault(line => line.Id == x.InvoiceLineId.Value)?.LineNumber : null,
            x.Code, x.Message, x.StatusCode, x.ResolvedByIdentityId, x.ResolutionReason, x.ResolvedAtUtc, x.CreatedAtUtc }).ToList();
        var vendor = await db.ProcurementVendors.AsNoTracking().Where(x => x.Id == invoice.VendorId)
            .Select(x => x.LegalName).SingleOrDefaultAsync(ct);
        return new { invoice.Id, invoice.VendorId, VendorName = vendor, invoice.PurchaseOrderId,
            invoice.InvoiceNumber, invoice.InvoiceDate, invoice.DueDate, invoice.CurrencyCode,
            invoice.StatusCode, invoice.Subtotal, invoice.TaxTotal, invoice.InvoiceTotal,
            invoice.CreatedByIdentityId, invoice.MatchedByIdentityId, invoice.MatchedAtUtc,
            invoice.ApprovedByIdentityId, invoice.ApprovedAtUtc, invoice.ApprovalReason,
            invoice.Version, invoice.JournalEntryId, Lines = lineDtos, MatchExceptions = exceptions };
    }

    private static async Task<IResult> ListSupplierInvoicesAsync(Guid organizationId, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var rows = await db.SupplierInvoices.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch)
            .OrderByDescending(x => x.InvoiceDate).ThenByDescending(x => x.CreatedAtUtc).Take(500).ToListAsync(ct);
        await AddAuditAsync(http, db, organizationId, actor.Value, "SUPPLIER_INVOICES_ACCESSED", "SupplierInvoiceList", Guid.Empty);
        await db.SaveChangesAsync(ct);
        var result = new List<object>();
        foreach (var row in rows) result.Add(await MapSupplierInvoiceAsync(row, db, ct));
        return Results.Ok(result);
    }

    private static async Task<IResult> CreateSupplierInvoiceAsync(Guid organizationId,
        CreateSupplierInvoiceRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault()?.Trim();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 120)
            return Results.BadRequest(new { code = "IDEMPOTENCY_KEY_REQUIRED" });
        if (request.Lines is null || request.Lines.Count is < 1 or > 200)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = ["An invoice requires between 1 and 200 lines."] });
        var replay = await db.SupplierInvoices.AsNoTracking().SingleOrDefaultAsync(x =>
            x.OrganizationId == organizationId && x.BranchId == branch &&
            x.CreatedByIdentityId == actor.Value && x.IdempotencyKey == key, ct);
        if (replay is not null)
        {
            var priorLines = await db.SupplierInvoiceLines.AsNoTracking().Where(x => x.InvoiceId == replay.Id)
                .OrderBy(x => x.LineNumber).ToListAsync(ct);
            var same = replay.PurchaseOrderId == request.PurchaseOrderId &&
                replay.InvoiceNumber == request.InvoiceNumber.Trim().ToUpperInvariant() &&
                replay.InvoiceDate == request.InvoiceDate && replay.DueDate == request.DueDate &&
                replay.CurrencyCode == request.CurrencyCode.Trim().ToUpperInvariant() &&
                priorLines.Count == request.Lines.Count && priorLines.Zip(request.Lines).All(pair =>
                    pair.First.PurchaseOrderLineId == pair.Second.PurchaseOrderLineId &&
                    pair.First.Description == pair.Second.Description.Trim() &&
                    pair.First.Quantity == pair.Second.Quantity &&
                    pair.First.UnitCode == pair.Second.UnitCode.Trim().ToUpperInvariant() &&
                    pair.First.UnitPrice == pair.Second.UnitPrice && pair.First.TaxAmount == pair.Second.TaxAmount);
            return same ? Results.Ok(await MapSupplierInvoiceAsync(replay, db, ct)) :
                Results.Conflict(new { code = "IDEMPOTENCY_KEY_REUSED" });
        }
        var order = await db.PurchaseOrders.AsNoTracking().SingleOrDefaultAsync(x =>
            x.Id == request.PurchaseOrderId && x.OrganizationId == organizationId &&
            x.BranchId == branch && (x.StatusCode == ProcurementStatuses.Issued || x.StatusCode == ProcurementStatuses.PartiallyReceived || x.StatusCode == ProcurementStatuses.Received), ct);
        if (order is null) return Results.Conflict(new { code = "PURCHASE_ORDER_NOT_INVOICABLE" });
        var vendor = await db.ProcurementVendors.AsNoTracking().SingleOrDefaultAsync(x =>
            x.Id == order.VendorId && x.OrganizationId == organizationId && x.BranchId == branch &&
            x.StatusCode == ProcurementStatuses.Active, ct);
        if (vendor is null) return Results.Conflict(new { code = "VENDOR_NOT_ACTIVE" });
        var lineIds = request.Lines.Select(x => x.PurchaseOrderLineId).Distinct().ToArray();
        if (lineIds.Length != request.Lines.Count)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = ["A purchase-order line may appear only once per invoice."] });
        var poLines = await db.PurchaseOrderLines.AsNoTracking().Where(x => lineIds.Contains(x.Id) &&
            x.PurchaseOrderId == order.Id && x.OrganizationId == organizationId && x.BranchId == branch).ToListAsync(ct);
        if (poLines.Count != lineIds.Length)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = ["Every invoice line must reference a line on the selected purchase order."] });
        SupplierInvoice invoice;
        try
        {
            invoice = new SupplierInvoice(organizationId, branch, vendor.Id, order.Id,
                request.InvoiceNumber, request.InvoiceDate, request.DueDate, request.CurrencyCode, actor.Value, key);
            decimal subtotal = 0, tax = 0;
            for (var i = 0; i < request.Lines.Count; i++)
            {
                var input = request.Lines[i];
                var line = new SupplierInvoiceLine(organizationId, branch, Guid.NewGuid(), input.PurchaseOrderLineId,
                    i + 1, input.Description, input.Quantity, input.UnitCode, input.UnitPrice, input.TaxAmount);
                subtotal += line.LineSubtotal; tax += input.TaxAmount;
            }
            invoice.SetTotals(decimal.Round(subtotal, 2), decimal.Round(tax, 2));
        }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["invoice"] = [ex.Message] }); }
        var invoiceLines = new List<SupplierInvoiceLine>();
        try
        {
            for (var i = 0; i < request.Lines.Count; i++)
            {
                var input = request.Lines[i];
                invoiceLines.Add(new SupplierInvoiceLine(organizationId, branch, invoice.Id,
                    input.PurchaseOrderLineId, i + 1, input.Description, input.Quantity,
                    input.UnitCode, input.UnitPrice, input.TaxAmount));
            }
        }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = [ex.Message] }); }
        db.SupplierInvoices.Add(invoice);
        db.SupplierInvoiceLines.AddRange(invoiceLines);
        await AddAuditAsync(http, db, organizationId, actor.Value, "SUPPLIER_INVOICE_CAPTURED", "SupplierInvoice", invoice.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Results.Conflict(new { code = "SUPPLIER_INVOICE_DUPLICATE_OR_CONFLICT" }); }
        return Results.Created($"/api/v1/organizations/{organizationId}/procurement/invoices/{invoice.Id}",
            await MapSupplierInvoiceAsync(invoice, db, ct));
    }


    private static async Task<IResult> ReplaceSupplierInvoiceLinesAsync(Guid organizationId, Guid invoiceId,
        ReplaceSupplierInvoiceLinesRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        if (request.Lines is null || request.Lines.Count is < 1 or > 200)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = ["An invoice requires between 1 and 200 lines."] });
        var invoice = await db.SupplierInvoices.SingleOrDefaultAsync(x => x.Id == invoiceId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (invoice is null) return Results.NotFound();
        if (invoice.CreatedByIdentityId != actor.Value) return Results.Forbid();
        if (invoice.StatusCode is not (AccountsPayableStatuses.Draft or AccountsPayableStatuses.Exception))
            return Results.Conflict(new { code = "INVOICE_NOT_REVISABLE" });
        var ids = request.Lines.Select(x => x.PurchaseOrderLineId).Distinct().ToArray();
        if (ids.Length != request.Lines.Count)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = ["A purchase-order line may appear only once per invoice."] });
        var poLines = await db.PurchaseOrderLines.Where(x => ids.Contains(x.Id) &&
            x.PurchaseOrderId == invoice.PurchaseOrderId && x.OrganizationId == organizationId && x.BranchId == branch).ToListAsync(ct);
        if (poLines.Count != ids.Length)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = ["Every invoice line must reference a line on the invoice purchase order."] });
        var replacement = new List<SupplierInvoiceLine>();
        decimal subtotal = 0, tax = 0;
        try
        {
            for (var i = 0; i < request.Lines.Count; i++)
            {
                var input = request.Lines[i];
                var line = new SupplierInvoiceLine(organizationId, branch, invoice.Id, input.PurchaseOrderLineId,
                    i + 1, input.Description, input.Quantity, input.UnitCode, input.UnitPrice, input.TaxAmount);
                replacement.Add(line); subtotal += line.LineSubtotal; tax += line.TaxAmount;
            }
            invoice.SetTotals(decimal.Round(subtotal, 2), decimal.Round(tax, 2));
        }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = [ex.Message] }); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { code = "INVOICE_NOT_REVISABLE", message = ex.Message }); }
        var existing = await db.SupplierInvoiceLines.Where(x => x.InvoiceId == invoice.Id &&
            x.OrganizationId == organizationId && x.BranchId == branch).ToListAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var staleExceptions = await db.SupplierInvoiceMatchExceptions.Where(x =>
            x.InvoiceId == invoice.Id && x.OrganizationId == organizationId && x.BranchId == branch &&
            x.StatusCode == SupplierInvoiceMatchExceptionStatuses.Open).ToListAsync(ct);
        foreach (var staleException in staleExceptions) staleException.Supersede();
        db.SupplierInvoiceLines.RemoveRange(existing);
        try
        {
            await db.SaveChangesAsync(ct);
            db.SupplierInvoiceLines.AddRange(replacement);
            await AddAuditAsync(http, db, organizationId, actor.Value, "SUPPLIER_INVOICE_LINES_REVISED", "SupplierInvoice", invoice.Id);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct);
            return Results.Conflict(new { code = "SUPPLIER_INVOICE_CONCURRENT_UPDATE" });
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(ct);
            return Results.Conflict(new { code = "SUPPLIER_INVOICE_LINE_CONFLICT" });
        }
        return Results.Ok(await MapSupplierInvoiceAsync(invoice, db, ct));
    }

    private static async Task<IResult> MatchSupplierInvoiceAsync(Guid organizationId, Guid invoiceId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var invoice = await db.SupplierInvoices.SingleOrDefaultAsync(x => x.Id == invoiceId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (invoice is null) return Results.NotFound();
        if (invoice.StatusCode is not (AccountsPayableStatuses.Draft or AccountsPayableStatuses.Exception))
            return Results.Conflict(new { code = "INVOICE_NOT_MATCHABLE" });
        var invoiceLines = await db.SupplierInvoiceLines.Where(x => x.InvoiceId == invoice.Id &&
            x.OrganizationId == organizationId && x.BranchId == branch).OrderBy(x => x.PurchaseOrderLineId).ToListAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var poLineIds = invoiceLines.Select(x => x.PurchaseOrderLineId).Distinct().ToArray();
        var lockedLines = await db.PurchaseOrderLines.FromSqlInterpolated(
            $"SELECT * FROM vitacore.purchase_order_lines WHERE \"Id\" = ANY ({poLineIds}) AND \"OrganizationId\" = {organizationId} AND \"BranchId\" = {branch} AND \"PurchaseOrderId\" = {invoice.PurchaseOrderId} ORDER BY \"Id\" FOR UPDATE")
            .ToListAsync(ct);
        if (lockedLines.Count != poLineIds.Length)
        {
            await transaction.RollbackAsync(ct);
            return Results.Conflict(new { code = "PURCHASE_ORDER_LINE_CHANGED" });
        }
        var purchaseOrder = await db.PurchaseOrders.AsNoTracking().SingleOrDefaultAsync(x =>
            x.Id == invoice.PurchaseOrderId && x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (purchaseOrder is null) return Results.Conflict(new { code = "INVOICE_PURCHASE_ORDER_NOT_FOUND" });
        var exceptions = new List<(string Code, int? LineNumber, string Message, Guid? InvoiceLineId)>();
        if (!string.Equals(invoice.CurrencyCode, purchaseOrder.CurrencyCode, StringComparison.Ordinal))
            exceptions.Add(("CURRENCY_MISMATCH", null, purchaseOrder.CurrencyCode is null
                ? "The purchase order has no recorded currency and must be reconciled."
                : $"Invoice currency {invoice.CurrencyCode} differs from purchase order currency {purchaseOrder.CurrencyCode}.", null));
        foreach (var line in invoiceLines)
        {
            var poLine = lockedLines.Single(x => x.Id == line.PurchaseOrderLineId);
            if (line.UnitCode != poLine.UnitCode)
                exceptions.Add(("UNIT_MISMATCH", line.LineNumber, $"Invoice line {line.LineNumber} unit {line.UnitCode} differs from PO unit {poLine.UnitCode}.", line.Id));
            if (line.UnitPrice != poLine.UnitPrice)
                exceptions.Add(("UNIT_PRICE_MISMATCH", line.LineNumber, $"Invoice line {line.LineNumber} unit price differs from the purchase order.", line.Id));
            var received = await db.GoodsReceiptLines.Where(x => x.PurchaseOrderLineId == poLine.Id &&
                x.OrganizationId == organizationId && x.BranchId == branch)
                .SumAsync(x => (decimal?)x.ReceivedQuantity, ct) ?? 0m;
            var alreadyInvoiced = await db.SupplierInvoiceLines.Where(x => x.PurchaseOrderLineId == poLine.Id &&
                x.OrganizationId == organizationId && x.BranchId == branch && x.InvoiceId != invoice.Id &&
                db.SupplierInvoices.Any(inv => inv.Id == x.InvoiceId &&
                    (inv.StatusCode == AccountsPayableStatuses.Matched || inv.StatusCode == AccountsPayableStatuses.Approved || inv.StatusCode == AccountsPayableStatuses.JournalReady ||
                     (inv.StatusCode == AccountsPayableStatuses.Exception &&
                      !db.SupplierInvoiceMatchExceptions.Any(exception => exception.InvoiceId == inv.Id &&
                          exception.Code == "RECEIPT_QUANTITY_EXCEEDED" &&
                          exception.StatusCode == SupplierInvoiceMatchExceptionStatuses.Open)))))
                .SumAsync(x => (decimal?)x.Quantity, ct) ?? 0m;
            if (line.Quantity + alreadyInvoiced > received)
                exceptions.Add(("RECEIPT_QUANTITY_EXCEEDED", line.LineNumber, $"Invoice line {line.LineNumber} exceeds accepted receipt quantity ({received}).", line.Id));
        }
        var subtotal = invoiceLines.Sum(x => x.LineSubtotal);
        var tax = invoiceLines.Sum(x => x.TaxAmount);
        if (decimal.Round(subtotal, 2) != invoice.Subtotal || decimal.Round(tax, 2) != invoice.TaxTotal)
            exceptions.Add(("INVOICE_TOTAL_MISMATCH", null, "Invoice header totals do not equal the sum of captured lines.", null));
        var hasExceptions = exceptions.Count > 0;
        try { invoice.MarkMatched(actor.Value, hasExceptions); }
        catch (InvalidOperationException ex)
        {
            await transaction.RollbackAsync(ct);
            return Results.Conflict(new { code = "INVOICE_MATCH_REQUIRES_INDEPENDENT_REVIEWER", message = ex.Message });
        }
        var priorOpenExceptions = await db.SupplierInvoiceMatchExceptions.Where(x =>
            x.InvoiceId == invoice.Id && x.OrganizationId == organizationId && x.BranchId == branch &&
            x.StatusCode == SupplierInvoiceMatchExceptionStatuses.Open).ToListAsync(ct);
        foreach (var priorException in priorOpenExceptions) priorException.Supersede();
        foreach (var exception in exceptions)
            db.SupplierInvoiceMatchExceptions.Add(new SupplierInvoiceMatchException(organizationId, branch,
                invoice.Id, exception.InvoiceLineId, exception.Code, exception.Message));
        await AddAuditAsync(http, db, organizationId, actor.Value,
            hasExceptions ? "SUPPLIER_INVOICE_MATCH_EXCEPTION" : "SUPPLIER_INVOICE_MATCHED",
            "SupplierInvoice", invoice.Id);
        try { await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct);
            return Results.Conflict(new { code = "SUPPLIER_INVOICE_CONCURRENT_UPDATE" });
        }
        var persistedExceptions = await db.SupplierInvoiceMatchExceptions.AsNoTracking().Where(x =>
            x.InvoiceId == invoice.Id && x.OrganizationId == organizationId && x.BranchId == branch)
            .OrderByDescending(x => x.CreatedAtUtc).Select(x => new { x.Id, x.InvoiceLineId, x.Code,
                x.Message, x.StatusCode, x.ResolvedByIdentityId, x.ResolutionReason, x.ResolvedAtUtc }).ToListAsync(ct);
        return Results.Ok(new { invoice = await MapSupplierInvoiceAsync(invoice, db, ct),
            hasExceptions, exceptions = persistedExceptions,
            message = hasExceptions ? "Invoice requires exception review; approval is blocked." : "Three-way match passed." });
    }


    private static async Task<IResult> ResolveSupplierInvoiceMatchExceptionAsync(Guid organizationId,
        Guid invoiceId, Guid exceptionId, ResolveSupplierInvoiceMatchExceptionRequest request,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var invoice = await db.SupplierInvoices.SingleOrDefaultAsync(x => x.Id == invoiceId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (invoice is null) return Results.NotFound();
        if (invoice.StatusCode != AccountsPayableStatuses.Exception)
            return Results.Conflict(new { code = "INVOICE_HAS_NO_OPEN_MATCH_EXCEPTIONS" });
        if (actor.Value == invoice.CreatedByIdentityId || actor.Value == invoice.MatchedByIdentityId)
            return Results.Conflict(new { code = "EXCEPTION_RESOLUTION_REQUIRES_INDEPENDENT_REVIEWER" });
        var exception = await db.SupplierInvoiceMatchExceptions.SingleOrDefaultAsync(x =>
            x.Id == exceptionId && x.InvoiceId == invoiceId && x.OrganizationId == organizationId &&
            x.BranchId == branch, ct);
        if (exception is null) return Results.NotFound();
        try { exception.Resolve(actor.Value, request.Reason); }
        catch (InvalidOperationException ex)
        {
            return Results.Conflict(new { code = "EXCEPTION_NOT_RESOLVABLE", message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = [ex.Message] });
        }
        var remaining = await db.SupplierInvoiceMatchExceptions.CountAsync(x =>
            x.InvoiceId == invoiceId && x.OrganizationId == organizationId && x.BranchId == branch &&
            x.StatusCode == SupplierInvoiceMatchExceptionStatuses.Open && x.Id != exception.Id, ct);
        if (remaining == 0) invoice.CompleteExceptionResolution();
        await AddAuditAsync(http, db, organizationId, actor.Value, "SUPPLIER_INVOICE_MATCH_EXCEPTION_RESOLVED",
            "SupplierInvoiceMatchException", exception.Id);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { invoice = await MapSupplierInvoiceAsync(invoice, db, ct),
            exception = new { exception.Id, exception.Code, exception.StatusCode, exception.ResolvedByIdentityId,
                exception.ResolutionReason, exception.ResolvedAtUtc }, remainingOpenExceptions = remaining });
    }

    private static async Task<IResult> CreateSupplierInvoiceJournalAsync(Guid organizationId, Guid invoiceId,
        CreateSupplierInvoiceJournalRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var key = http.Request.Headers["Idempotency-Key"].FirstOrDefault()?.Trim();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 120)
            return Results.BadRequest(new { code = "IDEMPOTENCY_KEY_REQUIRED" });
        var invoice = await db.SupplierInvoices.SingleOrDefaultAsync(x => x.Id == invoiceId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (invoice is null) return Results.NotFound();
        if (invoice.StatusCode == AccountsPayableStatuses.JournalReady && invoice.JournalEntryId.HasValue)
        {
            var prior = await db.JournalEntries.AsNoTracking().SingleOrDefaultAsync(x =>
                x.Id == invoice.JournalEntryId.Value && x.OrganizationId == organizationId && x.BranchId == branch, ct);
            if (prior is null) return Results.Conflict(new { code = "INVOICE_JOURNAL_LINK_INVALID" });
            if (prior.IdempotencyKey != key) return Results.Conflict(new { code = "INVOICE_JOURNAL_ALREADY_CREATED" });
            var priorLines = await db.JournalLines.AsNoTracking().Where(x => x.JournalEntryId == prior.Id)
                .OrderBy(x => x.LineNumber).Select(x => new { x.Id, x.LineNumber, x.LedgerAccountId,
                    x.DebitAmount, x.CreditAmount, x.Memo }).ToListAsync(ct);
            var invoiceLinesForReplay = await db.SupplierInvoiceLines.AsNoTracking().Where(x =>
                x.InvoiceId == invoice.Id && x.OrganizationId == organizationId && x.BranchId == branch)
                .OrderBy(x => x.LineNumber).ToListAsync(ct);
            var same = request.Lines is not null && request.Lines.Count == invoiceLinesForReplay.Count &&
                request.Lines.Select(x => x.InvoiceLineId).Distinct().Count() == request.Lines.Count &&
                prior.FiscalPeriodId == request.FiscalPeriodId &&
                prior.JournalNumber == request.JournalNumber.Trim().ToUpperInvariant() &&
                prior.JournalDate == request.JournalDate;
            var replayDebits = new Dictionary<Guid, decimal>();
            if (same)
            {
                foreach (var invoiceLine in invoiceLinesForReplay)
                {
                    var mapping = request.Lines!.SingleOrDefault(x => x.InvoiceLineId == invoiceLine.Id);
                    if (mapping is null || (invoiceLine.TaxAmount > 0 && !mapping.TaxLedgerAccountId.HasValue))
                    { same = false; break; }
                    if (invoiceLine.LineSubtotal > 0)
                        replayDebits[mapping.DebitLedgerAccountId] = replayDebits.GetValueOrDefault(mapping.DebitLedgerAccountId) + invoiceLine.LineSubtotal;
                    if (invoiceLine.TaxAmount > 0)
                    {
                        var taxAccount = mapping.TaxLedgerAccountId!.Value;
                        replayDebits[taxAccount] = replayDebits.GetValueOrDefault(taxAccount) + invoiceLine.TaxAmount;
                    }
                }
            }
            if (same && replayDebits.ContainsKey(request.PayableLedgerAccountId)) same = false;
            var expected = replayDebits.OrderBy(x => x.Key)
                .Select(x => (Account: x.Key, Debit: x.Value, Credit: 0m))
                .Append((Account: request.PayableLedgerAccountId, Debit: 0m, Credit: invoice.InvoiceTotal)).ToList();
            same = same && priorLines.Count == expected.Count && priorLines.Zip(expected).All(pair =>
                pair.First.LedgerAccountId == pair.Second.Account &&
                pair.First.DebitAmount == pair.Second.Debit &&
                pair.First.CreditAmount == pair.Second.Credit);
            if (!same) return Results.Conflict(new { code = "IDEMPOTENCY_KEY_REUSED" });
            return Results.Ok(new { id = prior.Id, prior.JournalNumber, prior.JournalDate, prior.StatusCode,
                prior.FiscalPeriodId, Lines = priorLines, invoiceId = invoice.Id });
        }
        if (invoice.StatusCode != AccountsPayableStatuses.Approved)
            return Results.Conflict(new { code = "INVOICE_NOT_APPROVED_FOR_JOURNAL" });
        var currencySetting = await db.AccountingBaseCurrencies.AsNoTracking().SingleOrDefaultAsync(x =>
            x.OrganizationId == organizationId, ct);
        if (currencySetting is null)
            return Results.Conflict(new { code = "ACCOUNTING_BASE_CURRENCY_NOT_CONFIGURED", message = "Configure the organization's base currency before creating accounting journals." });
        if (invoice.CurrencyCode != currencySetting.BaseCurrencyCode)
            return Results.Conflict(new { code = "INVOICE_CURRENCY_REQUIRES_APPROVED_FX", message = "This invoice currency differs from the configured accounting base currency. An approved FX workflow is required before journal handoff." });
        if (request.Lines is null || request.Lines.Count is < 1 or > 200)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = ["Every invoice line requires an explicit accounting mapping."] });
        var invoiceLines = await db.SupplierInvoiceLines.Where(x => x.InvoiceId == invoice.Id &&
            x.OrganizationId == organizationId && x.BranchId == branch).OrderBy(x => x.LineNumber).ToListAsync(ct);
        if (invoiceLines.Count != request.Lines.Count ||
            request.Lines.Select(x => x.InvoiceLineId).Distinct().Count() != request.Lines.Count ||
            invoiceLines.Any(line => request.Lines.All(mapping => mapping.InvoiceLineId != line.Id)))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = ["Provide exactly one mapping for every invoice line."] });
        var period = await db.FiscalPeriods.SingleOrDefaultAsync(x => x.Id == request.FiscalPeriodId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.StatusCode == AccountingStatuses.Open, ct);
        if (period is null || request.JournalDate < period.StartsOn || request.JournalDate > period.EndsOn)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["fiscalPeriodId"] = ["An open branch fiscal period containing the journal date is required."] });
        var accountIds = request.Lines.SelectMany(x => x.TaxLedgerAccountId.HasValue
                ? new[] { x.DebitLedgerAccountId, x.TaxLedgerAccountId.Value }
                : new[] { x.DebitLedgerAccountId })
            .Append(request.PayableLedgerAccountId).Distinct().ToArray();
        if (accountIds.Contains(Guid.Empty))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["accounts"] = ["Every journal account must be selected."] });
        foreach (var line in invoiceLines)
        {
            var mapping = request.Lines.Single(x => x.InvoiceLineId == line.Id);
            if (line.TaxAmount > 0 && !mapping.TaxLedgerAccountId.HasValue)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = ["A tax ledger account is required when a line has a tax amount."] });
        }
        var accounts = await db.LedgerAccounts.Where(x => accountIds.Contains(x.Id) &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.IsActive).ToListAsync(ct);
        if (accounts.Count != accountIds.Length)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["accounts"] = ["Every selected account must be active in the current branch."] });
        var payableAccount = accounts.Single(x => x.Id == request.PayableLedgerAccountId);
        if (payableAccount.AccountTypeCode != AccountingStatuses.Liability ||
            payableAccount.NormalBalanceCode != AccountingStatuses.Credit)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["payableLedgerAccountId"] = ["The accounts payable account must be an active liability with credit normal balance."] });
        foreach (var mapping in request.Lines)
        {
            var debitAccount = accounts.Single(x => x.Id == mapping.DebitLedgerAccountId);
            if (debitAccount.AccountTypeCode is not (AccountingStatuses.Asset or AccountingStatuses.Expense) ||
                debitAccount.NormalBalanceCode != AccountingStatuses.Debit)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = ["Expense/inventory debit accounts must be active asset or expense accounts with debit normal balance."] });
            if (mapping.TaxLedgerAccountId.HasValue)
            {
                var taxAccount = accounts.Single(x => x.Id == mapping.TaxLedgerAccountId.Value);
                if (taxAccount.AccountTypeCode is not (AccountingStatuses.Asset or AccountingStatuses.Expense) ||
                    taxAccount.NormalBalanceCode != AccountingStatuses.Debit)
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = ["Tax debit accounts must be active asset or expense accounts with debit normal balance."] });
            }
        }
        var existingKey = await db.JournalEntries.AsNoTracking().AnyAsync(x => x.OrganizationId == organizationId &&
            x.BranchId == branch && x.CreatedByIdentityId == actor.Value && x.IdempotencyKey == key, ct);
        if (existingKey) return Results.Conflict(new { code = "IDEMPOTENCY_KEY_REUSED" });
        JournalEntry journal;
        try
        {
            journal = new JournalEntry(organizationId, branch, period.Id, request.JournalNumber,
                request.JournalDate, $"Supplier invoice {invoice.InvoiceNumber}", actor.Value, key);
        }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["journal"] = [ex.Message] }); }
        var debitByAccount = new Dictionary<Guid, decimal>();
        foreach (var invoiceLine in invoiceLines)
        {
            var mapping = request.Lines.Single(x => x.InvoiceLineId == invoiceLine.Id);
            if (invoiceLine.LineSubtotal > 0)
                debitByAccount[mapping.DebitLedgerAccountId] = debitByAccount.GetValueOrDefault(mapping.DebitLedgerAccountId) + invoiceLine.LineSubtotal;
            if (invoiceLine.TaxAmount > 0)
            {
                var taxAccount = mapping.TaxLedgerAccountId!.Value;
                debitByAccount[taxAccount] = debitByAccount.GetValueOrDefault(taxAccount) + invoiceLine.TaxAmount;
            }
        }
        if (debitByAccount.ContainsKey(request.PayableLedgerAccountId))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["accounts"] = ["The payable credit account must be different from every debit account."] });
        var journalLines = new List<JournalLine>();
        try
        {
            var lineNumber = 1;
            foreach (var allocation in debitByAccount.OrderBy(x => x.Key))
                journalLines.Add(new JournalLine(organizationId, branch, journal.Id,
                    allocation.Key, lineNumber++, allocation.Value, 0,
                    $"Supplier invoice {invoice.InvoiceNumber} expense/tax allocation"));
            journalLines.Add(new JournalLine(organizationId, branch, journal.Id,
                request.PayableLedgerAccountId, lineNumber, 0, invoice.InvoiceTotal,
                $"Accounts payable · invoice {invoice.InvoiceNumber}"));
        }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["lines"] = [ex.Message] }); }
        var debitTotal = journalLines.Sum(x => x.DebitAmount);
        var creditTotal = journalLines.Sum(x => x.CreditAmount);
        if (debitTotal <= 0 || debitTotal != creditTotal || creditTotal != invoice.InvoiceTotal)
            return Results.Conflict(new { code = "INVOICE_JOURNAL_NOT_BALANCED" });
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.JournalEntries.Add(journal);
        db.JournalLines.AddRange(journalLines);
        try { invoice.MarkJournalReady(journal.Id); }
        catch (InvalidOperationException ex)
        {
            await transaction.RollbackAsync(ct);
            return Results.Conflict(new { code = "INVOICE_JOURNAL_STATE_CONFLICT", message = ex.Message });
        }
        await AddAuditAsync(http, db, organizationId, actor.Value, "SUPPLIER_INVOICE_JOURNAL_DRAFT_CREATED", "JournalEntry", journal.Id);
        await AddAuditAsync(http, db, organizationId, actor.Value, "SUPPLIER_INVOICE_HANDED_TO_ACCOUNTING", "SupplierInvoice", invoice.Id);
        try { await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(ct);
            return Results.Conflict(new { code = "SUPPLIER_INVOICE_CONCURRENT_UPDATE" });
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(ct);
            return Results.Conflict(new { code = "SUPPLIER_INVOICE_JOURNAL_CONFLICT" });
        }
        var resultLines = journalLines.Select(x => new { x.Id, x.LineNumber, x.LedgerAccountId,
            x.DebitAmount, x.CreditAmount, x.Memo }).ToList();
        return Results.Created($"/api/v1/organizations/{organizationId}/accounting/journals/{journal.Id}",
            new { id = journal.Id, journal.JournalNumber, journal.JournalDate, journal.StatusCode,
                journal.FiscalPeriodId, Lines = resultLines, invoiceId = invoice.Id });
    }

    private static async Task<IResult> ApproveSupplierInvoiceAsync(Guid organizationId, Guid invoiceId,
        ApproveSupplierInvoiceRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await ResolveActorAsync(http, db, organizationId, branch, ct);
        if (!actor.HasValue) return Results.Forbid();
        var invoice = await db.SupplierInvoices.SingleOrDefaultAsync(x => x.Id == invoiceId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (invoice is null) return Results.NotFound();
        try { invoice.Approve(actor.Value, request.Reason); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { code = "INVOICE_NOT_APPROVABLE", message = ex.Message }); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = [ex.Message] }); }
        await AddAuditAsync(http, db, organizationId, actor.Value, "SUPPLIER_INVOICE_APPROVED", "SupplierInvoice", invoice.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Results.Conflict(new { code = "SUPPLIER_INVOICE_CONCURRENT_UPDATE" }); }
        return Results.Ok(await MapSupplierInvoiceAsync(invoice, db, ct));
    }


}
