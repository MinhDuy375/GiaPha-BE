namespace LacVietGenealogy.Core.Entities;

/// <summary>Một mốc trong sự nghiệp của thành viên (hiển thị dạng timeline).</summary>
public class MemberCareer
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }
    public Guid MemberId { get; set; }
    public Member Member { get; set; } = null!;
    /// <summary>Loại mốc: DataValue của Master Data "CAREER" (event / education / work).</summary>
    public string Type { get; set; } = "work";
    public string Title { get; set; } = string.Empty;
    public string? Organization { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
