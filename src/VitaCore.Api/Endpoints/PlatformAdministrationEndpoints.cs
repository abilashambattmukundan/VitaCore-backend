using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VitaCore.Api.Identity;
using VitaCore.Domain.Auditing;
using VitaCore.Infrastructure.Persistence;
namespace VitaCore.Api.Endpoints;
public sealed record OrganizationStatusRequest(bool IsActive);
public static class PlatformAdministrationEndpoints
{
    public static IEndpointRouteBuilder MapPlatformAdministrationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group=endpoints.MapGroup("/api/v1/platform/organizations").WithTags("Platform administration").RequireAuthorization(PlatformAuthorizationPolicies.PlatformOwner);
        group.MapGet("/",ListOrganizationsAsync);
        group.MapPatch("/{organizationId:guid}/status",ChangeStatusAsync);
        return endpoints;
    }
    private static async Task<IResult> ListOrganizationsAsync(VitaCoreDbContext db,CancellationToken ct)
    {
        var organizations=await db.Organizations.AsNoTracking().OrderBy(x=>x.Name).Select(x=>new{x.Id,x.Name,x.Slug,x.IsActive,x.CreatedAtUtc}).ToListAsync(ct);
        return Results.Ok(organizations);
    }
    private static async Task<IResult> ChangeStatusAsync(Guid organizationId,OrganizationStatusRequest request,HttpContext http,VitaCoreDbContext db,CancellationToken ct)
    {
        var organization=await db.Organizations.SingleOrDefaultAsync(x=>x.Id==organizationId,ct);
        if(organization is null)return Results.NotFound();
        if(request.IsActive)organization.Activate();else organization.Deactivate();
        var operatorContext=http.Items[typeof(PlatformOperatorContext).FullName!] as PlatformOperatorContext;
        var actor=operatorContext is null?null:await db.ExternalIdentities.Where(x=>x.IssuerTenantId==operatorContext.IssuerTenantId&&x.SubjectObjectId==operatorContext.SubjectObjectId).Select(x=>(Guid?)x.Id).SingleOrDefaultAsync(ct);
        db.AuditEvents.Add(new AuditEvent(actor,organizationId,request.IsActive?"PLATFORM_TENANT_ACTIVATED":"PLATFORM_TENANT_SUSPENDED","Organization",organizationId.ToString(),"SUCCESS",http.TraceIdentifier));
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
}
