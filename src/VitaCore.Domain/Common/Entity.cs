namespace VitaCore.Domain.Common;

public abstract class Entity
{
    public Guid Id { get; protected set; } = Guid.NewGuid();
    public DateTimeOffset CreatedAtUtc { get; protected set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? UpdatedAtUtc { get; protected set; }
    public void MarkUpdated(DateTimeOffset? now = null) => UpdatedAtUtc = now ?? DateTimeOffset.UtcNow;
}
