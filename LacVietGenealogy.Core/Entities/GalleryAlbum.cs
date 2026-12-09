namespace LacVietGenealogy.Core.Entities;

/// <summary>Bộ ảnh do người dùng tự tạo trong Thư viện dòng họ, gom các ảnh lẻ lại với nhau.</summary>
public class GalleryAlbum
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }
    public FamilyTree FamilyTree { get; set; } = null!;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<GalleryImage> Images { get; set; } = new List<GalleryImage>();
}
