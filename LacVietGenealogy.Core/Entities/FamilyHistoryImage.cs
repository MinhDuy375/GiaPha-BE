namespace LacVietGenealogy.Core.Entities;

/// <summary>Ảnh của một mốc lịch sử dòng họ (tối đa 4 ảnh mỗi mốc), chỉ hiện trong chi tiết sự kiện.</summary>
public class FamilyHistoryImage
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }
    public Guid EntryId { get; set; }
    public FamilyHistoryEntry Entry { get; set; } = null!;
    public string FileUrl { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
