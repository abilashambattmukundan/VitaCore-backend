using VitaCore.Application.Clinical;

namespace VitaCore.Infrastructure.Clinical;

public sealed class UnavailableMedicationSafetyAssessmentProvider : IMedicationSafetyAssessmentProvider
{
    public Task<MedicationSafetyAssessmentOutcome> AssessAsync(
        MedicationSafetyAssessmentInput input, CancellationToken cancellationToken) =>
        Task.FromResult(new MedicationSafetyAssessmentOutcome(
            "UNAVAILABLE", null, "GOVERNED_SAFETY_SERVICE_NOT_CONFIGURED",
            "No governed medication terminology and safety service is connected.",
            null, null));
}

public sealed class UnavailablePrescriberPrivilegeVerifier : IPrescriberPrivilegeVerifier
{
    public Task<PrescriberPrivilegeVerificationOutcome> VerifyAsync(
        Guid organizationId, Guid branchId, Guid prescriberIdentityId, CancellationToken cancellationToken) =>
        Task.FromResult(new PrescriberPrivilegeVerificationOutcome(
            false, false, null, "PRESCRIBER_PRIVILEGE_SERVICE_NOT_CONFIGURED",
            "No credential and scoped prescriber-privilege verification service is connected."));
}
