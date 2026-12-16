using VitaCore.Domain.Common;

namespace VitaCore.Domain.Clinical;

public sealed class ClinicalDepartment : Entity
{
    private ClinicalDepartment() { }

    public ClinicalDepartment(Guid organizationId, Guid branchId, Guid createdByIdentityId,
        string departmentCode, string displayName)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || createdByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch and creator are required.");
        OrganizationId = organizationId;
        BranchId = branchId;
        CreatedByIdentityId = createdByIdentityId;
        DepartmentCode = RequiredCode(departmentCode);
        DisplayName = Required(displayName, 120, nameof(displayName));
        IsActive = true;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid CreatedByIdentityId { get; private set; }
    public string DepartmentCode { get; private set; } = string.Empty;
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

    public void Activate(DateTimeOffset? now = null)
    {
        if (IsActive) return;
        IsActive = true;
        MarkUpdated(now);
    }

    private static string RequiredCode(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > 40)
            throw new ArgumentException("Department code is required and must not exceed 40 characters.");
        return value.Trim().ToUpperInvariant();
    }

    private static string Required(string value, int max, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max)
            throw new ArgumentException($"A value up to {max} characters is required.", name);
        return value.Trim();
    }
}

public sealed class ClinicalDepartmentMembership : Entity
{
    private ClinicalDepartmentMembership() { }

    public ClinicalDepartmentMembership(Guid organizationId, Guid branchId, Guid departmentId,
        Guid externalIdentityId, Guid grantedByIdentityId)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || departmentId == Guid.Empty ||
            externalIdentityId == Guid.Empty || grantedByIdentityId == Guid.Empty)
            throw new ArgumentException("Department, branch, member and grantor are required.");
        OrganizationId = organizationId;
        BranchId = branchId;
        DepartmentId = departmentId;
        ExternalIdentityId = externalIdentityId;
        GrantedByIdentityId = grantedByIdentityId;
        IsActive = true;
        GrantedAtUtc = DateTimeOffset.UtcNow;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid DepartmentId { get; private set; }
    public Guid ExternalIdentityId { get; private set; }
    public Guid GrantedByIdentityId { get; private set; }
    public Guid? RevokedByIdentityId { get; private set; }
    public bool IsActive { get; private set; }
    public DateTimeOffset GrantedAtUtc { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }

    public void Revoke(Guid actorIdentityId, DateTimeOffset? now = null)
    {
        if (actorIdentityId == Guid.Empty) throw new ArgumentException("Revoking identity is required.");
        if (!IsActive) throw new InvalidOperationException("Department membership is already inactive.");
        IsActive = false;
        RevokedByIdentityId = actorIdentityId;
        RevokedAtUtc = now ?? DateTimeOffset.UtcNow;
        MarkUpdated(RevokedAtUtc);
    }

    public void Reactivate(Guid actorIdentityId, DateTimeOffset? now = null)
    {
        if (actorIdentityId == Guid.Empty) throw new ArgumentException("Granting identity is required.");
        if (IsActive) throw new InvalidOperationException("Department membership is already active.");
        IsActive = true;
        GrantedByIdentityId = actorIdentityId;
        GrantedAtUtc = now ?? DateTimeOffset.UtcNow;
        RevokedByIdentityId = null;
        RevokedAtUtc = null;
        MarkUpdated(GrantedAtUtc);
    }
}
