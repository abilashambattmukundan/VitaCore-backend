using VitaCore.Domain.Common;

namespace VitaCore.Domain.Procurement;

public static class ProcurementStatuses
{
    public const string Active = "ACTIVE";
    public const string UnderReview = "UNDER_REVIEW";
    public const string Blocked = "BLOCKED";
    public const string Draft = "DRAFT";
    public const string Submitted = "SUBMITTED";
    public const string Approved = "APPROVED";
    public const string Rejected = "REJECTED";
    public const string Ordered = "ORDERED";
    public const string PartiallyReceived = "PARTIALLY_RECEIVED";
    public const string Received = "RECEIVED";
    public const string Issued = "ISSUED";
    public const string Cancelled = "CANCELLED";
}

public sealed class ProcurementVendor : Entity
{
    private ProcurementVendor() { }
    public ProcurementVendor(Guid organizationId, Guid branchId, string vendorCode, string legalName,
        string categoryCode, string? contactName, string? email, string? phone, Guid createdByIdentityId)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || createdByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch and actor are required.");
        OrganizationId = organizationId; BranchId = branchId;
        VendorCode = Required(vendorCode, 32, nameof(vendorCode)).ToUpperInvariant();
        LegalName = Required(legalName, 200, nameof(legalName));
        CategoryCode = Required(categoryCode, 40, nameof(categoryCode)).ToUpperInvariant();
        ContactName = Optional(contactName, 120, nameof(contactName));
        Email = Optional(email, 254, nameof(email));
        Phone = Optional(phone, 32, nameof(phone));
        CreatedByIdentityId = createdByIdentityId;
        StatusCode = ProcurementStatuses.UnderReview;
    }
    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public string VendorCode { get; private set; } = string.Empty;
    public string LegalName { get; private set; } = string.Empty;
    public string CategoryCode { get; private set; } = string.Empty;
    public string? ContactName { get; private set; }
    public string? Email { get; private set; }
    public string? Phone { get; private set; }
    public string StatusCode { get; private set; } = ProcurementStatuses.UnderReview;
    public Guid CreatedByIdentityId { get; private set; }
    public Guid? ReviewedByIdentityId { get; private set; }
    public string? ReviewReason { get; private set; }
    public DateTimeOffset? ReviewedAtUtc { get; private set; }
    public int Version { get; private set; } = 1;

    public void Review(bool approve, Guid reviewerId, string reason, DateTimeOffset? now = null)
    {
        if (StatusCode != ProcurementStatuses.UnderReview) throw new InvalidOperationException("Only vendors under review can be reviewed.");
        if (reviewerId == Guid.Empty || reviewerId == CreatedByIdentityId) throw new InvalidOperationException("Vendor review requires a separate authorized reviewer.");
        ReviewReason = Required(reason, 1000, nameof(reason));
        ReviewedByIdentityId = reviewerId; ReviewedAtUtc = now ?? DateTimeOffset.UtcNow;
        StatusCode = approve ? ProcurementStatuses.Active : ProcurementStatuses.Blocked;
        Version++;
        MarkUpdated(ReviewedAtUtc);
    }

    private static string Required(string value, int max, string name) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().Length > max
            ? throw new ArgumentException($"A value up to {max} characters is required.", name) : value.Trim();
    private static string? Optional(string? value, int max, string name) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().Length > max
            ? throw new ArgumentException($"A value up to {max} characters is allowed.", name) : value.Trim();
}

public sealed class PurchaseRequisition : Entity
{
    private PurchaseRequisition() { }
    public PurchaseRequisition(Guid organizationId, Guid branchId, string requisitionNumber,
        string departmentCode, string purpose, DateOnly requiredBy, Guid requestedByIdentityId,
        Guid createdByIdentityId, string idempotencyKey, decimal estimatedTotal)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || requestedByIdentityId == Guid.Empty || createdByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch, requester and actor are required.");
        OrganizationId = organizationId; BranchId = branchId;
        RequisitionNumber = Required(requisitionNumber, 48, nameof(requisitionNumber)).ToUpperInvariant();
        DepartmentCode = Required(departmentCode, 32, nameof(departmentCode)).ToUpperInvariant();
        Purpose = Required(purpose, 1000, nameof(purpose));
        RequiredBy = requiredBy; RequestedByIdentityId = requestedByIdentityId;
        CreatedByIdentityId = createdByIdentityId;
        IdempotencyKey = Required(idempotencyKey, 120, nameof(idempotencyKey));
        if (estimatedTotal <= 0 || decimal.Round(estimatedTotal, 2) != estimatedTotal)
            throw new ArgumentException("Estimated total must be positive and use at most two decimal places.", nameof(estimatedTotal));
        EstimatedTotal = estimatedTotal;
        StatusCode = ProcurementStatuses.Draft; Version = 1;
    }
    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public string RequisitionNumber { get; private set; } = string.Empty;
    public string DepartmentCode { get; private set; } = string.Empty;
    public string Purpose { get; private set; } = string.Empty;
    public DateOnly RequiredBy { get; private set; }
    public Guid RequestedByIdentityId { get; private set; }
    public Guid CreatedByIdentityId { get; private set; }
    public string IdempotencyKey { get; private set; } = string.Empty;
    public decimal EstimatedTotal { get; private set; }
    public string StatusCode { get; private set; } = ProcurementStatuses.Draft;
    public Guid? ReviewedByIdentityId { get; private set; }
    public string? ReviewReason { get; private set; }
    public DateTimeOffset? ReviewedAtUtc { get; private set; }
    public int Version { get; private set; }

    public void Submit()
    {
        if (StatusCode != ProcurementStatuses.Draft) throw new InvalidOperationException("Only draft requisitions can be submitted.");
        StatusCode = ProcurementStatuses.Submitted; Version++; MarkUpdated();
    }
    public void Review(bool approve, Guid reviewerId, string reason, DateTimeOffset? now = null)
    {
        if (StatusCode != ProcurementStatuses.Submitted) throw new InvalidOperationException("Only submitted requisitions can be reviewed.");
        if (reviewerId == Guid.Empty || reviewerId == RequestedByIdentityId) throw new InvalidOperationException("A requisition cannot be approved by its requester.");
        ReviewReason = Required(reason, 1000, nameof(reason));
        ReviewedByIdentityId = reviewerId; ReviewedAtUtc = now ?? DateTimeOffset.UtcNow;
        StatusCode = approve ? ProcurementStatuses.Approved : ProcurementStatuses.Rejected;
        Version++; MarkUpdated(ReviewedAtUtc);
    }
    public void MarkOrdered()
    {
        if (StatusCode != ProcurementStatuses.Approved) throw new InvalidOperationException("Only approved requisitions can become ordered.");
        StatusCode = ProcurementStatuses.Ordered; Version++; MarkUpdated();
    }
    public void UpdateReceiptStatus(bool fullyReceived)
    {
        if (StatusCode is not (ProcurementStatuses.Ordered or ProcurementStatuses.PartiallyReceived))
            throw new InvalidOperationException("Only ordered requisitions can receive goods.");
        StatusCode = fullyReceived ? ProcurementStatuses.Received : ProcurementStatuses.PartiallyReceived;
        Version++; MarkUpdated();
    }
    private static string Required(string value, int max, string name) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().Length > max
            ? throw new ArgumentException($"A value up to {max} characters is required.", name) : value.Trim();
}

public sealed class PurchaseRequisitionLine : Entity
{
    private PurchaseRequisitionLine() { }
    public PurchaseRequisitionLine(Guid organizationId, Guid branchId, Guid requisitionId,
        int lineNumber, string itemDescription, decimal quantity, string unitCode, decimal estimatedUnitPrice)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || requisitionId == Guid.Empty)
            throw new ArgumentException("Organization, branch and requisition are required.");
        if (lineNumber < 1 || quantity <= 0 || estimatedUnitPrice < 0 ||
            decimal.Round(quantity, 3) != quantity || decimal.Round(estimatedUnitPrice, 2) != estimatedUnitPrice)
            throw new ArgumentException("Line number, quantity and estimated unit price are invalid.");
        OrganizationId = organizationId; BranchId = branchId; RequisitionId = requisitionId;
        LineNumber = lineNumber; ItemDescription = Required(itemDescription, 240, nameof(itemDescription));
        Quantity = quantity; UnitCode = Required(unitCode, 24, nameof(unitCode)).ToUpperInvariant();
        EstimatedUnitPrice = estimatedUnitPrice;
    }
    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid RequisitionId { get; private set; }
    public int LineNumber { get; private set; }
    public string ItemDescription { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public string UnitCode { get; private set; } = string.Empty;
    public decimal EstimatedUnitPrice { get; private set; }
    private static string Required(string value, int max, string name) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().Length > max
            ? throw new ArgumentException($"A value up to {max} characters is required.", name) : value.Trim();
}

public sealed class PurchaseOrder : Entity
{
    private PurchaseOrder() { }
    public PurchaseOrder(Guid organizationId, Guid branchId, Guid requisitionId, Guid vendorId,
        string purchaseOrderNumber, DateOnly expectedDeliveryDate, Guid createdByIdentityId,
        string idempotencyKey)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || requisitionId == Guid.Empty ||
            vendorId == Guid.Empty || createdByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch, requisition, vendor and actor are required.");
        OrganizationId = organizationId; BranchId = branchId; RequisitionId = requisitionId; VendorId = vendorId;
        PurchaseOrderNumber = Required(purchaseOrderNumber, 48, nameof(purchaseOrderNumber)).ToUpperInvariant();
        ExpectedDeliveryDate = expectedDeliveryDate; CreatedByIdentityId = createdByIdentityId;
        IdempotencyKey = Required(idempotencyKey, 120, nameof(idempotencyKey));
        StatusCode = ProcurementStatuses.Draft; Version = 1;
    }
    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid RequisitionId { get; private set; }
    public Guid VendorId { get; private set; }
    public string PurchaseOrderNumber { get; private set; } = string.Empty;
    public DateOnly ExpectedDeliveryDate { get; private set; }
    public Guid CreatedByIdentityId { get; private set; }
    public string IdempotencyKey { get; private set; } = string.Empty;
    public string StatusCode { get; private set; } = ProcurementStatuses.Draft;
    public Guid? IssuedByIdentityId { get; private set; }
    public DateTimeOffset? IssuedAtUtc { get; private set; }
    public int Version { get; private set; }
    public void Issue(Guid actorId, DateTimeOffset? now = null)
    {
        if (StatusCode != ProcurementStatuses.Draft) throw new InvalidOperationException("Only draft purchase orders can be issued.");
        if (actorId == Guid.Empty) throw new ArgumentException("Issuing actor is required.");
        if (actorId == CreatedByIdentityId)
            throw new InvalidOperationException("Purchase order issue requires a separate authorized identity.");
        IssuedByIdentityId = actorId; IssuedAtUtc = now ?? DateTimeOffset.UtcNow;
        StatusCode = ProcurementStatuses.Issued; Version++; MarkUpdated(IssuedAtUtc);
    }
    public void UpdateReceiptStatus(bool fullyReceived)
    {
        if (StatusCode is not (ProcurementStatuses.Issued or ProcurementStatuses.PartiallyReceived))
            throw new InvalidOperationException("Only issued purchase orders can receive goods.");
        StatusCode = fullyReceived ? ProcurementStatuses.Received : ProcurementStatuses.PartiallyReceived;
        Version++; MarkUpdated();
    }
    private static string Required(string value, int max, string name) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().Length > max
            ? throw new ArgumentException($"A value up to {max} characters is required.", name) : value.Trim();
}

public sealed class PurchaseOrderLine : Entity
{
    private PurchaseOrderLine() { }
    public PurchaseOrderLine(Guid organizationId, Guid branchId, Guid purchaseOrderId,
        Guid requisitionLineId, int lineNumber, string itemDescription, decimal orderedQuantity,
        string unitCode, decimal unitPrice)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || purchaseOrderId == Guid.Empty || requisitionLineId == Guid.Empty)
            throw new ArgumentException("Organization, branch, purchase order and requisition line are required.");
        if (lineNumber < 1 || orderedQuantity <= 0 || unitPrice < 0 ||
            decimal.Round(orderedQuantity, 3) != orderedQuantity || decimal.Round(unitPrice, 2) != unitPrice)
            throw new ArgumentException("Purchase order quantity and unit price are invalid.");
        OrganizationId = organizationId; BranchId = branchId; PurchaseOrderId = purchaseOrderId;
        RequisitionLineId = requisitionLineId; LineNumber = lineNumber;
        ItemDescription = Required(itemDescription, 240, nameof(itemDescription));
        OrderedQuantity = orderedQuantity; UnitCode = Required(unitCode, 24, nameof(unitCode)).ToUpperInvariant();
        UnitPrice = unitPrice;
    }
    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid PurchaseOrderId { get; private set; }
    public Guid RequisitionLineId { get; private set; }
    public int LineNumber { get; private set; }
    public string ItemDescription { get; private set; } = string.Empty;
    public decimal OrderedQuantity { get; private set; }
    public decimal ReceivedQuantity { get; private set; }
    public string UnitCode { get; private set; } = string.Empty;
    public decimal UnitPrice { get; private set; }
    public decimal RemainingQuantity => OrderedQuantity - ReceivedQuantity;
    public void RecordReceived(decimal quantity)
    {
        if (quantity <= 0 || decimal.Round(quantity, 3) != quantity || quantity > RemainingQuantity)
            throw new ArgumentException("Received quantity must be positive and cannot exceed the remaining ordered quantity.");
        ReceivedQuantity += quantity; MarkUpdated();
    }
    private static string Required(string value, int max, string name) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().Length > max
            ? throw new ArgumentException($"A value up to {max} characters is required.", name) : value.Trim();
}

public sealed class GoodsReceipt : Entity
{
    private GoodsReceipt() { }
    public GoodsReceipt(Guid organizationId, Guid branchId, Guid purchaseOrderId,
        string receiptNumber, Guid receivedByIdentityId, DateOnly receivedOn, string idempotencyKey)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || purchaseOrderId == Guid.Empty || receivedByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch, purchase order and receiving actor are required.");
        OrganizationId = organizationId; BranchId = branchId; PurchaseOrderId = purchaseOrderId;
        ReceiptNumber = Required(receiptNumber, 48, nameof(receiptNumber)).ToUpperInvariant();
        ReceivedByIdentityId = receivedByIdentityId; ReceivedOn = receivedOn;
        IdempotencyKey = Required(idempotencyKey, 120, nameof(idempotencyKey));
        ReceivedAtUtc = DateTimeOffset.UtcNow;
    }
    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid PurchaseOrderId { get; private set; }
    public string ReceiptNumber { get; private set; } = string.Empty;
    public Guid ReceivedByIdentityId { get; private set; }
    public DateOnly ReceivedOn { get; private set; }
    public DateTimeOffset ReceivedAtUtc { get; private set; }
    public string IdempotencyKey { get; private set; } = string.Empty;
    private static string Required(string value, int max, string name) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().Length > max
            ? throw new ArgumentException($"A value up to {max} characters is required.", name) : value.Trim();
}

public sealed class GoodsReceiptLine : Entity
{
    private GoodsReceiptLine() { }
    public GoodsReceiptLine(Guid organizationId, Guid branchId, Guid goodsReceiptId,
        Guid purchaseOrderLineId, decimal receivedQuantity)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || goodsReceiptId == Guid.Empty || purchaseOrderLineId == Guid.Empty)
            throw new ArgumentException("Organization, branch, receipt and purchase order line are required.");
        if (receivedQuantity <= 0 || decimal.Round(receivedQuantity, 3) != receivedQuantity)
            throw new ArgumentException("Received quantity must be positive and use at most three decimal places.");
        OrganizationId = organizationId; BranchId = branchId; GoodsReceiptId = goodsReceiptId;
        PurchaseOrderLineId = purchaseOrderLineId; ReceivedQuantity = receivedQuantity;
    }
    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid GoodsReceiptId { get; private set; }
    public Guid PurchaseOrderLineId { get; private set; }
    public decimal ReceivedQuantity { get; private set; }
}
