using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using VitaCore.Api.Endpoints;
using VitaCore.Api.Identity;
using VitaCore.Application.Identity;
using VitaCore.Infrastructure.Identity;
using VitaCore.Infrastructure.Persistence;
var builder=WebApplication.CreateBuilder(args);
builder.Services.AddProblemDetails();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserContext,HttpCurrentUserContext>();
builder.Services.AddScoped<ICurrentAccessResolver,CurrentAccessResolver>();
builder.Services.AddDbContext<VitaCoreDbContext>(options=>options.UseNpgsql(builder.Configuration.GetConnectionString("VitaCore")));
builder.Services.AddVitaCorePolicies();
builder.Services.AddPlatformPolicies();
var authority=builder.Configuration["Authentication:Authority"]; var audience=builder.Configuration["Authentication:Audience"];
if(!string.IsNullOrWhiteSpace(authority)&&!string.IsNullOrWhiteSpace(audience))
{
    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options=>{options.Authority=authority;options.Audience=audience;options.RequireHttpsMetadata=!builder.Environment.IsDevelopment();options.MapInboundClaims=false;});
}
else builder.Services.AddAuthentication();
builder.Services.AddOpenApi();
var origins=builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()??[];
if(origins.Length>0)builder.Services.AddCors(options=>options.AddDefaultPolicy(policy=>policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
var app=builder.Build();
if (app.Environment.IsEnvironment("Testing") || app.Environment.IsDevelopment()) app.UseDeveloperExceptionPage(); else app.UseExceptionHandler(); if(origins.Length>0)app.UseCors(); app.UseAuthentication(); app.UseMiddleware<TenantAccessMiddleware>(); app.UseAuthorization();
if(app.Environment.IsDevelopment())app.MapOpenApi();
app.MapGet("/health/live",()=>Results.Ok(new{status="Healthy"})).AllowAnonymous();
app.MapGet("/health/ready",async(VitaCoreDbContext db,CancellationToken ct)=>await db.Database.CanConnectAsync(ct)?Results.Ok(new{status="Ready"}):Results.Problem(statusCode:503,title:"Database unavailable.")).AllowAnonymous();
app.MapIdentityEndpoints(); app.MapPlatformBootstrapEndpoints(); app.MapOrganizationUserEndpoints(); app.MapPlatformAdministrationEndpoints(); app.MapPatientEndpoints(); app.MapPatientFamilyEndpoints(); app.Run();
public partial class Program { }
