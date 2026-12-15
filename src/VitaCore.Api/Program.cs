using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using VitaCore.Application.Clinical;
using VitaCore.Api.Endpoints;
using VitaCore.Api.Identity;
using VitaCore.Application.Identity;
using VitaCore.Infrastructure.Identity;
using VitaCore.Infrastructure.Clinical;
using VitaCore.Infrastructure.Persistence;
var builder=WebApplication.CreateBuilder(args);
builder.Services.AddProblemDetails();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserContext,HttpCurrentUserContext>();
builder.Services.AddScoped<ICurrentAccessResolver,CurrentAccessResolver>();
builder.Services.TryAddScoped<IMedicationSafetyAssessmentProvider,UnavailableMedicationSafetyAssessmentProvider>();
builder.Services.TryAddScoped<IPrescriberPrivilegeVerifier,UnavailablePrescriberPrivilegeVerifier>();
builder.Services.AddDbContext<VitaCoreDbContext>(options=>options.UseNpgsql(builder.Configuration.GetConnectionString("VitaCore")));
builder.Services.AddVitaCorePolicies();
builder.Services.AddPlatformPolicies();
var authority=builder.Configuration["Authentication:Authority"]; var audience=builder.Configuration["Authentication:Audience"];
if(string.IsNullOrWhiteSpace(authority)||string.IsNullOrWhiteSpace(audience))
{
    if(!builder.Environment.IsEnvironment("Testing"))
        throw new InvalidOperationException("Authentication:Authority and Authentication:Audience must be configured. VitaCore does not support an unauthenticated development bypass.");
    builder.Services.AddAuthentication();
}
else
{
    if(!Uri.TryCreate(authority,UriKind.Absolute,out var authorityUri) ||
       (!builder.Environment.IsDevelopment() && authorityUri.Scheme!=Uri.UriSchemeHttps))
        throw new InvalidOperationException("Authentication:Authority must be an absolute HTTPS issuer URL outside Development.");
    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options=>
    {
        options.Authority=authority;
        options.Audience=audience;
        options.RequireHttpsMetadata=!builder.Environment.IsDevelopment();
        options.MapInboundClaims=false;
        options.TokenValidationParameters=new TokenValidationParameters
        {
            ValidateIssuer=true, ValidateAudience=true, ValidateLifetime=true, ValidateIssuerSigningKey=true,
            ClockSkew=TimeSpan.FromMinutes(2), NameClaimType="name"
        };
    });
}
builder.Services.AddOpenApi();
var origins=builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()??[];
if(origins.Length>0)builder.Services.AddCors(options=>options.AddDefaultPolicy(policy=>policy.WithOrigins(origins).WithHeaders("Authorization","Content-Type","X-Organization-Id","X-Branch-Id","X-VitaCore-Bootstrap-Key","Idempotency-Key").WithMethods("GET","POST","PUT","PATCH","DELETE","OPTIONS").AllowCredentials()));
var app=builder.Build();
app.UseExceptionHandler(); if(origins.Length>0)app.UseCors(); app.UseAuthentication(); app.UseMiddleware<TenantAccessMiddleware>(); app.UseAuthorization();
if(app.Environment.IsDevelopment())app.MapOpenApi();
app.MapGet("/health/live",()=>Results.Ok(new{status="Healthy"})).AllowAnonymous();
app.MapGet("/health/ready",async(VitaCoreDbContext db,CancellationToken ct)=>await db.Database.CanConnectAsync(ct)?Results.Ok(new{status="Ready"}):Results.Problem(statusCode:503,title:"Database unavailable.")).AllowAnonymous();
app.MapIdentityEndpoints(); app.MapPlatformBootstrapEndpoints(); app.MapOrganizationUserEndpoints(); app.MapPlatformAdministrationEndpoints(); app.MapPatientEndpoints(); app.MapPatientFamilyEndpoints(); app.MapClinicalEndpoints(); app.MapClinicalOrderEndpoints();
app.MapAdmissionEndpoints();
app.MapPatientFlowQueueEndpoints(); app.MapWorkforceEndpoints(); app.MapAccountingEndpoints(); app.MapProcurementEndpoints(); app.MapPatientMedicationSafetyEndpoints(); app.MapClinicalDepartmentEndpoints(); app.MapClinicalOrderResultEndpoints(); app.Run();
public partial class Program { }