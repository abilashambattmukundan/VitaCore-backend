namespace VitaCore.Application.Identity;
public sealed record AccessSnapshot(Guid IdentityId,string IssuerTenantId,string SubjectObjectId,string? DisplayName,string? Email,IReadOnlyList<OrganizationAccess> Organizations);
public sealed record OrganizationAccess(Guid OrganizationId,string OrganizationName,string OrganizationSlug,Guid MembershipId,Guid RoleId,string RoleCode,string RoleName,IReadOnlyList<string> Permissions,IReadOnlyList<BranchAccess> Branches);
public sealed record BranchAccess(Guid BranchId,string Name,string Code);
