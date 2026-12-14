using VitaCore.Domain.Common;

namespace VitaCore.Domain.Queue;

public sealed class PatientFlowQueueSequence : Entity
{
    private PatientFlowQueueSequence() { }

    public PatientFlowQueueSequence(Guid organizationId, Guid branchId, Guid departmentId)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || departmentId == Guid.Empty)
            throw new ArgumentException("Organization, branch and department are required.");
        OrganizationId = organizationId;
        BranchId = branchId;
        DepartmentId = departmentId;
        LastIssuedNumber = 0;
        Version = 1;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid DepartmentId { get; private set; }
    public int LastIssuedNumber { get; private set; }
    public int Version { get; private set; }

    public int IssueNextNumber(DateTimeOffset? now = null)
    {
        if (LastIssuedNumber == int.MaxValue)
            throw new InvalidOperationException("Queue token sequence is exhausted.");
        LastIssuedNumber++;
        Version++;
        MarkUpdated(now);
        return LastIssuedNumber;
    }
}
