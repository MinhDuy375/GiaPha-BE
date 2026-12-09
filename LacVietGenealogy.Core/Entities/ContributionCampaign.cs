namespace LacVietGenealogy.Core.Entities;

/// <summary>Đợt thu / vận động đóng góp.</summary>
public class ContributionCampaign
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public Guid FundId { get; set; }
    public Fund Fund { get; set; } = null!;
    public DateTime StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    /// <summary>Mức đóng mỗi suất / mỗi hộ. Null = tự nguyện, không định mức.</summary>
    public long? AmountPerUnit { get; set; }
    public ContributionTargetType TargetType { get; set; }
    /// <summary>Chỉ áp dụng cho hậu duệ của thành viên này (theo chi/nhánh). Null = toàn họ.</summary>
    public Guid? BranchRootMemberId { get; set; }
    public Member? BranchRootMember { get; set; }
    public ContributionCampaignStatus Status { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Guid? CreatedByUserId { get; set; }
    public string? CreatedByName { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedByName { get; set; }

    public ICollection<ContributionPledge> Pledges { get; set; } = new List<ContributionPledge>();
}
