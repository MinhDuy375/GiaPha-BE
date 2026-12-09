namespace LacVietGenealogy.Core.Entities;

/// <summary>Một lần khóa sổ: mọi phiếu có ngày &lt;= CloseDate không được sửa / hủy.</summary>
public class FinancialPeriodClose
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }
    public DateTime CloseDate { get; set; }
    public string? Note { get; set; }
    /// <summary>JSON: số dư từng quỹ tại thời điểm chốt [{fundId, fundName, balance}].</summary>
    public string BalanceSnapshot { get; set; } = "[]";
    public DateTime ClosedAt { get; set; } = DateTime.UtcNow;
    public Guid? ClosedByUserId { get; set; }
    public string? ClosedByName { get; set; }
    public bool IsReopened { get; set; }
    public DateTime? ReopenedAt { get; set; }
    public Guid? ReopenedByUserId { get; set; }
    public string? ReopenedByName { get; set; }
    public string? ReopenReason { get; set; }
}
