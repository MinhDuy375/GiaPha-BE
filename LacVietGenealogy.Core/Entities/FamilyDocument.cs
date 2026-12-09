namespace LacVietGenealogy.Core.Entities;

/// <summary>Tư liệu dòng họ: file tải lên và/hoặc đường dẫn trực tuyến.</summary>
public class FamilyDocument
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    /// <summary>Tên file lưu trên đĩa (trong thư mục riêng, không public qua static files).</summary>
    public string? StoredFileName { get; set; }
    public string? FileName { get; set; }
    public string? ContentType { get; set; }
    public long? FileSize { get; set; }
    public string? ExternalUrl { get; set; }
    public bool IsPublic { get; set; }
    public string? CreatedByName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
