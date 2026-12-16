namespace VitaCore.Application.Identity;
public interface ICurrentAccessResolver
{
    Task<AccessSnapshot?> ResolveAsync(string issuerTenantId,string subjectObjectId,CancellationToken cancellationToken);
}
