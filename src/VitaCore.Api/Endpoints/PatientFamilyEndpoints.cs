using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VitaCore.Api.Identity;
using VitaCore.Domain.Auditing;
using VitaCore.Domain.Patients;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Api.Endpoints;

public sealed record CreatePatientFamilyRequest(string FamilyNumber, string DisplayName, Guid? PatientId = null, string? RelationshipCode = null, bool IsPrimaryContact = false);
public sealed record AddPatientFamilyMemberRequest(Guid PatientId, string RelationshipCode, bool IsPrimaryContact);
public sealed record GrantPatientRepresentativeRequest(Guid RepresentativePatientId, string AuthorityCode, string ScopeCode, DateTimeOffset? ExpiresAtUtc, string EvidenceReference);
public sealed record CreateInsuranceCoverageRequest(Guid? PatientId, Guid? FamilyId, string CoverageOrder, string PayerCode, string CoverageVaultReference, DateOnly EffectiveFrom, DateOnly? EffectiveTo);
public sealed record PatientFamilyResponse(Guid Id, string FamilyNumber, string DisplayName, IReadOnlyList<PatientFamilyMemberResponse> Members);
public sealed record PatientFamilyListResponse(Guid Id, string FamilyNumber, string DisplayName, int MemberCount);
public sealed record PatientFamilyMemberResponse(Guid PatientId, string MedicalRecordNumber, string GivenName, string FamilyName, string RelationshipCode, bool IsPrimaryContact);
public sealed record RepresentativeAuthorizationResponse(Guid Id, Guid PatientId, Guid RepresentativePatientId, string AuthorityCode, string ScopeCode, DateTimeOffset GrantedAtUtc, DateTimeOffset? ExpiresAtUtc, DateTimeOffset? RevokedAtUtc);
public sealed record InsuranceCoverageResponse(Guid Id, Guid? PatientId, Guid? FamilyId, string CoverageOrder, string PayerCode, string VerificationStatus, DateOnly EffectiveFrom, DateOnly? EffectiveTo);

public static class PatientFamilyEndpoints
{
    public static IEndpointRouteBuilder MapPatientFamilyEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var families = endpoints.MapGroup("/api/v1/organizations/{organizationId:guid}/patient-families")
            .WithTags("Patient families").RequireAuthorization();
        families.MapGet("/", ListFamiliesAsync).RequireAuthorization(AuthorizationPolicies.PatientRead);
        families.MapPost("/", CreateFamilyAsync).RequireAuthorization(AuthorizationPolicies.FamilyManage);
        families.MapGet("/{familyId:guid}", GetFamilyAsync).RequireAuthorization(AuthorizationPolicies.PatientRead);
        families.MapPost("/{familyId:guid}/members", AddMemberAsync).RequireAuthorization(AuthorizationPolicies.FamilyManage);

        var patients = endpoints.MapGroup("/api/v1/organizations/{organizationId:guid}/patients")
            .WithTags("Patient identity and coverage").RequireAuthorization();
        patients.MapPost("/{patientId:guid}/representatives", GrantRepresentativeAsync)
            .RequireAuthorization(AuthorizationPolicies.RepresentativeManage);
        patients.MapGet("/{patientId:guid}/representatives", ListRepresentativesAsync)
            .RequireAuthorization(AuthorizationPolicies.PatientRead);
        patients.MapPost("/{patientId:guid}/representatives/{authorizationId:guid}/revoke", RevokeRepresentativeAsync)
            .RequireAuthorization(AuthorizationPolicies.RepresentativeManage);
        patients.MapPost("/insurance-coverages", CreateCoverageAsync)
            .RequireAuthorization(AuthorizationPolicies.InsuranceManage);
        patients.MapGet("/insurance-coverages", ListCoverageAsync)
            .RequireAuthorization(AuthorizationPolicies.InsuranceManage);
        return endpoints;
    }

    private static async Task<IResult> ListFamiliesAsync(
        Guid organizationId, string? search, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branchId)) return Results.Forbid();
        if (search?.Length > 100)
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["search"] = ["Search text must be 100 characters or fewer."]
            });

        var query = db.PatientFamilies.AsNoTracking()
            .Where(f => f.OrganizationId == organizationId && f.IsActive &&
                db.PatientFamilyMembers.Any(m => m.OrganizationId == organizationId && m.FamilyId == f.Id &&
                    db.Patients.Any(p => p.Id == m.PatientId && p.OrganizationId == organizationId &&
                        p.BranchId == branchId && p.IsActive)));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLowerInvariant();
            query = query.Where(f => f.FamilyNumber.ToLower().Contains(term) ||
                f.DisplayName.ToLower().Contains(term));
        }

        var families = await query
            .OrderBy(f => f.DisplayName)
            .Take(100)
            .Select(f => new PatientFamilyListResponse(f.Id, f.FamilyNumber, f.DisplayName,
                db.PatientFamilyMembers.Count(m => m.OrganizationId == organizationId && m.FamilyId == f.Id &&
                    db.Patients.Any(p => p.Id == m.PatientId && p.OrganizationId == organizationId &&
                        p.BranchId == branchId && p.IsActive))))
            .ToListAsync(ct);
        return Results.Ok(families);
    }

    private static bool TryBranch(HttpContext http, out Guid branchId) =>
        Guid.TryParse(http.Request.Headers["X-Branch-Id"].FirstOrDefault(), out branchId);

    private static async Task<IResult> CreateFamilyAsync(Guid organizationId, CreatePatientFamilyRequest request,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branchId)) return Results.Forbid();
        if (!await ActiveBranchAsync(db, organizationId, branchId, ct)) return Results.Forbid();
        PatientFamily family;
        try { family = new PatientFamily(organizationId, request.FamilyNumber, request.DisplayName); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["family"] = [ex.Message] }); }
        if (await db.PatientFamilies.AnyAsync(x => x.OrganizationId == organizationId && x.FamilyNumber == family.FamilyNumber, ct))
            return Results.Conflict(new { message = "Family number already exists in this organization." });
        PatientFamilyMember? initialMember = null;
        if (request.PatientId is Guid patientId)
        {
            if (string.IsNullOrWhiteSpace(request.RelationshipCode))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["relationshipCode"] = ["Relationship is required when linking the first patient."] });
            var patient = await db.Patients.SingleOrDefaultAsync(x =>
                x.Id == patientId && x.OrganizationId == organizationId &&
                x.BranchId == branchId && x.IsActive, ct);
            if (patient is null) return Results.NotFound();
            initialMember = new PatientFamilyMember(organizationId, family.Id, patient.Id,
                request.RelationshipCode, request.IsPrimaryContact);
        }
        else if (!string.IsNullOrWhiteSpace(request.RelationshipCode) || request.IsPrimaryContact)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["patientId"] = ["A patient must be selected when supplying initial family-member details."] });
        }

        db.PatientFamilies.Add(family);
        if (initialMember is not null) db.PatientFamilyMembers.Add(initialMember);
        await AuditAsync(db, http, organizationId, "PATIENT_FAMILY_CREATED", "PatientFamily", family.Id, ct);
        if (initialMember is not null)
            await AuditAsync(db, http, organizationId, "PATIENT_FAMILY_MEMBER_ADDED", "PatientFamilyMember", initialMember.Id, ct);
        await db.SaveChangesAsync(ct);
        IReadOnlyList<PatientFamilyMemberResponse> members = initialMember is null
            ? []
            : [new PatientFamilyMemberResponse(request.PatientId!.Value,
                (await db.Patients.AsNoTracking().SingleAsync(x => x.Id == request.PatientId.Value, ct)).MedicalRecordNumber,
                (await db.Patients.AsNoTracking().SingleAsync(x => x.Id == request.PatientId.Value, ct)).GivenName,
                (await db.Patients.AsNoTracking().SingleAsync(x => x.Id == request.PatientId.Value, ct)).FamilyName,
                initialMember.RelationshipCode, initialMember.IsPrimaryContact)];
        return Results.Created($"/api/v1/organizations/{organizationId}/patient-families/{family.Id}",
            new PatientFamilyResponse(family.Id, family.FamilyNumber, family.DisplayName, members));
    }

    private static async Task<IResult> AddMemberAsync(Guid organizationId, Guid familyId,
        AddPatientFamilyMemberRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branchId)) return Results.Forbid();
        var family = await db.PatientFamilies.SingleOrDefaultAsync(
            x => x.Id == familyId && x.OrganizationId == organizationId && x.IsActive, ct);
        if (family is null) return Results.NotFound();
        var patient = await db.Patients.SingleOrDefaultAsync(
            x => x.Id == request.PatientId && x.OrganizationId == organizationId &&
                 x.BranchId == branchId && x.IsActive, ct);
        if (patient is null) return Results.NotFound();
        if (await db.PatientFamilyMembers.AnyAsync(x => x.FamilyId == familyId && x.PatientId == patient.Id, ct))
            return Results.Conflict(new { message = "Patient is already linked to this family." });
        PatientFamilyMember member;
        try { member = new PatientFamilyMember(organizationId, familyId, patient.Id, request.RelationshipCode, request.IsPrimaryContact); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["member"] = [ex.Message] }); }
        db.PatientFamilyMembers.Add(member);
        await AuditAsync(db, http, organizationId, "PATIENT_FAMILY_MEMBER_ADDED", "PatientFamilyMember", member.Id, ct);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/organizations/{organizationId}/patient-families/{familyId}",
            new PatientFamilyMemberResponse(patient.Id, patient.MedicalRecordNumber, patient.GivenName,
                patient.FamilyName, member.RelationshipCode, member.IsPrimaryContact));
    }

    private static async Task<IResult> GetFamilyAsync(Guid organizationId, Guid familyId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branchId)) return Results.Forbid();
        var family = await db.PatientFamilies.AsNoTracking().SingleOrDefaultAsync(
            x => x.Id == familyId && x.OrganizationId == organizationId && x.IsActive &&
                db.PatientFamilyMembers.Any(m => m.OrganizationId == organizationId && m.FamilyId == x.Id &&
                    db.Patients.Any(p => p.Id == m.PatientId && p.OrganizationId == organizationId &&
                        p.BranchId == branchId && p.IsActive)), ct);
        if (family is null) return Results.NotFound();
        var members = await (from link in db.PatientFamilyMembers.AsNoTracking()
            join patient in db.Patients.AsNoTracking() on link.PatientId equals patient.Id
            where link.OrganizationId == organizationId && link.FamilyId == familyId &&
                  patient.OrganizationId == organizationId && patient.BranchId == branchId && patient.IsActive
            orderby patient.FamilyName, patient.GivenName
            select new PatientFamilyMemberResponse(patient.Id, patient.MedicalRecordNumber,
                patient.GivenName, patient.FamilyName, link.RelationshipCode, link.IsPrimaryContact))
            .ToListAsync(ct);
        return Results.Ok(new PatientFamilyResponse(family.Id, family.FamilyNumber, family.DisplayName, members));
    }

    private static async Task<IResult> GrantRepresentativeAsync(Guid organizationId, Guid patientId,
        GrantPatientRepresentativeRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branchId)) return Results.Forbid();
        var bothPatientsExist = await db.Patients.CountAsync(x => x.OrganizationId == organizationId &&
            x.BranchId == branchId && x.IsActive &&
            (x.Id == patientId || x.Id == request.RepresentativePatientId), ct);
        if (bothPatientsExist != 2) return Results.NotFound();
        PatientRepresentativeAuthorization authorization;
        try
        {
            authorization = new PatientRepresentativeAuthorization(organizationId, patientId,
                request.RepresentativePatientId, request.AuthorityCode, request.ScopeCode,
                request.ExpiresAtUtc, request.EvidenceReference);
        }
        catch (ArgumentException ex)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["authorization"] = [ex.Message] });
        }
        db.PatientRepresentativeAuthorizations.Add(authorization);
        await AuditAsync(db, http, organizationId, "PATIENT_REPRESENTATIVE_GRANTED", "PatientRepresentativeAuthorization", authorization.Id, ct);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/organizations/{organizationId}/patients/{patientId}/representatives/{authorization.Id}",
            ToResponse(authorization));
    }

    private static async Task<IResult> ListRepresentativesAsync(Guid organizationId, Guid patientId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branchId)) return Results.Forbid();
        var patientExists = await db.Patients.AnyAsync(x => x.Id == patientId &&
            x.OrganizationId == organizationId && x.BranchId == branchId, ct);
        if (!patientExists) return Results.NotFound();
        var records = await db.PatientRepresentativeAuthorizations.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.PatientId == patientId)
            .OrderByDescending(x => x.GrantedAtUtc)
            .Select(x => new RepresentativeAuthorizationResponse(x.Id, x.PatientId,
                x.RepresentativePatientId, x.AuthorityCode, x.ScopeCode,
                x.GrantedAtUtc, x.ExpiresAtUtc, x.RevokedAtUtc)).ToListAsync(ct);
        return Results.Ok(records);
    }

    private static async Task<IResult> RevokeRepresentativeAsync(Guid organizationId, Guid patientId,
        Guid authorizationId, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branchId)) return Results.Forbid();
        var authorization = await (from item in db.PatientRepresentativeAuthorizations
            join patient in db.Patients on item.PatientId equals patient.Id
            where item.Id == authorizationId && item.PatientId == patientId &&
                  item.OrganizationId == organizationId && patient.OrganizationId == organizationId &&
                  patient.BranchId == branchId
            select item).SingleOrDefaultAsync(ct);
        if (authorization is null) return Results.NotFound();
        if (!authorization.IsEffective(DateTimeOffset.UtcNow)) return Results.Conflict(new { message = "Authorization is already ineffective." });
        authorization.Revoke();
        await AuditAsync(db, http, organizationId, "PATIENT_REPRESENTATIVE_REVOKED", "PatientRepresentativeAuthorization", authorization.Id, ct);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> CreateCoverageAsync(Guid organizationId, CreateInsuranceCoverageRequest request,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branchId)) return Results.Forbid();
        if ((request.PatientId is null) == (request.FamilyId is null))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["owner"] = ["Specify exactly one patient or family owner."] });
        if (request.PatientId is Guid patientId &&
            !await db.Patients.AnyAsync(x => x.Id == patientId && x.OrganizationId == organizationId &&
                x.BranchId == branchId && x.IsActive, ct)) return Results.NotFound();
        if (request.FamilyId is Guid familyId &&
            !await (from family in db.PatientFamilies
                join member in db.PatientFamilyMembers on family.Id equals member.FamilyId
                join patient in db.Patients on member.PatientId equals patient.Id
                where family.Id == familyId && family.OrganizationId == organizationId &&
                      family.IsActive && patient.OrganizationId == organizationId &&
                      patient.BranchId == branchId && patient.IsActive
                select family.Id).AnyAsync(ct)) return Results.NotFound();
        InsuranceCoverage coverage;
        try { coverage = new InsuranceCoverage(organizationId, request.PatientId, request.FamilyId,
            request.CoverageOrder, request.PayerCode, request.CoverageVaultReference,
            request.EffectiveFrom, request.EffectiveTo); }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["coverage"] = [ex.Message] }); }
        db.InsuranceCoverages.Add(coverage);
        await AuditAsync(db, http, organizationId, "INSURANCE_COVERAGE_REGISTERED", "InsuranceCoverage", coverage.Id, ct);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/organizations/{organizationId}/patients/insurance-coverages/{coverage.Id}", ToResponse(coverage));
    }

    private static async Task<IResult> ListCoverageAsync(Guid organizationId, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branchId)) return Results.Forbid();
        var records = await db.InsuranceCoverages.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId &&
                ((x.PatientId != null && db.Patients.Any(p => p.Id == x.PatientId &&
                    p.OrganizationId == organizationId && p.BranchId == branchId)) ||
                 (x.FamilyId != null && db.PatientFamilyMembers.Any(m => m.FamilyId == x.FamilyId &&
                    m.OrganizationId == organizationId && db.Patients.Any(p => p.Id == m.PatientId &&
                        p.OrganizationId == organizationId && p.BranchId == branchId)))))
            .OrderBy(x => x.CoverageOrder)
            .Select(x => new InsuranceCoverageResponse(x.Id, x.PatientId, x.FamilyId,
                x.CoverageOrder, x.PayerCode, x.VerificationStatus, x.EffectiveFrom, x.EffectiveTo))
            .ToListAsync(ct);
        return Results.Ok(records);
    }

    private static async Task<bool> ActiveBranchAsync(VitaCoreDbContext db, Guid organizationId, Guid branchId, CancellationToken ct) =>
        await db.Branches.AnyAsync(x => x.Id == branchId && x.OrganizationId == organizationId && x.IsActive, ct);

    private static async Task AuditAsync(VitaCoreDbContext db, HttpContext http, Guid organizationId,
        string action, string resourceType, Guid resourceId, CancellationToken ct)
    {
        var tenant = http.User.FindFirstValue("tid");
        var subject = http.User.FindFirstValue("oid");
        Guid? actor = null;
        if (!string.IsNullOrWhiteSpace(tenant) && !string.IsNullOrWhiteSpace(subject))
            actor = await db.ExternalIdentities.Where(x => x.IssuerTenantId == tenant && x.SubjectObjectId == subject)
                .Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
        db.AuditEvents.Add(new AuditEvent(actor, organizationId, action, resourceType,
            resourceId.ToString(), "SUCCESS", http.TraceIdentifier));
    }

    private static RepresentativeAuthorizationResponse ToResponse(PatientRepresentativeAuthorization x) =>
        new(x.Id, x.PatientId, x.RepresentativePatientId, x.AuthorityCode, x.ScopeCode,
            x.GrantedAtUtc, x.ExpiresAtUtc, x.RevokedAtUtc);

    private static InsuranceCoverageResponse ToResponse(InsuranceCoverage x) =>
        new(x.Id, x.PatientId, x.FamilyId, x.CoverageOrder, x.PayerCode,
            x.VerificationStatus, x.EffectiveFrom, x.EffectiveTo);
}
