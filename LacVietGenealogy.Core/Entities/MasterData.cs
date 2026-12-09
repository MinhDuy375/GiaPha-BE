namespace LacVietGenealogy.Core.Entities;

public class MasterData
{
    public ulong Id { get; set; }
    public string DataKey { get; set; } = string.Empty;
    public string TypeName { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string DataValue { get; set; } = string.Empty;
    public string? DataDescription { get; set; }
    public DateTime? DeletedAt { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
