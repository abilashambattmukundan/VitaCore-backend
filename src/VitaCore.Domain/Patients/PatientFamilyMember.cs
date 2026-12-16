using VitaCore.Domain.Common;

namespace VitaCore.Domain.Patients;

public sealed class PatientFamilyMember : Entity
{
    private PatientFamilyMember() { }
    public PatientFamilyMember(Guid organizationId, Guid familyId, Guid patientId, string relationshipCode, bool isPrimaryContact)
    {
        if (organizationId == Guid.Empty || familyId == Guid.Empty || patientId == Guid.Empty)
            throw new ArgumentException("Organization, family and patient are required.");
        if (string.IsNullOrWhiteSpace(relationshipCode)) throw new ArgumentException("Relationship is required.");
        OrganizationId = organizationId;
        FamilyId = familyId;
        PatientId = patientId;
        RelationshipCode = relationshipCode.Trim().ToUpperInvariant();
        IsPrimaryContact = isPrimaryContact;
    }
    public Guid OrganizationId { get; private set; }
    public Guid FamilyId { get; private set; }
    public Guid PatientId { get; private set; }
    public string RelationshipCode { get; private set; } = string.Empty;
    public bool IsPrimaryContact { get; private set; }
}
