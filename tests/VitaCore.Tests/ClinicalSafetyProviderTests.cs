using VitaCore.Application.Clinical;
using VitaCore.Infrastructure.Clinical;
using Xunit;

namespace VitaCore.Tests;

public sealed class ClinicalSafetyProviderTests
{
    [Fact]
    public async Task Unconfigured_medication_safety_provider_fails_closed()
    {
        var provider = new UnavailableMedicationSafetyAssessmentProvider();
        var input = new MedicationSafetyAssessmentInput(Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Medication", null, null,
            "10", "mg", "ORAL", "DAILY", "7 days", 7, "tablet",
            "ALLERGIES_RECORDED", "MEDICATIONS_RECORDED",
            Array.Empty<MedicationSafetyAllergyInput>(), Array.Empty<MedicationSafetyMedicationInput>());

        var outcome = await provider.AssessAsync(input, CancellationToken.None);

        Assert.Equal("UNAVAILABLE", outcome.StatusCode);
        Assert.Null(outcome.AssessmentReference);
        Assert.Equal("GOVERNED_SAFETY_SERVICE_NOT_CONFIGURED", outcome.ReasonCode);
    }

    [Fact]
    public async Task Unconfigured_prescriber_verifier_never_authorizes_a_prescriber()
    {
        var verifier = new UnavailablePrescriberPrivilegeVerifier();

        var outcome = await verifier.VerifyAsync(Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), CancellationToken.None);

        Assert.False(outcome.IsAvailable);
        Assert.False(outcome.IsAuthorized);
        Assert.Null(outcome.CredentialReference);
        Assert.Equal("PRESCRIBER_PRIVILEGE_SERVICE_NOT_CONFIGURED", outcome.ReasonCode);
    }
}
