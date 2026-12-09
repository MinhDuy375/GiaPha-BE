using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using LacVietGenealogy.Core.Entities;
using LacVietGenealogy.Core.Interfaces;
using LacVietGenealogy.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LacVietGenealogy.API.Controllers;

/// <summary>Lịch sử dòng họ dạng timeline: các mốc có ngày bắt đầu, ngày kết thúc và nội dung.</summary>
[ApiController]
[Route("api/family-history")]
[Authorize]
public sealed class FamilyHistoryController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ICurrentFamilyTreeService _familyTreeService;
    private readonly IFileStorage _storage;

    private const int MaxImages = 4;

    public FamilyHistoryController(AppDbContext context, ICurrentFamilyTreeService familyTreeService, IFileStorage storage)
    {
        _context = context;
        _familyTreeService = familyTreeService;
        _storage = storage;
    }

    public sealed record HistoryRequest
    {
        [StringLength(255)]
        public string? Title { get; init; }
        public DateTime StartDate { get; init; }
        public DateTime? EndDate { get; init; }
        [Required]
        public string Content { get; init; } = string.Empty;
        [StringLength(500)]
        public string? Location { get; init; }
    }

    public sealed record ReorderRequest
    {
        public List<Guid> Ids { get; init; } = new();
    }

    /// <summary>Danh sách nhẹ cho timeline: chỉ đoạn đầu nội dung, không kèm ảnh. Có search thì lọc theo tiêu đề, nội dung, địa điểm.</summary>
    [HttpGet]
    [Authorize(Policy = "family_history.view")]
    public async Task<IActionResult> GetEntries([FromQuery] string? search, CancellationToken cancellationToken)
    {
        var query = _context.FamilyHistoryEntries.AsNoTracking();
        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            query = query.Where(item => (item.Title != null && item.Title.Contains(term))
                || item.Content.Contains(term)
                || (item.Location != null && item.Location.Contains(term)));
        }
        var entries = await query
            .OrderBy(item => item.SortOrder)
            .ThenBy(item => item.StartDate)
            .Select(item => new
            {
                item.Id,
                item.Title,
                item.StartDate,
                item.EndDate,
                Snippet = item.Content.Length > 160 ? item.Content.Substring(0, 160) : item.Content,
                item.SortOrder,
                item.CreatedAt,
                item.CreatedByName,
                item.UpdatedAt,
                item.UpdatedByName
            })
            .ToListAsync(cancellationToken);
        return Ok(entries);
    }

    /// <summary>Thông tin đầy đủ của một sự kiện (nội dung, địa điểm, ảnh, người tạo / cập nhật) — chỉ tải khi mở chi tiết.</summary>
    [HttpGet("{id:guid}")]
    [Authorize(Policy = "family_history.view")]
    public async Task<IActionResult> GetEntry(Guid id, CancellationToken cancellationToken)
    {
        var entry = await _context.FamilyHistoryEntries
            .AsNoTracking()
            .Where(item => item.Id == id)
            .Select(item => new
            {
                item.Id,
                item.Title,
                item.StartDate,
                item.EndDate,
                item.Content,
                item.Location,
                item.SortOrder,
                item.CreatedAt,
                item.CreatedByName,
                item.UpdatedAt,
                item.UpdatedByName,
                Images = item.Images.OrderBy(image => image.SortOrder).Select(image => new { image.Id, image.FileUrl, image.FileName }).ToList()
            })
            .FirstOrDefaultAsync(cancellationToken);
        return entry == null ? NotFound() : Ok(entry);
    }

    [HttpPost]
    [Authorize(Policy = "family_history.manage")]
    public async Task<IActionResult> Create([FromBody] HistoryRequest request, CancellationToken cancellationToken)
    {
        var error = Validate(request);
        if (error != null) return BadRequest(new { message = error });

        var maxOrder = await _context.FamilyHistoryEntries.MaxAsync(item => (int?)item.SortOrder, cancellationToken) ?? 0;
        var entry = new FamilyHistoryEntry
        {
            FamilyTreeId = _familyTreeService.FamilyTreeId,
            SortOrder = maxOrder + 1,
            CreatedByName = await CurrentUserName(cancellationToken)
        };
        Apply(entry, request);
        _context.FamilyHistoryEntries.Add(entry);
        await _context.SaveChangesAsync(cancellationToken);
        return Ok(new { entry.Id });
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = "family_history.manage")]
    public async Task<IActionResult> Update(Guid id, [FromBody] HistoryRequest request, CancellationToken cancellationToken)
    {
        var error = Validate(request);
        if (error != null) return BadRequest(new { message = error });
        var entry = await _context.FamilyHistoryEntries.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (entry == null) return NotFound();
        Apply(entry, request);
        entry.UpdatedAt = DateTime.UtcNow;
        entry.UpdatedByName = await CurrentUserName(cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    /// <summary>Lưu thứ tự mới sau khi kéo thả: danh sách id theo thứ tự hiển thị.</summary>
    [HttpPut("reorder")]
    [Authorize(Policy = "family_history.manage")]
    public async Task<IActionResult> Reorder([FromBody] ReorderRequest request, CancellationToken cancellationToken)
    {
        var entries = await _context.FamilyHistoryEntries.ToListAsync(cancellationToken);
        var byId = entries.ToDictionary(item => item.Id);
        if (request.Ids.Count != entries.Count || request.Ids.Distinct().Count() != entries.Count || request.Ids.Any(id => !byId.ContainsKey(id)))
            return BadRequest(new { message = "Danh sách sắp xếp không khớp với dữ liệu hiện tại. Vui lòng tải lại trang." });
        for (var index = 0; index < request.Ids.Count; index++)
            byId[request.Ids[index]].SortOrder = index + 1;
        await _context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = "family_history.manage")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var entry = await _context.FamilyHistoryEntries.Include(item => item.Images).FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (entry == null) return NotFound();
        var files = entry.Images.Select(image => image.FileUrl).ToList();
        _context.FamilyHistoryEntries.Remove(entry);
        await _context.SaveChangesAsync(cancellationToken);
        foreach (var url in files) await DeleteFile(url);
        return NoContent();
    }

    /// <summary>Tải ảnh cho một mốc lịch sử (tối đa 4 ảnh mỗi mốc).</summary>
    [HttpPost("{id:guid}/images")]
    [Authorize(Policy = "family_history.manage")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> UploadImage(Guid id, IFormFile file, CancellationToken cancellationToken)
    {
        var entry = await _context.FamilyHistoryEntries.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (entry == null) return NotFound();
        if (file == null || file.Length == 0) return BadRequest(new { message = "Vui lòng chọn ảnh." });
        if (!new[] { "image/jpeg", "image/png", "image/webp", "image/gif" }.Contains(file.ContentType, StringComparer.OrdinalIgnoreCase))
            return BadRequest(new { message = "Định dạng ảnh không được hỗ trợ." });
        var count = await _context.FamilyHistoryImages.CountAsync(image => image.EntryId == id, cancellationToken);
        if (count >= MaxImages) return BadRequest(new { message = $"Mỗi sự kiện chỉ có tối đa {MaxImages} ảnh." });

        var folder = Path.Combine("uploads", "history", entry.FamilyTreeId.ToString());
        var imageId = Guid.NewGuid();
        var fileName = $"{imageId}{Path.GetExtension(file.FileName).ToLowerInvariant()}";
        await using (var stream = file.OpenReadStream())
            await _storage.SaveAsync($"{folder.Replace('\\', '/')}/{fileName}", stream, file.ContentType, cancellationToken);

        var maxOrder = await _context.FamilyHistoryImages.Where(image => image.EntryId == id).MaxAsync(image => (int?)image.SortOrder, cancellationToken) ?? 0;
        var image = new FamilyHistoryImage
        {
            Id = imageId,
            FamilyTreeId = entry.FamilyTreeId,
            EntryId = id,
            FileName = Path.GetFileName(file.FileName),
            FileUrl = $"/{folder.Replace('\\', '/')}/{fileName}",
            SortOrder = maxOrder + 1
        };
        _context.FamilyHistoryImages.Add(image);
        entry.UpdatedAt = DateTime.UtcNow;
        entry.UpdatedByName = await CurrentUserName(cancellationToken);
        await _context.SaveChangesAsync(cancellationToken);
        return Ok(new { image.Id, image.FileUrl, image.FileName });
    }

    [HttpDelete("{id:guid}/images/{imageId:guid}")]
    [Authorize(Policy = "family_history.manage")]
    public async Task<IActionResult> DeleteImage(Guid id, Guid imageId, CancellationToken cancellationToken)
    {
        var image = await _context.FamilyHistoryImages.FirstOrDefaultAsync(item => item.Id == imageId && item.EntryId == id, cancellationToken);
        if (image == null) return NotFound();
        var url = image.FileUrl;
        _context.FamilyHistoryImages.Remove(image);
        await _context.SaveChangesAsync(cancellationToken);
        await DeleteFile(url);
        return NoContent();
    }

    private async Task DeleteFile(string url)
    {
        try
        {
            await _storage.DeleteAsync(url);
        }
        catch (Exception) { /* ảnh mồ côi không ảnh hưởng dữ liệu */ }
    }

    private async Task<string?> CurrentUserName(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return null;
        return await _context.Users.Where(user => user.Id == userId).Select(user => user.FullName ?? user.Username).FirstOrDefaultAsync(cancellationToken);
    }

    private static string? Validate(HistoryRequest request)
    {
        if (request.StartDate == default) return "Vui lòng chọn ngày bắt đầu.";
        if (request.EndDate.HasValue && request.EndDate.Value.Date < request.StartDate.Date)
            return "Ngày kết thúc không thể trước ngày bắt đầu.";
        if (string.IsNullOrWhiteSpace(request.Content)) return "Nội dung không được để trống.";
        return null;
    }

    private static void Apply(FamilyHistoryEntry entry, HistoryRequest request)
    {
        entry.Title = string.IsNullOrWhiteSpace(request.Title) ? null : request.Title.Trim();
        entry.StartDate = request.StartDate.Date;
        entry.EndDate = request.EndDate?.Date;
        entry.Content = request.Content.Trim();
        entry.Location = string.IsNullOrWhiteSpace(request.Location) ? null : request.Location.Trim();
    }
}
