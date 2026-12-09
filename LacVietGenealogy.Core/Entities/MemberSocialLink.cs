namespace LacVietGenealogy.Core.Entities;

/// <summary>Tài khoản mạng xã hội của thành viên. Platform là DataValue của Master Data "SOCIAL".</summary>
public class MemberSocialLink
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }
    public Guid MemberId { get; set; }
    public Member Member { get; set; } = null!;
    public string Platform { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public int SortOrder { get; set; }
}
