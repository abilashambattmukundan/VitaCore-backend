using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VitaCore.Api.Identity;
using VitaCore.Domain.Auditing;
using VitaCore.Domain.Clinical;
using VitaCore.Infrastructure.Persistence;

namespace VitaCore.Api.Endpoints;

public sealed record CreateClinicalDepartmentRequest(string DepartmentCode, string DisplayName);
public sealed record GrantClinicalDepartmentMembershipRequest(Guid ExternalIdentityId);

public static class ClinicalDepartmentEndpoints
{
    public static IEndpointRouteBuilder MapClinicalDepartmentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/v1/organizations/{organizationId:guid}/departments")
            .WithTags("Clinical departments").RequireAuthorization();
        group.MapGet("", ListAsync).RequireAuthorization(AuthorizationPolicies.DepartmentRead);
        group.MapGet("/my", MyDepartmentsAsync).RequireAuthorization(AuthorizationPolicies.DepartmentQueueRead);
        group.MapPost("", CreateAsync).RequireAuthorization(AuthorizationPolicies.DepartmentManage);
        group.MapGet("/{departmentId:guid}/memberships", ListMembershipsAsync).RequireAuthorization(AuthorizationPolicies.DepartmentRead);
        group.MapPost("/{departmentId:guid}/memberships", GrantMembershipAsync)
            .RequireAuthorization(AuthorizationPolicies.DepartmentManage);
        group.MapDelete("/{departmentId:guid}/memberships/{membershipId:guid}", RevokeMembershipAsync)
            .RequireAuthorization(AuthorizationPolicies.DepartmentManage);
        group.MapGet("/{departmentId:guid}/queue", QueueAsync)
            .RequireAuthorization(AuthorizationPolicies.DepartmentQueueRead);
        return endpoints;
    }

    private static bool TryBranch(HttpContext http, out Guid branchId) =>
        Guid.TryParse(http.Request.Headers["X-Branch-Id"].FirstOrDefault(), out branchId);

    private static async Task<Guid?> CurrentIdentityAsync(HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        var tenant = http.User.FindFirstValue("tid");
        var subject = http.User.FindFirstValue("oid");
        if (string.IsNullOrWhiteSpace(tenant) || string.IsNullOrWhiteSpace(subject)) return null;
        return await db.ExternalIdentities.Where(x => x.IssuerTenantId == tenant &&
            x.SubjectObjectId == subject && x.IsActive).Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
    }

    private static async Task AddAuditAsync(HttpContext http, VitaCoreDbContext db, Guid organizationId,
        Guid actorId, string action, string resourceType, Guid resourceId, CancellationToken ct)
    {
        db.AuditEvents.Add(new AuditEvent(actorId, organizationId, action, resourceType,
            resourceId.ToString(), "SUCCESS", http.TraceIdentifier));
        await Task.CompletedTask;
    }

    private static object Map(ClinicalDepartment x) => new
    {
        x.Id, x.OrganizationId, x.BranchId, x.DepartmentCode, x.DisplayName,
        x.IsActive, x.CreatedByIdentityId, x.CreatedAtUtc, x.UpdatedAtUtc
    };

    private static async Task<IResult> ListAsync(Guid organizationId, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var rows = await db.ClinicalDepartments.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch && x.IsActive)
            .OrderBy(x => x.DepartmentCode).Take(200).ToListAsync(ct);
        await AddAuditAsync(http, db, organizationId, actor.Value, "CLINICAL_DEPARTMENTS_ACCESSED",
            "ClinicalDepartment", Guid.Empty, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(rows.Select(Map));
    }

    private static async Task<IResult> MyDepartmentsAsync(Guid organizationId, HttpContext http,
        VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var rows = await (from membership in db.ClinicalDepartmentMemberships.AsNoTracking()
                          join department in db.ClinicalDepartments.AsNoTracking()
                              on membership.DepartmentId equals department.Id
                          where membership.OrganizationId == organizationId && membership.BranchId == branch &&
                              membership.ExternalIdentityId == actor.Value && membership.IsActive &&
                              department.OrganizationId == organizationId && department.BranchId == branch &&
                              department.IsActive
                          orderby department.DepartmentCode
                          select department).Take(200).ToListAsync(ct);
        await AddAuditAsync(http, db, organizationId, actor.Value, "MY_CLINICAL_DEPARTMENTS_ACCESSED",
            "ExternalIdentity", actor.Value, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(rows.Select(Map));
    }

    private static async Task<IResult> CreateAsync(Guid organizationId, CreateClinicalDepartmentRequest request,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        try
        {
            var row = new ClinicalDepartment(organizationId, branch, actor.Value,
                request.DepartmentCode, request.DisplayName);
            var exists = await db.ClinicalDepartments.AnyAsync(x => x.OrganizationId == organizationId &&
                x.BranchId == branch && x.DepartmentCode == row.DepartmentCode, ct);
            if (exists) return Results.Conflict(new { message = "Department code already exists in this branch." });
            db.ClinicalDepartments.Add(row);
            await AddAuditAsync(http, db, organizationId, actor.Value, "CLINICAL_DEPARTMENT_CREATED",
                "ClinicalDepartment", row.Id, ct);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/organizations/{organizationId}/departments/{row.Id}", Map(row));
        }
        catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["department"] = [ex.Message] }); }
    }

    private static async Task<IResult> ListMembershipsAsync(Guid organizationId, Guid departmentId,
        HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var departmentExists = await db.ClinicalDepartments.AnyAsync(x => x.Id == departmentId &&
            x.OrganizationId == organizationId && x.BranchId == branch, ct);
        if (!departmentExists) return Results.NotFound();
        var rows = await db.ClinicalDepartmentMemberships.AsNoTracking().Where(x =>
            x.OrganizationId == organizationId && x.BranchId == branch && x.DepartmentId == departmentId)
            .OrderBy(x => x.ExternalIdentityId).Take(500).Select(x => new
            {
                x.Id, x.DepartmentId, x.ExternalIdentityId, x.IsActive, x.GrantedByIdentityId,
                x.GrantedAtUtc, x.RevokedByIdentityId, x.RevokedAtUtc
            }).ToListAsync(ct);
        await AddAuditAsync(http, db, organizationId, actor.Value, "CLINICAL_DEPARTMENT_MEMBERSHIPS_ACCESSED",
            "ClinicalDepartment", departmentId, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(rows);
    }

    private static async Task<IResult> GrantMembershipAsync(Guid organizationId, Guid departmentId,
        GrantClinicalDepartmentMembershipRequest request, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var department = await db.ClinicalDepartments.SingleOrDefaultAsync(x => x.Id == departmentId &&
            x.OrganizationId == organizationId && x.BranchId == branch && x.IsActive, ct);
        if (department is null) return Results.NotFound();
        var targetIsBranchMember = await db.OrganizationMemberships.AnyAsync(m =>
            m.ExternalIdentityId == request.ExternalIdentityId && m.OrganizationId == organizationId && m.IsActive &&
            db.ExternalIdentities.Any(e => e.Id == request.ExternalIdentityId && e.IsActive) &&
            db.BranchMemberships.Any(bm => bm.OrganizationMembershipId == m.Id && bm.BranchId == branch && bm.IsActive), ct);
        if (!targetIsBranchMember) return Results.Forbid();
        var existing = await db.ClinicalDepartmentMemberships.SingleOrDefaultAsync(x =>
            x.DepartmentId == departmentId && x.ExternalIdentityId == request.ExternalIdentityId, ct);
        if (existing is not null)
        {
            if (existing.IsActive) return Results.Conflict(new { message = "Identity is already a department member." });
            existing.Reactivate(actor.Value);
            await AddAuditAsync(http, db, organizationId, actor.Value, "CLINICAL_DEPARTMENT_MEMBERSHIP_REACTIVATED",
                "ClinicalDepartmentMembership", existing.Id, ct);
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { existing.Id, existing.DepartmentId, existing.ExternalIdentityId, existing.IsActive, existing.GrantedAtUtc });
        }
        var row = new ClinicalDepartmentMembership(organizationId, branch, departmentId,
            request.ExternalIdentityId, actor.Value);
        db.ClinicalDepartmentMemberships.Add(row);
        await AddAuditAsync(http, db, organizationId, actor.Value, "CLINICAL_DEPARTMENT_MEMBERSHIP_GRANTED",
            "ClinicalDepartmentMembership", row.Id, ct);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/v1/organizations/{organizationId}/departments/{departmentId}/memberships/{row.Id}",
            new { row.Id, row.DepartmentId, row.ExternalIdentityId, row.IsActive, row.GrantedAtUtc });
    }

    private static async Task<IResult> RevokeMembershipAsync(Guid organizationId, Guid departmentId,
        Guid membershipId, HttpContext http, VitaCoreDbContext db, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var row = await db.ClinicalDepartmentMemberships.SingleOrDefaultAsync(x =>
            x.Id == membershipId && x.DepartmentId == departmentId && x.OrganizationId == organizationId &&
            x.BranchId == branch, ct);
        if (row is null) return Results.NotFound();
        try { row.Revoke(actor.Value); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        await AddAuditAsync(http, db, organizationId, actor.Value, "CLINICAL_DEPARTMENT_MEMBERSHIP_REVOKED",
            "ClinicalDepartmentMembership", row.Id, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { row.Id, row.DepartmentId, row.ExternalIdentityId, row.IsActive, row.RevokedAtUtc });
    }

    private static async Task<IResult> QueueAsync(Guid organizationId, Guid departmentId, HttpContext http,
        VitaCoreDbContext db, string? status, string? category, CancellationToken ct)
    {
        if (!TryBranch(http, out var branch)) return Results.Forbid();
        var actor = await CurrentIdentityAsync(http, db, ct);
        if (actor is null) return Results.Forbid();
        var department = await db.ClinicalDepartments.AsNoTracking().SingleOrDefaultAsync(x =>
            x.Id == departmentId && x.OrganizationId == organizationId && x.BranchId == branch && x.IsActive, ct);
        if (department is null) return Results.NotFound();
        var isMember = await db.ClinicalDepartmentMemberships.AnyAsync(x =>
            x.OrganizationId == organizationId && x.BranchId == branch && x.DepartmentId == departmentId &&
            x.ExternalIdentityId == actor.Value && x.IsActive, ct);
        if (!isMember) return Results.Forbid();
        var query = db.ClinicalOrders.AsNoTracking().Where(x => x.OrganizationId == organizationId &&
            x.BranchId == branch && x.DepartmentCode == department.DepartmentCode &&
            (x.StatusCode == ClinicalOrderStatuses.Submitted || x.StatusCode == ClinicalOrderStatuses.Accepted ||
             x.StatusCode == ClinicalOrderStatuses.InProgress));
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(x => x.StatusCode == status.Trim().ToUpperInvariant());
        if (!string.IsNullOrWhiteSpace(category)) query = query.Where(x => x.CategoryCode == category.Trim().ToUpperInvariant());
        var rows = await query.OrderByDescending(x => x.PriorityCode).ThenBy(x => x.CreatedAtUtc).Take(200)
            .Select(x => new
            {
                x.Id, x.PatientId, x.EncounterId, x.OrderNumber, x.CategoryCode, x.Display,
                x.PriorityCode, x.DepartmentCode, x.StatusCode, x.RequestedByIdentityId,
                x.AssignedToIdentityId, x.CreatedAtUtc, x.SubmittedAtUtc, x.AcceptedAtUtc,
                x.StartedAtUtc, x.Version
            }).ToListAsync(ct);
        await AddAuditAsync(http, db, organizationId, actor.Value, "CLINICAL_DEPARTMENT_QUEUE_ACCESSED",
            "ClinicalDepartment", departmentId, ct);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { department = Map(department), items = rows });
    }
}
