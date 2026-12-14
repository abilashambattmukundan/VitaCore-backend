using VitaCore.Domain.Common;
namespace VitaCore.Domain.Identity;
public sealed class Permission : Entity
{
    private Permission() { }
    public Permission(string code,string description) { if(string.IsNullOrWhiteSpace(code)) throw new ArgumentException("Code required.",nameof(code)); Code=code.Trim().ToUpperInvariant(); Description=description?.Trim()??string.Empty; }
    public string Code { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
}
