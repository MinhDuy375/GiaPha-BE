namespace LacVietGenealogy.Core.Entities;

public class DeceasedProfile
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }
    public Guid MemberId { get; set; }
    public Member Member { get; set; } = null!;
    public string? PosthumousTitle { get; set; }
    public string? Obituary { get; set; }
    public string? FinalWish { get; set; }
    public string? IncenseContactName { get; set; }
    public string? IncenseContactPhone { get; set; }
    public DateTime? IntermentDate { get; set; }
    public DateTime? ReintermentDate { get; set; }
    public string? GraveType { get; set; }
    public string? GraveStatus { get; set; }
    public string? Material { get; set; }
    public decimal? LengthMeters { get; set; }
    public decimal? WidthMeters { get; set; }
    public decimal? HeightMeters { get; set; }
    public string? Orientation { get; set; }
    public string? CemeteryName { get; set; }
    public string? CemeteryArea { get; set; }
    public string? RowName { get; set; }
    public string? LotName { get; set; }
    public string? GraveNumber { get; set; }
    public string? LocationName { get; set; }
    public string? Notes { get; set; }
    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }
    public Guid? UpdatedByUserId { get; set; }
    public string? UpdatedByName { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
}
