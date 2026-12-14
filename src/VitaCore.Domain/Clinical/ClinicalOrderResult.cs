using VitaCore.Domain.Common;

namespace VitaCore.Domain.Clinical;

public static class ClinicalOrderResultStatuses
{
    public const string Preliminary = "PRELIMINARY";
    public const string Final = "FINAL";
    public const string Amended = "AMENDED";
    public const string EnteredInError = "ENTERED_IN_ERROR";

    public static bool IsFinal(string statusCode) => statusCode is Final or Amended;
}

public static class ClinicalOrderResultTypes
{
    public const string Value = "VALUE";
    public const string Report = "REPORT";
    public const string ImageReference = "IMAGE_REFERENCE";
    public const string Note = "NOTE";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    { Value, Report, ImageReference, Note };
}

/// <summary>
/// Immutable, attributable result record. Corrections are represented by a new row that supersedes this one.
/// </summary>
public sealed class ClinicalOrderResult : Entity
{
    private ClinicalOrderResult() { }

    public ClinicalOrderResult(Guid organizationId, Guid branchId, Guid patientId, Guid encounterId,
        Guid orderId, Guid recordedByIdentityId, string resultTypeCode, string statusCode,
        string display, string? resultCode, string? value, string? unit, string? interpretationCode,
        string? summary, string sourceCode, string? sourceReference, DateTimeOffset? observedAtUtc,
        Guid? supersedesResultId, string? amendmentReason)
    {
        if (organizationId == Guid.Empty || branchId == Guid.Empty || patientId == Guid.Empty ||
            encounterId == Guid.Empty || orderId == Guid.Empty || recordedByIdentityId == Guid.Empty)
            throw new ArgumentException("Organization, branch, patient, encounter, order and recorder are required.");
        if (!ClinicalOrderResultTypes.All.Contains(resultTypeCode))
            throw new ArgumentException("A supported result type is required.");
        if (statusCode is not (ClinicalOrderResultStatuses.Preliminary or ClinicalOrderResultStatuses.Final or
            ClinicalOrderResultStatuses.Amended or ClinicalOrderResultStatuses.EnteredInError))
            throw new ArgumentException("Unsupported clinical result status.");
        if (string.IsNullOrWhiteSpace(display) || display.Trim().Length > 240)
            throw new ArgumentException("Result display is required and must not exceed 240 characters.");
        if (resultCode?.Length > 100 || value?.Length > 120 || unit?.Length > 40 ||
            interpretationCode?.Length > 40 || summary?.Length > 4000 ||
            string.IsNullOrWhiteSpace(sourceCode) || sourceCode.Trim().Length > 40 ||
            sourceReference?.Length > 256 || amendmentReason?.Length > 1000)
            throw new ArgumentException("Clinical result details exceed their maximum length.");
        if (resultTypeCode == ClinicalOrderResultTypes.Value && string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("A value result requires a value.");
        if (resultTypeCode == ClinicalOrderResultTypes.ImageReference && string.IsNullOrWhiteSpace(sourceReference))
            throw new ArgumentException("An image-reference result requires a governed source reference.");
        if ((resultTypeCode is ClinicalOrderResultTypes.Report or ClinicalOrderResultTypes.Note) &&
            string.IsNullOrWhiteSpace(summary))
            throw new ArgumentException("Report and note results require a summary.");
        if (statusCode is ClinicalOrderResultStatuses.Amended or ClinicalOrderResultStatuses.EnteredInError)
        {
            if (supersedesResultId is null || supersedesResultId == Guid.Empty || string.IsNullOrWhiteSpace(amendmentReason))
                throw new ArgumentException("A correction must link a prior result and include a reason.");
        }
        else if (supersedesResultId is not null || !string.IsNullOrWhiteSpace(amendmentReason))
            throw new ArgumentException("Only a correction may supersede a prior result or carry an amendment reason.");

        OrganizationId = organizationId;
        BranchId = branchId;
        PatientId = patientId;
        EncounterId = encounterId;
        OrderId = orderId;
        RecordedByIdentityId = recordedByIdentityId;
        ResultTypeCode = resultTypeCode;
        StatusCode = statusCode;
        Display = display.Trim();
        ResultCode = Normalize(resultCode);
        Value = Normalize(value);
        Unit = Normalize(unit);
        InterpretationCode = Normalize(interpretationCode)?.ToUpperInvariant();
        Summary = Normalize(summary);
        SourceCode = sourceCode.Trim().ToUpperInvariant();
        SourceReference = Normalize(sourceReference);
        ObservedAtUtc = observedAtUtc;
        SupersedesResultId = supersedesResultId;
        AmendmentReason = Normalize(amendmentReason);
        RecordedAtUtc = DateTimeOffset.UtcNow;
        Version = 1;
    }

    public Guid OrganizationId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid PatientId { get; private set; }
    public Guid EncounterId { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid RecordedByIdentityId { get; private set; }
    public Guid? SupersedesResultId { get; private set; }
    public string ResultTypeCode { get; private set; } = string.Empty;
    public string StatusCode { get; private set; } = ClinicalOrderResultStatuses.Preliminary;
    public string Display { get; private set; } = string.Empty;
    public string? ResultCode { get; private set; }
    public string? Value { get; private set; }
    public string? Unit { get; private set; }
    public string? InterpretationCode { get; private set; }
    public string? Summary { get; private set; }
    public string SourceCode { get; private set; } = string.Empty;
    public string? SourceReference { get; private set; }
    public string? AmendmentReason { get; private set; }
    public DateTimeOffset? ObservedAtUtc { get; private set; }
    public DateTimeOffset RecordedAtUtc { get; private set; }
    public int Version { get; private set; }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
