using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using VitaCore.Domain.Auditing;
using VitaCore.Domain.Identity;
using VitaCore.Domain.Organizations;
using VitaCore.Infrastructure.Persistence;
namespace VitaCore.Api.Endpoints;
public sealed record TenantBootstrapRequest(string OrganizationName,string OrganizationSlug,string BranchName,string BranchCode);
public static class PlatformBootstrapEndpoints
{
    private static readonly (string Code,string Description)[] Permissions =
    [
        ("IDENTITY.USER_READ","Read organization users and memberships."),
        ("IDENTITY.USER_MANAGE","Create users, manage roles, activate memberships and grant branch access."),
        ("ORGANIZATION.READ","Read organization configuration."),
        ("ORGANIZATION.MANAGE","Manage organization configuration."),
        ("PATIENT.READ","Read patient records."),
        ("PATIENT.MANAGE","Manage patient records."),
        ("PATIENT.FAMILY_MANAGE","Create patient families and manage family membership."),
        ("PATIENT.REPRESENTATIVE_MANAGE","Grant and revoke explicit patient representative authority."),
        ("INSURANCE.MANAGE","Manage patient and family insurance coverage references."),
        ("CLINICAL.READ","Read clinical records."),
        ("CLINICAL.MANAGE","Manage clinical workflows."),
        ("ORDER.READ","Read clinical orders and department queues."),
        ("ORDER.CREATE","Create clinical orders."),
        ("ORDER.SUBMIT","Submit clinical orders."),
        ("ORDER.DEPARTMENT_ACCEPT","Assign, accept or reject department orders."),
        ("ORDER.DEPARTMENT_EXECUTE","Start and complete department orders."),
        ("ORDER.DEPARTMENT_REVIEW","Acknowledge current final results for the assigned department."),
        ("ADT.READ","View wards, beds and patient admissions."),
        ("ADT.MANAGE","Create admissions, transfer patients and complete discharge workflows."),
        ("BED.READ","View bed inventory and current bed status."),
        ("BED.MANAGE","Create beds and manage maintenance or reservation status."),
        ("HOUSEKEEPING.MANAGE","Complete bed cleaning and return beds to availability."),
        ("QUEUE.READ","View branch patient-flow queues and event history."),
        ("QUEUE.CHECK_IN","Check in patients for walk-in visits."),
        ("QUEUE.CALL_NEXT","Call the next waiting patient in an assigned department."),
        ("QUEUE.MANAGE","Start, pause, resume, complete or cancel queue entries."),
        ("QUEUE.TRIAGE","Change patient-flow priority with a documented reason."),
        ("ORDER.CANCEL","Cancel clinical orders."),
        ("ORDER.REPLACE","Create a replacement order linked to a prior order."),
        ("MEDICATION.SAFETY_REVIEW","Review medication safety assessments."),
        ("MEDICATION.AUTHORIZE","Authorize medication orders with verified prescriber privilege."),
        ("ALLERGY.READ","Read patient allergy statements."),
        ("ALLERGY.MANAGE","Record and correct patient allergy statements."),
        ("ALLERGY.VERIFY","Verify patient allergy statements after clinical review."),
        ("MEDICATION.RECONCILE","Read and record source-aware patient medication reconciliation."),
        ("MEDICATION.RECONCILE_REVIEW","Finalize medication reconciliation after an explicit clinical review."),
        ("DEPARTMENT.READ","Read branch clinical departments."),
        ("DEPARTMENT.MANAGE","Create departments and manage department memberships."),
        ("ORDER.DEPARTMENT_QUEUE_READ","Read orders assigned to a department of which the actor is an active member."),
        ("STAFF.READ","Read branch staff profiles."),
        ("STAFF.MANAGE","Create and manage staff profiles."),
        ("SHIFT.READ","Read shift templates and roster assignments."),
        ("SHIFT.MANAGE","Create shift templates and assign or cancel shifts."),
        ("ATTENDANCE.READ","Read branch attendance records."),
        ("ATTENDANCE.MANAGE","Record manual staff check-in and check-out."),
        ("WORKFORCE.LEAVE_REVIEW","Review leave requests submitted by other staff members."),
        ("ACCOUNT.READ","Read the branch chart of accounts and financial ledger."),
        ("ACCOUNT.MANAGE","Create and manage ledger accounts."),
        ("PERIOD.READ","Read fiscal periods and close status."),
        ("PERIOD.MANAGE","Create and close fiscal periods."),
        ("JOURNAL.READ","Read draft and posted journal entries."),
        ("JOURNAL.CREATE","Create balanced or draft journal entries."),
        ("JOURNAL.POST","Post balanced journals to an open fiscal period."),
        ("JOURNAL.REVERSE","Create an auditable reversing journal for a posted entry."),
        ("TRIAL_BALANCE.READ","Read the branch trial balance for a fiscal period."),
        ("PROCUREMENT.READ","Read vendor, requisition, purchase order and goods receipt records."),
        ("PROCUREMENT.MANAGE","Create branch vendor records."),
        ("VENDOR.REVIEW","Approve or block vendors after due diligence."),
        ("REQUISITION.CREATE","Create department purchase requisitions."),
        ("REQUISITION.SUBMIT","Submit draft purchase requisitions for review."),
        ("REQUISITION.REVIEW","Approve or reject submitted requisitions."),
        ("PURCHASE_ORDER.CREATE","Create purchase orders from approved requisitions."),
        ("PURCHASE_ORDER.ISSUE","Issue draft purchase orders to active vendors."),
        ("GOODS_RECEIPT.RECORD","Record partial or complete goods receipts against issued purchase orders."),
        ("SUPPLIER_INVOICE.READ","Read branch supplier invoices and their matching status."),
        ("SUPPLIER_INVOICE.CAPTURE","Capture and correct draft supplier invoices."),
        ("SUPPLIER_INVOICE.MATCH","Run purchase-order and goods-receipt invoice matching."),
        ("SUPPLIER_INVOICE.APPROVE","Approve fully matched supplier invoices independently."),
        ("SUPPLIER_INVOICE.JOURNAL_HANDOFF","Create a balanced draft accounting journal from an approved supplier invoice."),
        ("SUPPLIER_INVOICE.EXCEPTION_RESOLVE","Resolve eligible supplier invoice match exceptions with a reason."),
        
    ];
    public static IEndpointRouteBuilder MapPlatformBootstrapEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/v1/platform/bootstrap", BootstrapAsync)
            .WithTags("Platform provisioning").RequireAuthorization()
            .WithName("BootstrapFirstVitaCoreTenant");
        return endpoints;
    }
    private static async Task<IResult> BootstrapAsync(TenantBootstrapRequest request,HttpContext http,VitaCoreDbContext db,IConfiguration configuration,CancellationToken ct)
    {
        if(!configuration.GetValue<bool>("Bootstrap:Enabled")) return Results.NotFound();
        var configuredKey=configuration["Bootstrap:OneTimeKey"];
        var suppliedKey=http.Request.Headers["X-VitaCore-Bootstrap-Key"].FirstOrDefault();
        if(string.IsNullOrWhiteSpace(configuredKey)||configuredKey.Length<32||!FixedTimeEquals(configuredKey,suppliedKey)) return Results.Unauthorized();
        var tenantId=http.User.FindFirstValue("tid"); var subjectId=http.User.FindFirstValue("oid");
        if(string.IsNullOrWhiteSpace(tenantId)||string.IsNullOrWhiteSpace(subjectId)) return Results.Forbid();
        if(string.IsNullOrWhiteSpace(request.OrganizationName)||string.IsNullOrWhiteSpace(request.OrganizationSlug)||string.IsNullOrWhiteSpace(request.BranchName)||string.IsNullOrWhiteSpace(request.BranchCode)) return Results.ValidationProblem(new Dictionary<string,string[]>{{"request",["Organization and initial branch details are required."]}});
        await using var transaction=await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable,ct);
        if(await db.Organizations.AnyAsync(ct)) return Results.Conflict(new{message="Initial provisioning has already been completed."});
        var organization=new Organization(request.OrganizationName,request.OrganizationSlug);
        var branch=new Branch(organization.Id,request.BranchName,request.BranchCode);
        var identity=new ExternalIdentity(tenantId,subjectId,http.User.FindFirstValue("name"),http.User.FindFirstValue("preferred_username")??http.User.FindFirstValue("email"));
        var role=new Role(organization.Id,"ORGANIZATION_ADMIN","Organization Administrator");
        var platformOperator=new PlatformOperator(tenantId,subjectId);
        var permissionEntities=Permissions.Select(x=>new Permission(x.Code,x.Description)).ToArray();
        var membership=new OrganizationMembership(identity.Id,organization.Id,role.Id);
        var branchMembership=new BranchMembership(membership.Id,branch.Id);
        db.Organizations.Add(organization); db.Branches.Add(branch); db.ExternalIdentities.Add(identity); db.Roles.Add(role); db.PlatformOperators.Add(platformOperator);
        db.Permissions.AddRange(permissionEntities);
        db.RolePermissions.AddRange(permissionEntities.Select(x=>new RolePermission(role.Id,x.Id)));
        db.OrganizationMemberships.Add(membership); db.BranchMemberships.Add(branchMembership);
        db.AuditEvents.Add(new AuditEvent(identity.Id,organization.Id,"PLATFORM_OWNER_AND_TENANT_BOOTSTRAPPED","Organization",organization.Id.ToString(),"SUCCESS",http.TraceIdentifier));
        await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct);
        return Results.Created("/api/v1/identity/me",new{organizationId=organization.Id,branchId=branch.Id,role="ORGANIZATION_ADMIN",platformRole="PLATFORM_OWNER",message="Initial platform owner and tenant administrator provisioned. Disable Bootstrap:Enabled and remove the one-time key immediately."});
    }
    private static bool FixedTimeEquals(string expected,string? supplied)
    {
        if(string.IsNullOrEmpty(supplied)) return false;
        var expectedHash=SHA256.HashData(Encoding.UTF8.GetBytes(expected));
        var suppliedHash=SHA256.HashData(Encoding.UTF8.GetBytes(supplied));
        return CryptographicOperations.FixedTimeEquals(expectedHash,suppliedHash);
    }
}
