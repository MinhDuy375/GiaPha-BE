namespace LacVietGenealogy.Core.Entities;

/// <summary>Ảnh biên lai / chứng từ của phiếu thu chi. File lưu riêng tư trong App_Data/finance/&lt;familyTreeId&gt;.</summary>
public class FinancialAttachment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }
    public Guid TransactionId { get; set; }
    public FinancialTransaction Transaction { get; set; } = null!;
    public string StoredFileName { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/octet-stream";
    public long FileSize { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByName { get; set; }
}
