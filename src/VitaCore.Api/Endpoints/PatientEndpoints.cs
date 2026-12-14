using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VitaCore.Api.Identity;
using VitaCore.Domain.Auditing;
using VitaCore.Domain.Patients;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Api.Endpoints;

public sealed record RegisterPatientRequest(
    string MedicalRecordNumber,
    string GivenName,
    string FamilyName,
    DateOnly DateOfBirth,
    string? PreferredName,
    string? Phone,
    string? Email);

public sealed record GrantPatientConsentRequest(
    string ScopeCode,
    string PurposeCode,
    DateTimeOffset? ExpiresAtUtc,
    string? EvidenceReference);

public static class PatientEndpoints
{
    public static IEndpointRouteBuilder MapPatientEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/organizations/{organizationId:guid}/patients")
            .WithTags("Patients").RequireAuthorization();
        group.MapGet("/", ListPatientsAsync).RequireAuthorization(AuthorizationPolicies.PatientRead);
        group.MapPost("/", RegisterPatientAsync).RequireAuthorization(AuthorizationPolicies.PatientManage);
        group.MapGet("/{patientId:guid}/consents", ListConsentsAsync)
            .RequireAuthorization(AuthorizationPolicies.PatientRead);
        group.MapPost("/{patientId:guid}/consents", GrantConsentAsync)
            .RequireAuthorization(AuthorizationPolicies.PatientManage);
        group.MapPost("/{patientId:guid}/consents/{consentId:guid}/revoke", RevokeConsentAsync)
            .RequireAuthorization(AuthorizationPolicies.PatientManage);
        return endpoints;
    }

    private static bool HasSelectedBranch(HttpContext http, out Guid branchId)
    {
        branchId = Guid.Empty;
        return Guid.TryParse(http.Request.Headers["X-Branch-Id"].FirstOrDefault(), out branchId);
    }

    private static async Task<IResult> ListPatientsAsync(
        Guid organizationId, string? search, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!HasSelectedBranch(http, out var branchId)) return Results.Forbid();
        if (search?.Length > 100)
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["search"] = ["Search text must be 100 characters or fewer."]
            });

        var query = db.Patients.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.BranchId == branchId && x.IsActive);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(x =>
                x.MedicalRecordNumber.ToLower().Contains(term) ||
                x.GivenName.ToLower().Contains(term) ||
                x.FamilyName.ToLower().Contains(term) ||
                (x.PreferredName != null && x.PreferredName.ToLower().Contains(term)));
        }

        var patients = await query
            .OrderBy(x => x.FamilyName).ThenBy(x => x.GivenName)
            .Take(100)
            .Select(x => new PatientSummaryResponse(x.Id, x.MedicalRecordNumber,
                x.GivenName, x.FamilyName, x.PreferredName, x.DateOfBirth))
            .ToListAsync(ct);
        return Results.Ok(patients);
    }

    private static async Task<IResult> RegisterPatientAsync(
        Guid organizationId, RegisterPatientRequest request, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!HasSelectedBranch(http, out var branchId)) return Results.Forbid();
        if (string.IsNullOrWhiteSpace(request.MedicalRecordNumber) ||
            string.IsNullOrWhiteSpace(request.GivenName) ||
            string.IsNullOrWhiteSpace(request.FamilyName))
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["patient"] = ["Medical record number, given name and family name are required."]
            });

        var branchExists = await db.Branches.AnyAsync(
            x => x.Id == branchId && x.OrganizationId == organizationId && x.IsActive, ct);
        if (!branchExists) return Results.Forbid();

        var normalizedMrn = request.MedicalRecordNumber.Trim().ToUpperInvariant();
        if (await db.Patients.AnyAsync(
            x => x.OrganizationId == organizationId && x.MedicalRecordNumber == normalizedMrn, ct))
            return Results.Conflict(new { message = "Medical record number already exists in this organization." });

        Patient patient;
        try
        {
            patient = new Patient(organizationId, branchId, normalizedMrn,
                request.GivenName, request.FamilyName, request.DateOfBirth,
                request.PreferredName, request.Phone, request.Email);
        }
        catch (ArgumentException exception)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["patient"] = [exception.Message] });
        }

        db.Patients.Add(patient);
        await AddAuditAsync(db, http, organizationId, "PATIENT_REGISTERED", "Patient", patient.Id, ct);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/organizations/{organizationId}/patients/{patient.Id}",
            new PatientSummaryResponse(patient.Id, patient.MedicalRecordNumber,
                patient.GivenName, patient.FamilyName, patient.PreferredName, patient.DateOfBirth));
    }

    private static async Task<IResult> ListConsentsAsync(
        Guid organizationId, Guid patientId, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!HasSelectedBranch(http, out var branchId)) return Results.Forbid();
        var patientExists = await db.Patients.AnyAsync(
            x => x.Id == patientId && x.OrganizationId == organizationId && x.BranchId == branchId, ct);
        if (!patientExists) return Results.NotFound();
        var consents = await db.PatientConsents.AsNoTracking()
            .Where(x => x.PatientId == patientId && x.OrganizationId == organizationId)
            .OrderByDescending(x => x.GrantedAtUtc)
            .Select(x => new PatientConsentResponse(x.Id, x.ScopeCode, x.PurposeCode,
                x.GrantedAtUtc, x.ExpiresAtUtc, x.RevokedAtUtc, x.EvidenceReference))
            .ToListAsync(ct);
        return Results.Ok(consents);
    }

    private static async Task<IResult> GrantConsentAsync(
        Guid organizationId, Guid patientId, GrantPatientConsentRequest request,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!HasSelectedBranch(http, out var branchId)) return Results.Forbid();
        var patientExists = await db.Patients.AnyAsync(
            x => x.Id == patientId && x.OrganizationId == organizationId && x.BranchId == branchId && x.IsActive, ct);
        if (!patientExists) return Results.NotFound();

        PatientConsent consent;
        try
        {
            consent = new PatientConsent(organizationId, patientId, request.ScopeCode,
                request.PurposeCode, request.ExpiresAtUtc, request.EvidenceReference);
        }
        catch (ArgumentException exception)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["consent"] = [exception.Message] });
        }

        db.PatientConsents.Add(consent);
        await AddAuditAsync(db, http, organizationId, "PATIENT_CONSENT_GRANTED", "PatientConsent", consent.Id, ct);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/organizations/{organizationId}/patients/{patientId}/consents/{consent.Id}",
            new PatientConsentResponse(consent.Id, consent.ScopeCode, consent.PurposeCode,
                consent.GrantedAtUtc, consent.ExpiresAtUtc, consent.RevokedAtUtc, consent.EvidenceReference));
    }

    private static async Task<IResult> RevokeConsentAsync(
        Guid organizationId, Guid patientId, Guid consentId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!HasSelectedBranch(http, out var branchId)) return Results.Forbid();
        var consent = await (from item in db.PatientConsents
            join patient in db.Patients on item.PatientId equals patient.Id
            where item.Id == consentId && item.PatientId == patientId &&
                  item.OrganizationId == organizationId && patient.OrganizationId == organizationId &&
                  patient.BranchId == branchId
            select item).SingleOrDefaultAsync(ct);
        if (consent is null) return Results.NotFound();
        if (!consent.IsEffective(DateTimeOffset.UtcNow)) return Results.Conflict(new { message = "Consent is already ineffective." });

        consent.Revoke();
        await AddAuditAsync(db, http, organizationId, "PATIENT_CONSENT_REVOKED", "PatientConsent", consent.Id, ct);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task AddAuditAsync(
        VitaCoreDbContext db, HttpContext http, Guid organizationId,
        string action, string resourceType, Guid resourceId, CancellationToken ct)
    {
        var tenant = http.User.FindFirstValue("tid");
        var subject = http.User.FindFirstValue("oid");
        Guid? actor = null;
        if (!string.IsNullOrWhiteSpace(tenant) && !string.IsNullOrWhiteSpace(subject))
            actor = await db.ExternalIdentities
                .Where(x => x.IssuerTenantId == tenant && x.SubjectObjectId == subject)
                .Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
        db.AuditEvents.Add(new AuditEvent(actor, organizationId, action,
            resourceType, resourceId.ToString(), "SUCCESS", http.TraceIdentifier));
    }
}

public sealed record PatientSummaryResponse(
    Guid Id, string MedicalRecordNumber, string GivenName, string FamilyName,
    string? PreferredName, DateOnly DateOfBirth);

public sealed record PatientConsentResponse(
    Guid Id, string ScopeCode, string PurposeCode, DateTimeOffset GrantedAtUtc,
    DateTimeOffset? ExpiresAtUtc, DateTimeOffset? RevokedAtUtc, string? EvidenceReference);
