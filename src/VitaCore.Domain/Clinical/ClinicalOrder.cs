using VitaCore.Domain.Common;

namespace VitaCore.Domain.Clinical;

public static class ClinicalOrderCategories
{
    public const string Medication = "MEDICATION";
    public const string Laboratory = "LABORATORY";
    public const string Imaging = "IMAGING";
    public const string Procedure = "PROCEDURE";
    public const string Nursing = "NURSING";
    public const string Referral = "REFERRAL";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        Medication, Laboratory, Imaging, Procedure, Nursing, Referral
    };
}

public static class ClinicalOrderStatuses
{
    public const string Draft = "DRAFT";
    public const string Submitted = "SUBMITTED";
    public const string Accepted = "ACCEPTED";
    public const string InProgress = "IN_PROGRESS";
    public const string Completed = "COMPLETED";
    public const string Rejected = "REJECTED";
    public const string Cancelled = "CANCELLED";
}

public sealed class ClinicalOrder : Entity
{
    private ClinicalOrder() { }

    public ClinicalOrder(
        Guid organizationId,
        Guid branchId,
        Guid patientId,
        Guid encounterId,
        Guid requestedByIdentityId,
        string orderNumber,
        string categoryCode,
        string display,
        string priorityCode,
        string? codeSystem,
        string? orderCode,
        string? indication,
        string? instructions,
        string idempotencyKey,
        string? departmentCode,
        string? medicationDoseValue,
        string? medicationDoseUnit,
        string? medicationRouteCode,
        string? medicationFrequencyCode,
        string? medicationDuration,
        decimal? medicationQuantity,
        string? medicationQuantityUnit, Guid? supersedesOrderId = null, string? replacementReason = null)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || patientId == Guid.Empty ||
            encounterId == Guid.Empty || requestedByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch, patient, encounter and requester are required.");
        if (string.IsNullOrWhiteSpace(orderNumber) || orderNumber.Length > 48)
            throw new ArgumentException("Order number is required and must not exceed 48 characters.");
        if (!ClinicalOrderCategories.All.Contains(categoryCode))
            throw new ArgumentException("A supported order category is required.");
        if (string.IsNullOrWhiteSpace(display) || display.Length > 240)
            throw new ArgumentException("Order display is required and must not exceed 240 characters.");
        if (string.IsNullOrWhiteSpace(priorityCode) || priorityCode.Length > 24)
            throw new ArgumentException("Order priority is required and must not exceed 24 characters.");
        if (codeSystem?.Length > 80 || orderCode?.Length > 100 || indication?.Length > 1000 ||
            instructions?.Length > 4000 || departmentCode?.Length > 60)
            throw new ArgumentException("Order details exceed their maximum length.");
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 120)
            throw new ArgumentException("An idempotency key is required and must not exceed 120 characters.");
        if (supersedesOrderId == Guid.Empty || (supersedesOrderId.HasValue && string.IsNullOrWhiteSpace(replacementReason)) ||
            (!supersedesOrderId.HasValue && !string.IsNullOrWhiteSpace(replacementReason)) ||
            replacementReason?.Length > 1000)
            throw new ArgumentException("A replacement order must link one prior order and include a reason up to 1000 characters.");
        if (medicationDoseValue?.Length > 80 || medicationDoseUnit?.Length > 40 ||
            medicationRouteCode?.Length > 60 || medicationFrequencyCode?.Length > 60 ||
            medicationDuration?.Length > 100 || medicationQuantityUnit?.Length > 40)
            throw new ArgumentException("Medication details exceed their maximum length.");
        if (medicationQuantity is < 0)
            throw new ArgumentException("Medication quantity cannot be negative.");
        if (categoryCode != ClinicalOrderCategories.Medication &&
            (medicationDoseValue is not null || medicationDoseUnit is not null || medicationRouteCode is not null ||
             medicationFrequencyCode is not null || medicationDuration is not null || medicationQuantity.HasValue ||
             medicationQuantityUnit is not null))
            throw new ArgumentException("Medication-specific fields are only valid for medication orders.");

        OrganizationId = organizationId;
        BranchId = branchId;
        PatientId = patientId;
        EncounterId = encounterId;
        RequestedByIdentityId = requestedByIdentityId;
        OrderNumber = orderNumber.Trim().ToUpperInvariant();
        CategoryCode = categoryCode;
        Display = display.Trim();
        PriorityCode = priorityCode.Trim().ToUpperInvariant();
        CodeSystem = Normalize(codeSystem);
        OrderCode = Normalize(orderCode);
        Indication = Normalize(indication);
        Instructions = Normalize(instructions);
        IdempotencyKey = idempotencyKey.Trim();
        SupersedesOrderId = supersedesOrderId;
        ReplacementReason = Normalize(replacementReason);
        DepartmentCode = Normalize(departmentCode)?.ToUpperInvariant();
        MedicationDoseValue = Normalize(medicationDoseValue);
        MedicationDoseUnit = Normalize(medicationDoseUnit);
        MedicationRouteCode = Normalize(medicationRouteCode)?.ToUpperInvariant();
        MedicationFrequencyCode = Normalize(medicationFrequencyCode)?.ToUpperInvariant();
        MedicationDuration = Normalize(medicationDuration);
        MedicationQuantity = medicationQuantity;
        MedicationQuantityUnit = Normalize(medicationQuantityUnit);
        StatusCode = ClinicalOrderStatuses.Draft;
        SafetyAssessmentStatusCode = categoryCode == ClinicalOrderCategories.Medication ? "NOT_ASSESSED" : "NOT_APPLICABLE";
        Version = 1;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid EncounterId { get; private set; }
    public Guid RequestedByIdentityId { get; private set; }
    public Guid? AssignedToIdentityId { get; private set; }
    public Guid? AcceptedByIdentityId { get; private set; }
    public Guid? CompletedByIdentityId { get; private set; }
    public Guid? AuthorizedByIdentityId { get; private set; }
    public string OrderNumber { get; private set; } = string.Empty;
    public string CategoryCode { get; private set; } = string.Empty;
    public string Display { get; private set; } = string.Empty;
    public string PriorityCode { get; private set; } = string.Empty;
    public string? CodeSystem { get; private set; }
    public string? OrderCode { get; private set; }
    public string? Indication { get; private set; }
    public string? Instructions { get; private set; }
    public string IdempotencyKey { get; private set; } = string.Empty;
    public Guid? SupersedesOrderId { get; private set; }
    public string? ReplacementReason { get; private set; }
    public string? DepartmentCode { get; private set; }
    public string StatusCode { get; private set; } = ClinicalOrderStatuses.Draft;
    public string SafetyAssessmentStatusCode { get; private set; } = "NOT_ASSESSED";
    public string? SafetyAssessmentReference { get; private set; }
    public string? LastTransitionReason { get; private set; }
    public string? ResultReference { get; private set; }
    public string? MedicationDoseValue { get; private set; }
    public string? MedicationDoseUnit { get; private set; }
    public string? MedicationRouteCode { get; private set; }
    public string? MedicationFrequencyCode { get; private set; }
    public string? MedicationDuration { get; private set; }
    public decimal? MedicationQuantity { get; private set; }
    public string? MedicationQuantityUnit { get; private set; }
    public DateTimeOffset? SubmittedAtUtc { get; private set; }
    public DateTimeOffset? AcceptedAtUtc { get; private set; }
    public DateTimeOffset? StartedAtUtc { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public DateTimeOffset? CancelledAtUtc { get; private set; }
    public DateTimeOffset? RejectedAtUtc { get; private set; }
    public DateTimeOffset? AuthorizedAtUtc { get; private set; }
    public int Version { get; private set; }

    public void Submit(DateTimeOffset? now = null)
    {
        RequireStatus(ClinicalOrderStatuses.Draft);
        if (string.IsNullOrWhiteSpace(Indication))
            throw new InvalidOperationException("An order indication is required before submission.");
        if (CategoryCode == ClinicalOrderCategories.Medication &&
            (string.IsNullOrWhiteSpace(MedicationDoseValue) || string.IsNullOrWhiteSpace(MedicationDoseUnit) ||
             string.IsNullOrWhiteSpace(MedicationRouteCode) || string.IsNullOrWhiteSpace(MedicationFrequencyCode)))
            throw new InvalidOperationException("Medication dose, unit, route and frequency are required before submission.");
        if (CategoryCode == ClinicalOrderCategories.Medication &&
            (SafetyAssessmentStatusCode != "PASSED" || AuthorizedByIdentityId is null || AuthorizedAtUtc is null))
            throw new InvalidOperationException("Medication safety review and explicit prescriber authorization are required before submission.");
        StatusCode = ClinicalOrderStatuses.Submitted;
        SubmittedAtUtc = now ?? DateTimeOffset.UtcNow;
        BumpVersion(SubmittedAtUtc.Value);
    }

    public void Assign(string departmentCode, Guid? assignedToIdentityId, DateTimeOffset? now = null)
    {
        if (StatusCode is ClinicalOrderStatuses.Completed or ClinicalOrderStatuses.Cancelled or ClinicalOrderStatuses.Rejected)
            throw new InvalidOperationException("A terminal order cannot be reassigned.");
        if (string.IsNullOrWhiteSpace(departmentCode) || departmentCode.Length > 60)
            throw new ArgumentException("A valid department code is required.");
        DepartmentCode = departmentCode.Trim().ToUpperInvariant();
        AssignedToIdentityId = assignedToIdentityId;
        BumpVersion(now ?? DateTimeOffset.UtcNow);
    }

    public void Accept(Guid actorIdentityId, DateTimeOffset? now = null)
    {
        RequireStatus(ClinicalOrderStatuses.Submitted);
        RequireActor(actorIdentityId);
        AcceptedByIdentityId = actorIdentityId;
        AcceptedAtUtc = now ?? DateTimeOffset.UtcNow;
        StatusCode = ClinicalOrderStatuses.Accepted;
        BumpVersion(AcceptedAtUtc.Value);
    }

    public void Start(DateTimeOffset? now = null)
    {
        RequireStatus(ClinicalOrderStatuses.Accepted);
        StatusCode = ClinicalOrderStatuses.InProgress;
        StartedAtUtc = now ?? DateTimeOffset.UtcNow;
        BumpVersion(StartedAtUtc.Value);
    }

    public void Complete(Guid actorIdentityId, string? resultReference, DateTimeOffset? now = null)
    {
        RequireStatus(ClinicalOrderStatuses.InProgress);
        RequireActor(actorIdentityId);
        if (CategoryCode is ClinicalOrderCategories.Laboratory or ClinicalOrderCategories.Imaging && string.IsNullOrWhiteSpace(resultReference))
            throw new InvalidOperationException("A result reference is required to complete this order category.");
        if (resultReference?.Length > 256)
            throw new ArgumentException("Result reference must not exceed 256 characters.");
        CompletedByIdentityId = actorIdentityId;
        ResultReference = Normalize(resultReference);
        StatusCode = ClinicalOrderStatuses.Completed;
        CompletedAtUtc = now ?? DateTimeOffset.UtcNow;
        BumpVersion(CompletedAtUtc.Value);
    }

    public void SetCurrentResultReference(Guid actorIdentityId, string resultReference, DateTimeOffset? now = null)
    {
        if (StatusCode is not (ClinicalOrderStatuses.InProgress or ClinicalOrderStatuses.Completed))
            throw new InvalidOperationException("A result reference can only be updated on an active or completed order.");
        RequireActor(actorIdentityId);
        if (string.IsNullOrWhiteSpace(resultReference) || resultReference.Length > 256)
            throw new ArgumentException("A valid current result reference is required.");
        ResultReference = resultReference.Trim();
        BumpVersion(now ?? DateTimeOffset.UtcNow);
    }

    public void UpdateResultReference(Guid actorIdentityId, string resultReference, DateTimeOffset? now = null)
    {
        RequireStatus(ClinicalOrderStatuses.Completed);
        SetCurrentResultReference(actorIdentityId, resultReference, now);
    }

    public void InvalidateCurrentResultReference(Guid actorIdentityId, string resultReference,
        string reason, DateTimeOffset? now = null)
    {
        if (StatusCode is not (ClinicalOrderStatuses.InProgress or ClinicalOrderStatuses.Completed))
            throw new InvalidOperationException("A result can only be invalidated on an active or completed order.");
        RequireActor(actorIdentityId);
        if (string.IsNullOrWhiteSpace(resultReference) || string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("The invalidated result reference and reason are required.");
        if (StatusCode == ClinicalOrderStatuses.Completed && ResultReference != resultReference)
            throw new InvalidOperationException("Only the current completed result can reopen the order.");
        if (ResultReference != resultReference) return;
        ResultReference = null;
        if (StatusCode == ClinicalOrderStatuses.Completed)
        {
            StatusCode = ClinicalOrderStatuses.InProgress;
            CompletedAtUtc = null;
            CompletedByIdentityId = null;
        }
        BumpVersion(now ?? DateTimeOffset.UtcNow);
    }

    public void Reject(Guid actorIdentityId, string reason, DateTimeOffset? now = null)
    {
        if (StatusCode is not (ClinicalOrderStatuses.Submitted or ClinicalOrderStatuses.Accepted))
            throw new InvalidOperationException("Only submitted or accepted orders can be rejected.");
        RequireActor(actorIdentityId);
        LastTransitionReason = RequiredReason(reason);
        StatusCode = ClinicalOrderStatuses.Rejected;
        RejectedAtUtc = now ?? DateTimeOffset.UtcNow;
        BumpVersion(RejectedAtUtc.Value);
    }

    public void Cancel(Guid actorIdentityId, string reason, DateTimeOffset? now = null)
    {
        if (StatusCode is ClinicalOrderStatuses.Completed or ClinicalOrderStatuses.Cancelled or ClinicalOrderStatuses.Rejected)
            throw new InvalidOperationException("A terminal order cannot be cancelled.");
        RequireActor(actorIdentityId);
        LastTransitionReason = RequiredReason(reason);
        StatusCode = ClinicalOrderStatuses.Cancelled;
        CancelledAtUtc = now ?? DateTimeOffset.UtcNow;
        BumpVersion(CancelledAtUtc.Value);
    }

    public void RecordSafetyAssessment(string statusCode, string? assessmentReference, DateTimeOffset? now = null)
    {
        if (CategoryCode != ClinicalOrderCategories.Medication)
            throw new InvalidOperationException("Safety assessments apply only to medication orders.");
        if (StatusCode != ClinicalOrderStatuses.Draft)
            throw new InvalidOperationException("Medication safety assessment must be recorded before submission.");
        if (statusCode is not ("PASSED" or "BLOCKED" or "UNAVAILABLE" or "REVIEW_REQUIRED"))
            throw new ArgumentException("Unsupported medication safety assessment status.");
        if (assessmentReference?.Length > 256)
            throw new ArgumentException("Assessment reference must not exceed 256 characters.");
        SafetyAssessmentStatusCode = statusCode;
        SafetyAssessmentReference = Normalize(assessmentReference);
        BumpVersion(now ?? DateTimeOffset.UtcNow);
    }

    public void AuthorizeMedication(Guid prescriberIdentityId, DateTimeOffset? now = null)
    {
        if (CategoryCode != ClinicalOrderCategories.Medication)
            throw new InvalidOperationException("Only medication orders can be authorized as medication.");
        RequireStatus(ClinicalOrderStatuses.Draft);
        RequireActor(prescriberIdentityId);
        if (SafetyAssessmentStatusCode != "PASSED" || string.IsNullOrWhiteSpace(SafetyAssessmentReference))
            throw new InvalidOperationException("A successful, referenced medication safety assessment is required.");
        AuthorizedByIdentityId = prescriberIdentityId;
        AuthorizedAtUtc = now ?? DateTimeOffset.UtcNow;
        BumpVersion(AuthorizedAtUtc.Value);
    }

    private void RequireStatus(string expected)
    {
        if (StatusCode != expected)
            throw new InvalidOperationException($"Order must be in {expected} state.");
    }

    private static void RequireActor(Guid actorIdentityId)
    {
        if (actorIdentityId == Guid.Empty)
            throw new ArgumentException("An authenticated actor is required.");
    }

    private static string RequiredReason(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 1000)
            throw new ArgumentException("A reason is required and must not exceed 1000 characters.");
        return reason.Trim();
    }

    private void BumpVersion(DateTimeOffset now)
    {
        Version++;
        MarkUpdated(now);
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed class ClinicalOrderStatusEvent : Entity
{
    private ClinicalOrderStatusEvent() { }

    public ClinicalOrderStatusEvent(Guid organizationId, Guid orderId, Guid actorIdentityId,
        string fromStatusCode, string toStatusCode, string actionCode, string? reason, int orderVersion)
    {
        if (organizationId == Guid.Empty || orderId == Guid.Empty || actorIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, order and actor are required.");
        if (string.IsNullOrWhiteSpace(fromStatusCode) || fromStatusCode.Length > 24 ||
            string.IsNullOrWhiteSpace(toStatusCode) || toStatusCode.Length > 24 ||
            string.IsNullOrWhiteSpace(actionCode) || actionCode.Length > 80)
            throw new ArgumentException("Order transition fields are required within their limits.");
        if (reason?.Length > 1000 || orderVersion < 1)
            throw new ArgumentException("Order transition reason or version is invalid.");
        OrganizationId = organizationId;
        OrderId = orderId;
        ActorIdentityId = actorIdentityId;
        FromStatusCode = fromStatusCode;
        ToStatusCode = toStatusCode;
        ActionCode = actionCode;
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        OrderVersion = orderVersion;
        OccurredAtUtc = DateTimeOffset.UtcNow;
    }

    public Guid OrganizationId { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid ActorIdentityId { get; private set; }
    public string FromStatusCode { get; private set; } = string.Empty;
    public string ToStatusCode { get; private set; } = string.Empty;
    public string ActionCode { get; private set; } = string.Empty;
    public string? Reason { get; private set; }
    public int OrderVersion { get; private set; }
    public DateTimeOffset OccurredAtUtc { get; private set; }
}
