using VitaCore.Domain.Common;
namespace VitaCore.Domain.Auditing;
/// <summary>Append-only audit record; no update/delete use cases are exposed.</summary>
public sealed class AuditEvent : Entity
{
    private AuditEvent() { }
    public AuditEvent(Guid? actorIdentityId,Guid? organizationId,string action,string resourceType,string? resourceId,string outcome,string? correlationId) { if(string.IsNullOrWhiteSpace(action)||string.IsNullOrWhiteSpace(resourceType)||string.IsNullOrWhiteSpace(outcome)) throw new ArgumentException("Audit action, resource type and outcome are required."); ActorIdentityId=actorIdentityId; OrganizationId=organizationId; Action=action.Trim(); ResourceType=resourceType.Trim(); ResourceId=resourceId; Outcome=outcome.Trim(); CorrelationId=correlationId; }
    public Guid? ActorIdentityId { get; private set; }
    public Guid? OrganizationId { get; private set; }
    public string Action { get; private set; } = string.Empty;
    public string ResourceType { get; private set; } = string.Empty;
    public string? ResourceId { get; private set; }
    public string Outcome { get; private set; } = string.Empty;
    public string? CorrelationId { get; private set; }
}
