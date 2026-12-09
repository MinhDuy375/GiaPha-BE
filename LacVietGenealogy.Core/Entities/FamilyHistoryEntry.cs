namespace LacVietGenealogy.Core.Entities;

/// <summary>Một mốc trong lịch sử dòng họ, hiển thị dạng timeline và sắp xếp được bằng kéo thả.</summary>
public class FamilyHistoryEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }
    public string? Title { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public string Content { get; set; } = string.Empty;
    public string? Location { get; set; }
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByName { get; set; }
    public string? UpdatedByName { get; set; }
    public ICollection<FamilyHistoryImage> Images { get; set; } = new List<FamilyHistoryImage>();
}
