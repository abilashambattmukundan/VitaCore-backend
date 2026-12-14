using VitaCore.Domain.Common;

namespace VitaCore.Domain.Patients;

public sealed class Patient : Entity
{
    private Patient() { }

    public Patient(Guid organizationId, Guid branchId, string medicalRecordNumber,
        string givenName, string familyName, DateOnly dateOfBirth,
        string? preferredName, string? phone, string? email)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty)
            throw new ArgumentException("Organization and branch are required.");
        if (string.IsNullOrWhiteSpace(medicalRecordNumber))
            throw new ArgumentException("Medical record number is required.", nameof(medicalRecordNumber));
        if (string.IsNullOrWhiteSpace(givenName) || string.IsNullOrWhiteSpace(familyName))
            throw new ArgumentException("Patient name is required.");
        if (dateOfBirth > DateOnly.FromDateTime(DateTime.UtcNow))
            throw new ArgumentException("Date of birth cannot be in the future.", nameof(dateOfBirth));

        OrganizationId = organizationId;
        BranchId = branchId;
        MedicalRecordNumber = medicalRecordNumber.Trim().ToUpperInvariant();
        GivenName = givenName.Trim();
        FamilyName = familyName.Trim();
        DateOfBirth = dateOfBirth;
        PreferredName = Normalize(preferredName);
        Phone = Normalize(phone);
        Email = Normalize(email);
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public string MedicalRecordNumber { get; private set; } = string.Empty;
    public string GivenName { get; private set; } = string.Empty;
    public string FamilyName { get; private set; } = string.Empty;
    public DateOnly DateOfBirth { get; private set; }
    public string? PreferredName { get; private set; }
    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public bool IsActive { get; private set; } = true;

    public void Deactivate() { IsActive = false; MarkUpdated(); }
    public void Activate() { IsActive = true; MarkUpdated(); }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
