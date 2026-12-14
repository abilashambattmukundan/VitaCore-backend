using VitaCore.Domain.Common;

namespace VitaCore.Domain.Clinical;

/// <summary>
/// Append-only operational acknowledgement that a department member has received
/// the current final result. It does not replace clinician interpretation or sign-off.
/// </summary>
public sealed class ClinicalOrderResultAcknowledgement : Entity
{
    private ClinicalOrderResultAcknowledgement() { }

    public ClinicalOrderResultAcknowledgement(
        Guid organizationId,
        Guid branchId,
        Guid orderId,
        Guid resultId,
        Guid acknowledgedByIdentityId,
        string? note,
        DateTimeOffset? acknowledgedAtUtc = null)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || orderId == Guid.Empty ||
            resultId == Guid.Empty || acknowledgedByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch, order, result and acknowledging identity are required.");
        if (note?.Trim().Length > 1000)
            throw new ArgumentException("Acknowledgement note must not exceed 1000 characters.", nameof(note));

        OrganizationId = organizationId;
        BranchId = branchId;
        OrderId = orderId;
        ResultId = resultId;
        AcknowledgedByIdentityId = acknowledgedByIdentityId;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        AcknowledgedAtUtc = acknowledgedAtUtc ?? DateTimeOffset.UtcNow;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid ResultId { get; private set; }
    public Guid AcknowledgedByIdentityId { get; private set; }
    public string? Note { get; private set; }
    public DateTimeOffset AcknowledgedAtUtc { get; private set; }
}
