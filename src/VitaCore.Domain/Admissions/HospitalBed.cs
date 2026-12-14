using VitaCore.Domain.Common;

namespace VitaCore.Domain.Admissions;

public static class HospitalBedStatuses
{
    public const string Available = "AVAILABLE";
    public const string Occupied = "OCCUPIED";
    public const string Cleaning = "CLEANING";
    public const string Maintenance = "MAINTENANCE";
    public const string Reserved = "RESERVED";

    public static bool IsValid(string value) =>
        value is Available or Occupied or Cleaning or Maintenance or Reserved;
}

public sealed class HospitalBed : Entity
{
    private HospitalBed() { }

    public HospitalBed(Guid organizationId, Guid branchId, Guid wardId, Guid createdByIdentityId,
        string bedCode, string roomNumber, string bedTypeCode)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || wardId == Guid.Empty ||
            createdByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch, ward and creator are required.");
        OrganizationId = organizationId;
        BranchId = branchId;
        WardId = wardId;
        CreatedByIdentityId = createdByIdentityId;
        BedCode = Required(bedCode, 48, nameof(bedCode)).ToUpperInvariant();
        RoomNumber = Required(roomNumber, 32, nameof(roomNumber));
        BedTypeCode = Required(bedTypeCode, 32, nameof(bedTypeCode)).ToUpperInvariant();
        StatusCode = HospitalBedStatuses.Available;
        Version = 1;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid WardId { get; private set; }
    public Guid CreatedByIdentityId { get; private set; }
    public string BedCode { get; private set; } = string.Empty;
    public string RoomNumber { get; private set; } = string.Empty;
    public string BedTypeCode { get; private set; } = string.Empty;
    public string StatusCode { get; private set; } = HospitalBedStatuses.Available;
    public int Version { get; private set; }

    public void Occupy(DateTimeOffset? now = null)
    {
        RequireStatus(HospitalBedStatuses.Available);
        ChangeStatus(HospitalBedStatuses.Occupied, now);
    }

    public void BeginCleaning(DateTimeOffset? now = null)
    {
        RequireStatus(HospitalBedStatuses.Occupied);
        ChangeStatus(HospitalBedStatuses.Cleaning, now);
    }

    public void MarkClean(DateTimeOffset? now = null)
    {
        RequireStatus(HospitalBedStatuses.Cleaning);
        ChangeStatus(HospitalBedStatuses.Available, now);
    }

    public void SetUnavailable(string statusCode, DateTimeOffset? now = null)
    {
        if (statusCode is not (HospitalBedStatuses.Maintenance or HospitalBedStatuses.Reserved))
            throw new ArgumentException("Only maintenance or reserved status can be set manually.", nameof(statusCode));
        RequireStatus(HospitalBedStatuses.Available);
        ChangeStatus(statusCode, now);
    }

    public void ReturnToAvailable(DateTimeOffset? now = null)
    {
        if (StatusCode is not (HospitalBedStatuses.Maintenance or HospitalBedStatuses.Reserved))
            throw new InvalidOperationException("Only a maintenance or reserved bed can return directly to available.");
        ChangeStatus(HospitalBedStatuses.Available, now);
    }

    private void RequireStatus(string expected)
    {
        if (StatusCode != expected)
            throw new InvalidOperationException($"Bed must be {expected} before this transition.");
    }

    private void ChangeStatus(string statusCode, DateTimeOffset? now)
    {
        if (!HospitalBedStatuses.IsValid(statusCode)) throw new ArgumentException("Invalid bed status.", nameof(statusCode));
        StatusCode = statusCode;
        Version++;
        MarkUpdated(now);
    }

    private static string Required(string value, int max, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > max)
            throw new ArgumentException($"A value up to {max} characters is required.", name);
        return value.Trim();
    }
}
