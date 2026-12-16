namespace VitaCore.Domain.Identity;
public sealed class RolePermission
{
    private RolePermission() { }
    public RolePermission(Guid roleId,Guid permissionId) { RoleId=roleId; PermissionId=permissionId; }
    public Guid RoleId { get; private set; }
    public Guid PermissionId { get; private set; }
}
