using VitaCore.Domain.Procurement;
using Xunit;

namespace VitaCore.Tests;

public sealed class ProcurementTests
{
    [Fact]
    public void Vendor_must_be_reviewed_by_a_different_identity_before_purchase_order_use()
    {
        var creator = Guid.NewGuid();
        var vendor = new ProcurementVendor(Guid.NewGuid(), Guid.NewGuid(), "SUP-01",
            "Medical Supplies Ltd", "MEDICAL", "Contact", "vendor@example.test", null, creator);
        Assert.Equal(ProcurementStatuses.UnderReview, vendor.StatusCode);
        Assert.Throws<InvalidOperationException>(() => vendor.Review(true, creator, "Self review."));
        vendor.Review(true, Guid.NewGuid(), "Supplier due diligence completed.");
        Assert.Equal(ProcurementStatuses.Active, vendor.StatusCode);
    }

    [Fact]
    public void Requisition_requires_submission_and_separate_reviewer()
    {
        var requester = Guid.NewGuid();
        var req = new PurchaseRequisition(Guid.NewGuid(), Guid.NewGuid(), "REQ-01",
            "PHARMACY", "Replenish emergency medicines", new DateOnly(2026, 12, 20),
            requester, requester, "req-key", 100m);
        Assert.Throws<InvalidOperationException>(() => req.Review(true, Guid.NewGuid(), "Premature approval."));
        req.Submit();
        Assert.Throws<InvalidOperationException>(() => req.Review(true, requester, "Self approval."));
        req.Review(true, Guid.NewGuid(), "Budget and clinical need verified.");
        Assert.Equal(ProcurementStatuses.Approved, req.StatusCode);
        req.MarkOrdered();
        req.UpdateReceiptStatus(false);
        Assert.Equal(ProcurementStatuses.PartiallyReceived, req.StatusCode);
        req.UpdateReceiptStatus(true);
        Assert.Equal(ProcurementStatuses.Received, req.StatusCode);
    }

    [Fact]
    public void Purchase_order_receipts_cannot_exceed_ordered_quantity()
    {
        var line = new PurchaseOrderLine(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), 1, "Sterile dressing pack", 10m, "PACK", 25m);
        line.RecordReceived(4m);
        Assert.Equal(6m, line.RemainingQuantity);
        Assert.Throws<ArgumentException>(() => line.RecordReceived(7m));
        line.RecordReceived(6m);
        Assert.Equal(0m, line.RemainingQuantity);
        Assert.Throws<ArgumentException>(() => line.RecordReceived(0.001m));
    }

    [Fact]
    public void Purchase_order_must_be_issued_by_a_separate_identity_before_receipt()
    {
        var creator = Guid.NewGuid();
        var order = new PurchaseOrder(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), "PO-01", new DateOnly(2026, 12, 30), creator, "po-key", "INR");
        Assert.Equal("INR", order.CurrencyCode);
        Assert.Throws<InvalidOperationException>(() => order.UpdateReceiptStatus(false));
        Assert.Throws<InvalidOperationException>(() => order.Issue(creator));
        order.Issue(Guid.NewGuid());
        order.UpdateReceiptStatus(false);
        Assert.Equal(ProcurementStatuses.PartiallyReceived, order.StatusCode);
        order.UpdateReceiptStatus(true);
        Assert.Equal(ProcurementStatuses.Received, order.StatusCode);
    }

    [Fact]
    public void Supplier_invoice_requires_complete_match_and_distinct_approval()
    {
        var creator = Guid.NewGuid();
        var matcher = Guid.NewGuid();
        var approver = Guid.NewGuid();
        var invoice = new SupplierInvoice(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), "INV-2026-001", new DateOnly(2026, 12, 15), new DateOnly(2027, 1, 14),
            "INR", creator, "invoice-key");
        invoice.SetTotals(100m, 18m);
        Assert.Throws<InvalidOperationException>(() => invoice.MarkMatched(creator, hasUnresolvedExceptions: false));
        Assert.Throws<InvalidOperationException>(() => invoice.Approve(approver, "Premature approval."));
        invoice.MarkMatched(matcher, hasUnresolvedExceptions: true);
        Assert.Equal(AccountsPayableStatuses.Exception, invoice.StatusCode);
        Assert.Throws<InvalidOperationException>(() => invoice.Approve(approver, "Exceptions remain."));
        invoice.SetTotals(95m, 18m);
        Assert.Equal(AccountsPayableStatuses.Draft, invoice.StatusCode);
        invoice.MarkMatched(matcher, hasUnresolvedExceptions: false);
        Assert.Throws<InvalidOperationException>(() => invoice.Approve(creator, "Creator cannot approve."));
        Assert.Throws<InvalidOperationException>(() => invoice.Approve(matcher, "Matcher cannot approve."));
        invoice.Approve(approver, "Three-way match independently reviewed.");
        Assert.Equal(AccountsPayableStatuses.Approved, invoice.StatusCode);
        var journalId = Guid.NewGuid();
        invoice.MarkJournalReady(journalId);
        Assert.Equal(AccountsPayableStatuses.JournalReady, invoice.StatusCode);
        Assert.Equal(journalId, invoice.JournalEntryId);
        Assert.Throws<InvalidOperationException>(() => invoice.MarkJournalReady(Guid.NewGuid()));
    }

    [Fact]
    public void Supplier_invoice_line_enforces_precision_and_calculates_subtotal()
    {
        var line = new SupplierInvoiceLine(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), 1, "Sterile dressing pack", 2.5m, "PACK", 10m, 3.60m);
        Assert.Equal(25m, line.LineSubtotal);
        Assert.Throws<ArgumentException>(() => new SupplierInvoiceLine(Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), 1, "Invalid", 0m, "PACK", 10m, 0m));
    }

}
