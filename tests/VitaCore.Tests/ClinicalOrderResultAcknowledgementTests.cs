using VitaCore.Domain.Clinical;
using Xunit;

namespace VitaCore.Tests;

public sealed class ClinicalOrderResultAcknowledgementTests
{
    [Fact]
    public void Acknowledgement_records_actor_time_and_optional_note()
    {
        var actor = Guid.NewGuid();
        var occurredAt = DateTimeOffset.UtcNow;
        var acknowledgement = new ClinicalOrderResultAcknowledgement(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            actor, " Specimen/result received. ", occurredAt);

        Assert.Equal(actor, acknowledgement.AcknowledgedByIdentityId);
        Assert.Equal("Specimen/result received.", acknowledgement.Note);
        Assert.Equal(occurredAt, acknowledgement.AcknowledgedAtUtc);
    }

    [Fact]
    public void Acknowledgement_rejects_missing_identity_and_oversized_note()
    {
        var organization = Guid.NewGuid();
        var branch = Guid.NewGuid();
        var order = Guid.NewGuid();
        var result = Guid.NewGuid();
        var actor = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() => new ClinicalOrderResultAcknowledgement(
            organization, branch, order, result, Guid.Empty, null));

        Assert.Throws<ArgumentException>(() => new ClinicalOrderResultAcknowledgement(
            organization, branch, order, result, actor, new string('x', 1001)));
    }
}
