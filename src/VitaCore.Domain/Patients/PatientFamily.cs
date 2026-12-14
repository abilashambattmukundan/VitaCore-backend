using VitaCore.Domain.Common;

namespace VitaCore.Domain.Patients;

public sealed class PatientFamily : Entity
{
    private PatientFamily() { }
    public PatientFamily(Guid organizationId, string familyNumber, string displayName)
    {
        if (organizationId == Guid.Empty) throw new ArgumentException("Organization is required.");
        if (string.IsNullOrWhiteSpace(familyNumber) || string.IsNullOrWhiteSpace(displayName))
            throw new ArgumentException("Family number and display name are required.");
        OrganizationId = organizationId;
        FamilyNumber = familyNumber.Trim().ToUpperInvariant();
        DisplayName = displayName.Trim();
    }
    public Guid OrganizationId { get; private set; }
    public string FamilyNumber { get; private set; } = string.Empty;
    public string DisplayName { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    public void Deactivate() { IsActive = false; MarkUpdated(); }
}
