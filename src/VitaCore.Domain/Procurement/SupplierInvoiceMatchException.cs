using VitaCore.Domain.Common;

namespace VitaCore.Domain.Procurement;

public static class SupplierInvoiceMatchExceptionStatuses
{
    public const string Open = "OPEN";
    public const string Resolved = "RESOLVED";
    public const string Superseded = "SUPERSEDED";
}

public sealed class SupplierInvoiceMatchException : Entity
{
    private SupplierInvoiceMatchException() { }

    public SupplierInvoiceMatchException(Guid organizationId, Guid branchId, Guid invoiceId,
        Guid? invoiceLineId, string code, string message)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || invoiceId == Guid.Empty)
            throw new ArgumentException("Organization, branch and invoice are required.");
        OrganizationId = organizationId;
        BranchId = branchId;
        InvoiceId = invoiceId;
        InvoiceLineId = invoiceLineId;
        Code = Required(code, 64, nameof(code)).ToUpperInvariant();
        Message = Required(message, 1000, nameof(message));
        StatusCode = SupplierInvoiceMatchExceptionStatuses.Open;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid InvoiceId { get; private set; }
    public Guid? InvoiceLineId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Message { get; private set; } = string.Empty;
    public string StatusCode { get; private set; } = SupplierInvoiceMatchExceptionStatuses.Open;
    public Guid? ResolvedByIdentityId { get; private set; }
    public string? ResolutionReason { get; private set; }
    public DateTimeOffset? ResolvedAtUtc { get; private set; }

    public void Resolve(Guid actorId, string reason, DateTimeOffset? now = null)
    {
        if (StatusCode != SupplierInvoiceMatchExceptionStatuses.Open)
            throw new InvalidOperationException("Only open match exceptions can be resolved.");
        if (Code == "RECEIPT_QUANTITY_EXCEEDED")
            throw new InvalidOperationException("Receipt quantity exceptions cannot be overridden. Correct the accepted goods receipt or invoice quantity and run matching again.");
        if (actorId == Guid.Empty) throw new ArgumentException("A resolving identity is required.", nameof(actorId));
        ResolutionReason = Required(reason, 1000, nameof(reason));
        ResolvedByIdentityId = actorId;
        ResolvedAtUtc = now ?? DateTimeOffset.UtcNow;
        StatusCode = SupplierInvoiceMatchExceptionStatuses.Resolved;
        MarkUpdated(ResolvedAtUtc);
    }

    public void Supersede()
    {
        if (StatusCode != SupplierInvoiceMatchExceptionStatuses.Open) return;
        StatusCode = SupplierInvoiceMatchExceptionStatuses.Superseded;
        MarkUpdated();
    }

    private static string Required(string value, int max, string name) =>
        string.IsNullOrWhiteSpace(value) || value.Trim().Length > max
            ? throw new ArgumentException($"A value up to {max} characters is required.", name)
            : value.Trim();
}
