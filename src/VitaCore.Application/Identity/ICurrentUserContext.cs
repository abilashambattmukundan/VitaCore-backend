namespace VitaCore.Application.Identity;
public interface ICurrentUserContext
{
    AccessSnapshot? Access { get; }
    OrganizationAccess? SelectedOrganization { get; }
    BranchAccess? SelectedBranch { get; }
}
