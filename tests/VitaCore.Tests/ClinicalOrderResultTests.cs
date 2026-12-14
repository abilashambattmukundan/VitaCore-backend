using VitaCore.Domain.Clinical;
using Xunit;

namespace VitaCore.Tests;

public sealed class ClinicalOrderResultTests
{
    [Fact]
    public void Result_correction_is_a_new_record_linked_to_the_prior_result()
    {
        var organizationId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var patientId = Guid.NewGuid();
        var encounterId = Guid.NewGuid();
        var orderId = Guid.NewGuid();
        var recorderId = Guid.NewGuid();
        var prior = new ClinicalOrderResult(organizationId, branchId, patientId, encounterId,
            orderId, recorderId, ClinicalOrderResultTypes.Value, ClinicalOrderResultStatuses.Final,
            "Haemoglobin", "HGB", "13.8", "g/dL", "NORMAL", null, "MANUAL", null,
            DateTimeOffset.UtcNow, null, null);
        var amendment = new ClinicalOrderResult(organizationId, branchId, patientId, encounterId,
            orderId, recorderId, ClinicalOrderResultTypes.Value, ClinicalOrderResultStatuses.Amended,
            "Haemoglobin", "HGB", "13.9", "g/dL", "NORMAL", "Corrected value.",
            "MANUAL", null, DateTimeOffset.UtcNow, prior.Id, "Verified transcription correction.");

        Assert.Equal(ClinicalOrderResultStatuses.Final, prior.StatusCode);
        Assert.Equal(ClinicalOrderResultStatuses.Amended, amendment.StatusCode);
        Assert.Equal(prior.Id, amendment.SupersedesResultId);
        Assert.Equal("13.8", prior.Value);
        Assert.Equal("13.9", amendment.Value);
        Assert.True(ClinicalOrderResultStatuses.IsFinal(amendment.StatusCode));
    }

    [Fact]
    public void Result_correction_requires_superseded_record_and_reason()
    {
        Assert.Throws<ArgumentException>(() => new ClinicalOrderResult(Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), ClinicalOrderResultTypes.Report,
            ClinicalOrderResultStatuses.Amended, "Report", null, null, null, null, "Corrected report",
            "MANUAL", null, null, null, "Missing superseded result."));
    }

    [Fact]
    public void Entering_current_completed_result_in_error_reopens_order()
    {
        var actor = Guid.NewGuid();
        var order = new ClinicalOrder(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            actor, "ORD-RESULT-2", ClinicalOrderCategories.Imaging, "Chest image", "ROUTINE",
            null, null, "Clinical follow-up", null, "idempotency-2", "RAD",
            null, null, null, null, null, null, null);
        order.Submit();
        order.Accept(actor);
        order.Start();
        var resultReference = Guid.NewGuid().ToString();
        order.Complete(actor, resultReference);
        order.InvalidateCurrentResultReference(actor, resultReference, "Wrong patient image linked.");

        Assert.Equal(ClinicalOrderStatuses.InProgress, order.StatusCode);
        Assert.Null(order.ResultReference);
        Assert.Null(order.CompletedAtUtc);
        Assert.Null(order.CompletedByIdentityId);
    }

    [Fact]
    public void Completed_order_can_update_current_result_reference_after_amendment()
    {
        var actor = Guid.NewGuid();
        var order = new ClinicalOrder(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            actor, "ORD-RESULT-1", ClinicalOrderCategories.Laboratory, "CBC", "ROUTINE",
            null, null, "Follow-up", null, "idempotency-1", "LAB",
            null, null, null, null, null, null, null);
        order.Submit();
        order.Accept(actor);
        order.Start();
        order.Complete(actor, Guid.NewGuid().ToString());
        var amendedResultId = Guid.NewGuid();
        order.UpdateResultReference(actor, amendedResultId.ToString());
        Assert.Equal(amendedResultId.ToString(), order.ResultReference);
        Assert.Equal(ClinicalOrderStatuses.Completed, order.StatusCode);
    }
}
