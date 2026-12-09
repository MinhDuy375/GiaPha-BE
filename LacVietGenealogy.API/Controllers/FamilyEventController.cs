using LacVietGenealogy.Core.Entities;
using LacVietGenealogy.Core.Interfaces;
using LacVietGenealogy.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LacVietGenealogy.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class FamilyEventController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ICurrentFamilyTreeService _familyTreeService;

    public FamilyEventController(AppDbContext context, ICurrentFamilyTreeService familyTreeService)
    {
        _context = context;
        _familyTreeService = familyTreeService;
    }

    [HttpGet]
    [Authorize(Policy = "event.view")]
    public async Task<IActionResult> GetEvents()
    {
        var events = await _context.FamilyEvents
            .Include(item => item.Member)
            .OrderBy(item => item.EventDate)
            .Select(item => new
            {
                item.Id,
                item.Title,
                item.EventType,
                item.EventDate,
                item.EndDate,
                item.Description,
                item.IsRecurringYearly,
                item.Location,
                item.RecurrenceType,
                item.CalendarType,
                item.LunarDay,
                item.LunarMonth,
                item.LunarYear,
                item.IsLunarLeapMonth,
                item.MemberId,
                MemberName = item.Member == null ? null : item.Member.FullName,
                MemberBirthDateLunar = item.Member == null ? null : item.Member.BirthDateLunar,
                MemberBirthLunarDay = item.Member == null ? null : item.Member.BirthLunarDay,
                MemberBirthLunarMonth = item.Member == null ? null : item.Member.BirthLunarMonth,
                MemberBirthLunarYear = item.Member == null ? null : item.Member.BirthLunarYear,
                MemberDeathDateLunar = item.Member == null ? null : item.Member.DeathDateLunar,
                MemberDeathLunarDay = item.Member == null ? null : item.Member.DeathLunarDay,
                MemberDeathLunarMonth = item.Member == null ? null : item.Member.DeathLunarMonth,
                MemberDeathLunarYear = item.Member == null ? null : item.Member.DeathLunarYear,
                Images = _context.GalleryImages.Where(image => image.EventId == item.Id).Select(image => new { image.Id, image.FileUrl, image.FileName, image.Caption, image.Notes }).ToList()
            })
            .ToListAsync();
        return Ok(events);
    }

    public class EventRequest
    {
        public Guid? MemberId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string EventType { get; set; } = "EVT003";
        public DateTime EventDate { get; set; }
        public DateTime? EndDate { get; set; }
        public string? Description { get; set; }
        public bool IsRecurringYearly { get; set; }
        public string? Location { get; set; }
        /// <summary>0 = không lặp, 1 = hàng tháng, 2 = hàng năm. Null: suy ra từ IsRecurringYearly (client cũ).</summary>
        public int? RecurrenceType { get; set; }
        /// <summary>0 = lịch dương, 1 = lịch âm.</summary>
        public int CalendarType { get; set; }
        public int? LunarDay { get; set; }
        public int? LunarMonth { get; set; }
        public int? LunarYear { get; set; }
        public bool IsLunarLeapMonth { get; set; }
    }

    [HttpPost]
    [Authorize(Policy = "event.manage")]
    public async Task<IActionResult> CreateEvent(EventRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title)) return BadRequest(new { message = "Tên sự kiện không được để trống." });
        if (request.EventDate == default) return BadRequest(new { message = "Ngày sự kiện không hợp lệ." });
        if (!await IsActiveEventType(request.EventType)) return BadRequest(new { message = "Loại sự kiện không hợp lệ." });
        var scheduleError = ValidateSchedule(request);
        if (scheduleError != null) return BadRequest(new { message = scheduleError });
        var familyTreeId = _familyTreeService.FamilyTreeId;
        if (request.MemberId.HasValue && !await _context.Members.AnyAsync(member => member.Id == request.MemberId && member.FamilyTreeId == familyTreeId))
            return BadRequest(new { message = "Thành viên không thuộc cây gia phả hiện tại." });
        var item = new FamilyEvent
        {
            FamilyTreeId = familyTreeId,
            MemberId = request.MemberId,
            Title = request.Title.Trim(),
            EventType = request.EventType,
            EventDate = request.EventDate.Date,
            Description = request.Description
        };
        ApplySchedule(item, request);
        _context.FamilyEvents.Add(item);
        await _context.SaveChangesAsync();
        return Ok(new { message = "Đã thêm sự kiện.", id = item.Id });
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = "event.manage")]
    public async Task<IActionResult> UpdateEvent(Guid id, EventRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Title) || request.EventDate == default)
            return BadRequest(new { message = "Tên và ngày sự kiện không được để trống." });
        var scheduleError = ValidateSchedule(request);
        if (scheduleError != null) return BadRequest(new { message = scheduleError });
        var familyTreeId = _familyTreeService.FamilyTreeId;
        var item = await _context.FamilyEvents.FirstOrDefaultAsync(eventItem => eventItem.Id == id);
        if (item == null) return NotFound();
        if (item.EventType != request.EventType && !await IsActiveEventType(request.EventType))
            return BadRequest(new { message = "Loại sự kiện không hợp lệ." });
        if (request.MemberId.HasValue && !await _context.Members.AnyAsync(member => member.Id == request.MemberId && member.FamilyTreeId == familyTreeId))
            return BadRequest(new { message = "Thành viên không thuộc cây gia phả hiện tại." });
        item.Title = request.Title.Trim(); item.EventType = request.EventType; item.EventDate = request.EventDate.Date;
        item.Description = request.Description; item.MemberId = request.MemberId;
        ApplySchedule(item, request);
        await _context.SaveChangesAsync();
        return Ok(new { message = "Đã cập nhật sự kiện." });
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = "event.manage")]
    public async Task<IActionResult> DeleteEvent(Guid id)
    {
        var item = await _context.FamilyEvents.FirstOrDefaultAsync(eventItem => eventItem.Id == id);
        if (item == null) return NotFound();
        _context.FamilyEvents.Remove(item);
        await _context.SaveChangesAsync();
        return Ok(new { message = "Đã xóa sự kiện." });
    }

    private static string? ValidateSchedule(EventRequest request)
    {
        var recurrence = request.RecurrenceType ?? (request.IsRecurringYearly ? 2 : 0);
        if (recurrence is < 0 or > 2) return "Kiểu lặp lại không hợp lệ.";
        if (request.CalendarType is < 0 or > 1) return "Loại lịch không hợp lệ.";
        if (request.EndDate.HasValue && request.EndDate.Value.Date < request.EventDate.Date) return "Ngày kết thúc không thể trước ngày bắt đầu.";
        if (request.Location?.Trim().Length > 500) return "Địa điểm tổ chức không được vượt quá 500 ký tự.";
        if (request.CalendarType == 1 && (request.LunarDay is null or < 1 or > 30 || request.LunarMonth is null or < 1 or > 12))
            return "Ngày âm lịch không hợp lệ.";
        return null;
    }

    private static void ApplySchedule(FamilyEvent item, EventRequest request)
    {
        item.RecurrenceType = request.RecurrenceType ?? (request.IsRecurringYearly ? 2 : 0);
        item.IsRecurringYearly = item.RecurrenceType == 2;
        item.CalendarType = request.CalendarType;
        item.EndDate = request.EndDate?.Date;
        item.Location = string.IsNullOrWhiteSpace(request.Location) ? null : request.Location.Trim();
        // Luôn lưu ngày âm tương ứng (client tính từ ngày dương) để hiển thị; chỉ dùng để lặp khi CalendarType = 1.
        item.LunarDay = request.LunarDay;
        item.LunarMonth = request.LunarMonth;
        item.LunarYear = request.LunarYear;
        item.IsLunarLeapMonth = request.IsLunarLeapMonth;
    }

    private async Task<bool> IsActiveEventType(string? eventType) =>
        !string.IsNullOrWhiteSpace(eventType) &&
        await _context.MasterData.AnyAsync(item => item.DataKey == "EVT" && item.DataValue == eventType && item.DeletedAt == null);
}
