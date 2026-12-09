using System.Security.Claims;
using LacVietGenealogy.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LacVietGenealogy.API.Controllers;

/// <summary>Thông báo dùng chung của ứng dụng (chuông thông báo), lọc theo dòng họ đang chọn qua global query filter.</summary>
[ApiController]
[Route("api/notifications")]
[Authorize]
public class NotificationController : ControllerBase
{
    private readonly AppDbContext _context;

    public NotificationController(AppDbContext context)
    {
        _context = context;
    }

    private Guid? CurrentUserId() =>
        Guid.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int limit = 30, CancellationToken ct = default)
    {
        var userId = CurrentUserId();
        if (userId == null || User.FindFirst("family_tree_id") == null) return Unauthorized();
        var items = await _context.Notifications.AsNoTracking()
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt)
            .Take(Math.Clamp(limit, 1, 100))
            .Select(n => new { n.Id, n.Type, n.Title, n.Body, n.Link, n.SourceId, n.CreatedAt, n.ReadAt })
            .ToListAsync(ct);
        var unreadCount = await _context.Notifications.CountAsync(n => n.UserId == userId && n.ReadAt == null, ct);
        return Ok(new { items, unreadCount });
    }

    [HttpPut("{id:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid id, CancellationToken ct)
    {
        var userId = CurrentUserId();
        if (userId == null || User.FindFirst("family_tree_id") == null) return Unauthorized();
        var now = DateTime.UtcNow;
        await _context.Notifications.Where(n => n.Id == id && n.UserId == userId && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), ct);
        return NoContent();
    }

    [HttpPut("read-all")]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        var userId = CurrentUserId();
        if (userId == null || User.FindFirst("family_tree_id") == null) return Unauthorized();
        var now = DateTime.UtcNow;
        await _context.Notifications.Where(n => n.UserId == userId && n.ReadAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, now), ct);
        return NoContent();
    }
}
