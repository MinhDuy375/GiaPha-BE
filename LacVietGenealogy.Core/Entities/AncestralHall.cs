namespace LacVietGenealogy.Core.Entities;

public class AncestralHall
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsPublic { get; set; }
    public string? Description { get; set; }
    public string? Address { get; set; }
    public string? MapUrl { get; set; }
    public string? ManagerName { get; set; }
    public Guid? ManagerMemberId { get; set; }
    public Member? ManagerMember { get; set; }
    public string? Distinction { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<AncestralHallHistory> Histories { get; set; } = new List<AncestralHallHistory>();
}
