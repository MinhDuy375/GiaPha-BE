namespace LacVietGenealogy.Core.Entities;

public class AncestralHallHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid AncestralHallId { get; set; }
    public AncestralHall AncestralHall { get; set; } = null!;
    public Guid FamilyTreeId { get; set; }
    public int Year { get; set; }
    public string WorkDescription { get; set; } = string.Empty;
    public string? FundingSource { get; set; }
    public string? ResponsiblePerson { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
