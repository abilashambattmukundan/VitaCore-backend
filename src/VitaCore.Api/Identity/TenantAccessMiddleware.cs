using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using VitaCore.Api.Identity;
using VitaCore.Application.Identity;
using VitaCore.Infrastructure.Persistence;
namespace VitaCore.Api.Identity;
public sealed class TenantAccessMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context,ICurrentAccessResolver resolver,VitaCoreDbContext db)
    {
        if(context.Request.Path.StartsWithSegments("/health")||context.Request.Path.StartsWithSegments("/openapi")){await next(context);return;}
        var isBootstrap=context.Request.Path.Value?.Equals("/api/v1/platform/bootstrap",StringComparison.OrdinalIgnoreCase)==true;
        if(context.User.Identity?.IsAuthenticated!=true){await next(context);return;}
        var tid=context.User.FindFirstValue("tid"); var oid=context.User.FindFirstValue("oid");
        if(string.IsNullOrWhiteSpace(tid)||string.IsNullOrWhiteSpace(oid)){await Results.Problem(statusCode:403,title:"Required identity claims are missing.",detail:"The validated token must include tid and oid claims.").ExecuteAsync(context);return;}
        var platformOperator=await db.PlatformOperators.AsNoTracking().SingleOrDefaultAsync(x=>x.IssuerTenantId==tid&&x.SubjectObjectId==oid&&x.IsActive,context.RequestAborted);
        if(platformOperator is not null)
            context.Items[typeof(PlatformOperatorContext).FullName!]=new PlatformOperatorContext(platformOperator.Id,platformOperator.IssuerTenantId,platformOperator.SubjectObjectId,platformOperator.RoleCode);
        var access=await resolver.ResolveAsync(tid,oid,context.RequestAborted);
        if(access is null||access.Organizations.Count==0)
        {
            if(isBootstrap){await next(context);return;}
            if(platformOperator is not null){await next(context);return;}
            await Results.Problem(statusCode:403,title:"No active VitaCore membership or platform operator access was found.").ExecuteAsync(context);return;
        }
        context.Items[typeof(AccessSnapshot).FullName!]=access;
        var orgRaw=context.Request.Headers["X-Organization-Id"].FirstOrDefault();
        if(!string.IsNullOrWhiteSpace(orgRaw)&&(!Guid.TryParse(orgRaw,out var orgId)||access.Organizations.All(x=>x.OrganizationId!=orgId))){await Results.Problem(statusCode:403,title:"Organization access denied.").ExecuteAsync(context);return;}
        var branchRaw=context.Request.Headers["X-Branch-Id"].FirstOrDefault();
        if(!string.IsNullOrWhiteSpace(branchRaw))
        {
            var organization=string.IsNullOrWhiteSpace(orgRaw)?(access.Organizations.Count==1?access.Organizations[0]:null):access.Organizations.Single(x=>x.OrganizationId==Guid.Parse(orgRaw));
            if(organization is null||!Guid.TryParse(branchRaw,out var branchId)||organization.Branches.All(x=>x.BranchId!=branchId)){await Results.Problem(statusCode:403,title:"Branch access denied.").ExecuteAsync(context);return;}
        }
        await next(context);
    }
}
