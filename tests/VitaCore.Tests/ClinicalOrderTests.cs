using VitaCore.Domain.Clinical;
using Xunit;

namespace VitaCore.Tests;

public sealed class ClinicalOrderTests
{
    private static readonly Guid OrganizationId = Guid.NewGuid();
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid PatientId = Guid.NewGuid();
    private static readonly Guid EncounterId = Guid.NewGuid();
    private static readonly Guid RequesterId = Guid.NewGuid();
    private static readonly Guid DepartmentActorId = Guid.NewGuid();

    private static ClinicalOrder CreateOrder(string category = ClinicalOrderCategories.Laboratory) =>
        new(
            OrganizationId, BranchId, PatientId, EncounterId, RequesterId,
            "ORD-UNIT-001", category, category + " order", "ROUTINE",
            "LOCAL", "TEST-001", "Clinical indication", null, "idempotency-unit-001",
            category == ClinicalOrderCategories.Medication ? "PHARMACY" : "LABORATORY",
            category == ClinicalOrderCategories.Medication ? "250" : null,
            category == ClinicalOrderCategories.Medication ? "mg" : null,
            category == ClinicalOrderCategories.Medication ? "ORAL" : null,
            category == ClinicalOrderCategories.Medication ? "BID" : null,
            null, category == ClinicalOrderCategories.Medication ? 10m : null,
            category == ClinicalOrderCategories.Medication ? "tablets" : null);

    [Fact]
    public void Laboratory_order_moves_through_department_lifecycle()
    {
        var order = CreateOrder();

        order.Submit();
        order.Assign("LABORATORY", null);
        order.Accept(DepartmentActorId);
        order.Start();
        order.Complete(DepartmentActorId, "result:lab:001");

        Assert.Equal(ClinicalOrderStatuses.Completed, order.StatusCode);
        Assert.Equal("result:lab:001", order.ResultReference);
        Assert.Equal(6, order.Version);
    }

    [Fact]
    public void Medication_order_cannot_be_submitted_without_safety_assessment_and_prescriber_authorization()
    {
        var order = CreateOrder(ClinicalOrderCategories.Medication);

        Assert.Throws<InvalidOperationException>(() => order.Submit());

        order.RecordSafetyAssessment("PASSED", "safety-assessment:version-1");
        order.AuthorizeMedication(DepartmentActorId);
        order.Submit();

        Assert.Equal(ClinicalOrderStatuses.Submitted, order.StatusCode);
        Assert.Equal(DepartmentActorId, order.AuthorizedByIdentityId);
        Assert.NotNull(order.AuthorizedAtUtc);
    }

    [Fact]
    public void Laboratory_order_requires_result_reference_before_completion()
    {
        var order = CreateOrder();
        order.Submit();
        order.Accept(DepartmentActorId);
        order.Start();

        Assert.Throws<InvalidOperationException>(() => order.Complete(DepartmentActorId, null));
        Assert.Equal(ClinicalOrderStatuses.InProgress, order.StatusCode);
    }

    [Fact]
    public void Terminal_order_cannot_be_cancelled_or_reassigned()
    {
        var order = CreateOrder();
        order.Submit();
        order.Accept(DepartmentActorId);
        order.Start();
        order.Complete(DepartmentActorId, "result:lab:002");

        Assert.Throws<InvalidOperationException>(() => order.Cancel(DepartmentActorId, "Duplicate"));
        Assert.Throws<InvalidOperationException>(() => order.Assign("RADIOLOGY", null));
    }
}
