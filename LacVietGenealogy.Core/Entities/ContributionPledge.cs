namespace LacVietGenealogy.Core.Entities;

/// <summary>Một dòng nghĩa vụ đóng góp của thành viên (hoặc chủ hộ) trong một đợt thu.</summary>
public class ContributionPledge
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }
    public Guid CampaignId { get; set; }
    public ContributionCampaign Campaign { get; set; } = null!;
    public Guid MemberId { get; set; }
    public Member Member { get; set; } = null!;
    public long ExpectedAmount { get; set; }
    /// <summary>Tổng các phiếu thu hoàn tất gắn với dòng này (FinanceService tính lại).</summary>
    public long PaidAmount { get; set; }
    public ContributionPledgeStatus Status { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedByName { get; set; }
}
