using Microsoft.EntityFrameworkCore;
using VitaCore.Domain.Auditing;
using VitaCore.Domain.Identity;
using VitaCore.Domain.Organizations;
using VitaCore.Domain.Patients;
namespace VitaCore.Infrastructure.Persistence;
public sealed class VitaCoreDbContext(DbContextOptions<VitaCoreDbContext> options) : DbContext(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<ExternalIdentity> ExternalIdentities => Set<ExternalIdentity>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<OrganizationMembership> OrganizationMemberships => Set<OrganizationMembership>();
    public DbSet<BranchMembership> BranchMemberships => Set<BranchMembership>();
    public DbSet<PlatformOperator> PlatformOperators => Set<PlatformOperator>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<Patient> Patients => Set<Patient>();
    public DbSet<PatientConsent> PatientConsents => Set<PatientConsent>();
    protected override void OnModelCreating(ModelBuilder m)
    {
        m.HasDefaultSchema("vitacore");
        m.Entity<Organization>(b=>{b.ToTable("organizations");b.HasKey(x=>x.Id);b.Property(x=>x.Name).HasMaxLength(200).IsRequired();b.Property(x=>x.Slug).HasMaxLength(80).IsRequired();b.HasIndex(x=>x.Slug).IsUnique();});
        m.Entity<Branch>(b=>{b.ToTable("branches");b.HasKey(x=>x.Id);b.Property(x=>x.Name).HasMaxLength(200).IsRequired();b.Property(x=>x.Code).HasMaxLength(40).IsRequired();b.HasIndex(x=>new{x.OrganizationId,x.Code}).IsUnique();b.HasOne<Organization>().WithMany().HasForeignKey(x=>x.OrganizationId).OnDelete(DeleteBehavior.Restrict);});
        m.Entity<ExternalIdentity>(b=>{b.ToTable("external_identities");b.HasKey(x=>x.Id);b.Property(x=>x.IssuerTenantId).HasMaxLength(128).IsRequired();b.Property(x=>x.SubjectObjectId).HasMaxLength(128).IsRequired();b.Property(x=>x.DisplayName).HasMaxLength(200);b.Property(x=>x.Email).HasMaxLength(320);b.HasIndex(x=>new{x.IssuerTenantId,x.SubjectObjectId}).IsUnique();});
        m.Entity<Role>(b=>{b.ToTable("roles");b.HasKey(x=>x.Id);b.Property(x=>x.Code).HasMaxLength(80).IsRequired();b.Property(x=>x.Name).HasMaxLength(120).IsRequired();b.HasIndex(x=>new{x.OrganizationId,x.Code}).IsUnique();b.HasOne<Organization>().WithMany().HasForeignKey(x=>x.OrganizationId).OnDelete(DeleteBehavior.Restrict);});
        m.Entity<Permission>(b=>{b.ToTable("permissions");b.HasKey(x=>x.Id);b.Property(x=>x.Code).HasMaxLength(120).IsRequired();b.Property(x=>x.Description).HasMaxLength(300);b.HasIndex(x=>x.Code).IsUnique();});
        m.Entity<RolePermission>(b=>{b.ToTable("role_permissions");b.HasKey(x=>new{x.RoleId,x.PermissionId});b.HasOne<Role>().WithMany().HasForeignKey(x=>x.RoleId).OnDelete(DeleteBehavior.Cascade);b.HasOne<Permission>().WithMany().HasForeignKey(x=>x.PermissionId).OnDelete(DeleteBehavior.Restrict);});
        m.Entity<OrganizationMembership>(b=>{b.ToTable("organization_memberships");b.HasKey(x=>x.Id);b.HasIndex(x=>new{x.ExternalIdentityId,x.OrganizationId}).IsUnique();b.HasOne<ExternalIdentity>().WithMany().HasForeignKey(x=>x.ExternalIdentityId).OnDelete(DeleteBehavior.Restrict);b.HasOne<Organization>().WithMany().HasForeignKey(x=>x.OrganizationId).OnDelete(DeleteBehavior.Restrict);b.HasOne<Role>().WithMany().HasForeignKey(x=>x.RoleId).OnDelete(DeleteBehavior.Restrict);});
        m.Entity<BranchMembership>(b=>{b.ToTable("branch_memberships");b.HasKey(x=>x.Id);b.HasIndex(x=>new{x.OrganizationMembershipId,x.BranchId}).IsUnique();b.HasOne<OrganizationMembership>().WithMany().HasForeignKey(x=>x.OrganizationMembershipId).OnDelete(DeleteBehavior.Restrict);b.HasOne<Branch>().WithMany().HasForeignKey(x=>x.BranchId).OnDelete(DeleteBehavior.Restrict);});
        m.Entity<PlatformOperator>(b=>{b.ToTable("platform_operators");b.HasKey(x=>x.Id);b.Property(x=>x.IssuerTenantId).HasMaxLength(128).IsRequired();b.Property(x=>x.SubjectObjectId).HasMaxLength(128).IsRequired();b.Property(x=>x.RoleCode).HasMaxLength(60).IsRequired();b.HasIndex(x=>new{x.IssuerTenantId,x.SubjectObjectId}).IsUnique();});
        m.Entity<Patient>(b=>{b.ToTable("patients");b.HasKey(x=>x.Id);b.Property(x=>x.MedicalRecordNumber).HasMaxLength(40).IsRequired();b.Property(x=>x.GivenName).HasMaxLength(120).IsRequired();b.Property(x=>x.FamilyName).HasMaxLength(120).IsRequired();b.Property(x=>x.DateOfBirth).HasColumnType("date");b.Property(x=>x.PreferredName).HasMaxLength(120);b.Property(x=>x.Phone).HasMaxLength(40);b.Property(x=>x.Email).HasMaxLength(320);b.HasIndex(x=>new{x.OrganizationId,x.MedicalRecordNumber}).IsUnique();b.HasIndex(x=>new{x.OrganizationId,x.BranchId});b.HasIndex(x=>x.BranchId);b.HasOne<Organization>().WithMany().HasForeignKey(x=>x.OrganizationId).OnDelete(DeleteBehavior.Restrict);b.HasOne<Branch>().WithMany().HasForeignKey(x=>x.BranchId).OnDelete(DeleteBehavior.Restrict);});
        m.Entity<PatientConsent>(b=>{b.ToTable("patient_consents");b.HasKey(x=>x.Id);b.Property(x=>x.ScopeCode).HasMaxLength(100).IsRequired();b.Property(x=>x.PurposeCode).HasMaxLength(100).IsRequired();b.Property(x=>x.EvidenceReference).HasMaxLength(160);b.HasIndex(x=>new{x.OrganizationId,x.PatientId,x.ScopeCode,x.PurposeCode});b.HasIndex(x=>x.PatientId);b.HasOne<Patient>().WithMany().HasForeignKey(x=>x.PatientId).OnDelete(DeleteBehavior.Restrict);b.HasOne<Organization>().WithMany().HasForeignKey(x=>x.OrganizationId).OnDelete(DeleteBehavior.Restrict);});
        m.Entity<AuditEvent>(b=>{b.ToTable("audit_events");b.HasKey(x=>x.Id);b.Property(x=>x.Action).HasMaxLength(120).IsRequired();b.Property(x=>x.ResourceType).HasMaxLength(120).IsRequired();b.Property(x=>x.ResourceId).HasMaxLength(160);b.Property(x=>x.Outcome).HasMaxLength(40).IsRequired();b.Property(x=>x.CorrelationId).HasMaxLength(100);b.HasIndex(x=>new{x.OrganizationId,x.CreatedAtUtc});b.HasIndex(x=>x.ActorIdentityId);});
    }
}
