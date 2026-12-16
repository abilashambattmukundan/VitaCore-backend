namespace VitaCore.Application.Identity;

public sealed record IdentityMeResponse(
    Guid IdentityId,
    string IssuerTenantId,
    string? DisplayName,
    string? Email,
    IReadOnlyList<IdentityOrganizationResponse> Organizations,
    Guid? SelectedOrganizationId,
    Guid? SelectedBranchId);

public sealed record IdentityOrganizationResponse(
    Guid OrganizationId,
    string Name,
    string Slug,
    Guid MembershipId,
    string RoleCode,
    string RoleName,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<IdentityBranchResponse> Branches);

public sealed record IdentityBranchResponse(Guid BranchId,string Name,string Code);
