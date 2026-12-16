using VitaCore.Domain.Common;

namespace VitaCore.Domain.Admissions;

public sealed class HospitalWard : Entity
{
    private HospitalWard() { }

    public HospitalWard(Guid organizationId, Guid branchId, Guid createdByIdentityId,
        string wardCode, string displayName)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || createdByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch and creator are required.");
        OrganizationId = organizationId;
        BranchId = branchId;
        CreatedByIdentityId = createdByIdentityId;
        WardCode = Required(wardCode, 40, nameof(wardCode)).ToUpperInvariant();
        DisplayName = Required(displayName, 120, nameof(displayName));
        IsActive = true;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid CreatedByIdentityId { get; private set; }
    public string WardCode { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }

    public void Rename(string displayName, DateTimeOffset? now = null)
    {
        DisplayName = Required(displayName, 120, nameof(displayName));
        MarkUpdated(now);
    }

    public void Deactivate(DateTimeOffset? now = null)
    {
        if (!IsActive) return;
        IsActive = false;
        MarkUpdated(now);
    }

    private static string Required(string value, int max, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max)
            throw new ArgumentException($"A value up to {max} characters is required.", name);
        return value.Trim();
    }
}
