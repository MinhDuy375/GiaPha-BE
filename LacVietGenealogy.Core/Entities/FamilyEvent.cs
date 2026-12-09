namespace LacVietGenealogy.Core.Entities;

public class FamilyEvent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FamilyTreeId { get; set; }
    public FamilyTree FamilyTree { get; set; } = null!;
    public Guid? MemberId { get; set; }
    public Member? Member { get; set; }
    public string Title { get; set; } = string.Empty;
    public string EventType { get; set; } = "EVT003";
    public DateTime EventDate { get; set; }
    /// <summary>Ngày kết thúc (tùy chọn) cho sự kiện kéo dài nhiều ngày.</summary>
    public DateTime? EndDate { get; set; }
    public string? Description { get; set; }
    public bool IsRecurringYearly { get; set; }
    public string? Location { get; set; }
    /// <summary>0 = không lặp, 1 = hàng tháng, 2 = hàng năm.</summary>
    public int RecurrenceType { get; set; }
    /// <summary>0 = theo lịch dương, 1 = theo lịch âm.</summary>
    public int CalendarType { get; set; }
    public int? LunarDay { get; set; }
    public int? LunarMonth { get; set; }
    public int? LunarYear { get; set; }
    public bool IsLunarLeapMonth { get; set; }
}
