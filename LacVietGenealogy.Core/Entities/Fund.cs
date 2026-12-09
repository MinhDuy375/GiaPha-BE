namespace LacVietGenealogy.Core.Entities;

/// <summary>Quỹ của dòng họ (thường niên, khuyến học, xây dựng, hiếu hỉ...). Số tiền tính bằng VND (số nguyên).</summary>
public class Fund
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public long OpeningBalance { get; set; }
    /// <summary>Số dư hiện tại = đầu kỳ + thu hoàn tất − chi hoàn tất. Chỉ FinanceService được cập nhật.</summary>
    public long CurrentBalance { get; set; }
    /// <summary>Phiếu chi có số tiền lớn hơn hạn mức này phải qua bước chờ duyệt. Null = không cần duyệt.</summary>
    public long? ApprovalThreshold { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid? CreatedByUserId { get; set; }
    public string? CreatedByName { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public Guid? UpdatedByUserId { get; set; }
    public string? UpdatedByName { get; set; }
}
