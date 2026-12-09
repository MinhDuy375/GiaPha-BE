namespace LacVietGenealogy.Core.Entities;

/// <summary>Phiếu thu / phiếu chi của dòng họ (gộp một bảng, phân biệt bằng Type).</summary>
public class FinancialTransaction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }
    /// <summary>Mã phiếu tự sinh: PT-2026-0001 / PC-2026-0001.</summary>
    public string Code { get; set; } = string.Empty;
    public FinancialTransactionType Type { get; set; }
    public FinancialTransactionStatus Status { get; set; }

    public Guid FundId { get; set; }
    public Fund Fund { get; set; } = null!;

    public DateTime TransactionDate { get; set; }
    /// <summary>Ngày âm lịch quy đổi (ví dụ "15/3/2026" hoặc "15/3 nhuận/2026").</summary>
    public string? LunarDate { get; set; }

    /// <summary>Mã danh mục (master data FIN_IN cho thu, FIN_OUT cho chi).</summary>
    public string Category { get; set; } = string.Empty;
    public long Amount { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public string? Description { get; set; }

    /// <summary>Người nộp (phiếu thu) hoặc người nhận (phiếu chi) là thành viên trong gia phả.</summary>
    public Guid? MemberId { get; set; }
    public Member? Member { get; set; }
    /// <summary>Tên người nộp / nhận khi không phải thành viên (khách công đức...).</summary>
    public string? CounterpartyName { get; set; }
    public string? CounterpartyAddress { get; set; }

    public Guid? FamilyEventId { get; set; }
    public FamilyEvent? FamilyEvent { get; set; }
    public Guid? AncestralHallId { get; set; }
    public AncestralHall? AncestralHall { get; set; }
    public Guid? DeceasedProfileId { get; set; }
    public DeceasedProfile? DeceasedProfile { get; set; }
    public Guid? CampaignId { get; set; }
    public ContributionCampaign? Campaign { get; set; }
    public Guid? PledgeId { get; set; }
    public ContributionPledge? Pledge { get; set; }

    /// <summary>Phiếu điều chỉnh cho một phiếu thuộc kỳ đã khóa sổ.</summary>
    public bool IsAdjustment { get; set; }
    public Guid? AdjustsTransactionId { get; set; }
    public FinancialTransaction? AdjustsTransaction { get; set; }

    public string? RejectReason { get; set; }
    public string? CancelReason { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid? CreatedByUserId { get; set; }
    public string? CreatedByName { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public Guid? UpdatedByUserId { get; set; }
    public string? UpdatedByName { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public Guid? ApprovedByUserId { get; set; }
    public string? ApprovedByName { get; set; }
    public DateTime? CancelledAt { get; set; }
    public Guid? CancelledByUserId { get; set; }
    public string? CancelledByName { get; set; }

    public ICollection<FinancialAttachment> Attachments { get; set; } = new List<FinancialAttachment>();
}
