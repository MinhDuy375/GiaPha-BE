using LacVietGenealogy.API.Services;
using LacVietGenealogy.Core.Entities;
using LacVietGenealogy.Core.Interfaces;
using LacVietGenealogy.Infrastructure.Data;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LacVietGenealogy.API.Controllers;

[ApiController]
[Route("api/gallery")]
[Authorize]
public class GalleryController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ICurrentFamilyTreeService _familyTreeService;
    private readonly IFileStorage _storage;

    public GalleryController(AppDbContext context, ICurrentFamilyTreeService familyTreeService, IFileStorage storage)
    {
        _context = context;
        _familyTreeService = familyTreeService;
        _storage = storage;
    }

    [HttpGet]
    [Authorize(Policy = "gallery.view")]
    public async Task<IActionResult> GetImages()
    {
        // Ảnh của nhà thờ riêng tư chỉ hiện với người có quyền xem nhà thờ riêng tư.
        var canViewPrivateHalls = User.FindAll("permissions").Any(claim => claim.Value is "ancestral_hall.view" or "ancestral_hall.manage");
        return Ok(await _context.GalleryImages.Include(image => image.Member)
            .Where(image => image.AncestralHallId == null || canViewPrivateHalls || image.AncestralHall!.IsPublic)
            .OrderByDescending(image => image.CreatedAt).Select(image => new
        {
            image.Id,
            image.FileUrl,
            image.FileName,
            image.Caption,
            image.Notes,
            image.CreatedAt,
            image.MemberId,
            MemberName = image.Member == null ? null : image.Member.FullName,
            image.EventId,
            EventName = image.Event == null ? null : image.Event.Title,
            image.AncestralHallId,
            AncestralHallName = image.AncestralHall == null ? null : image.AncestralHall.Name,
            image.AlbumId,
            AlbumName = image.Album == null ? null : image.Album.Name
        }).ToListAsync());
    }

    /// <summary>Số ảnh đã dùng / hạn mức của dòng họ hiện tại.</summary>
    [HttpGet("quota")]
    public async Task<IActionResult> GetQuota() => Ok(await GalleryImageLimits.UsageAsync(_context, _familyTreeService.FamilyTreeId));

    [HttpPost]
    [Authorize(Policy = "gallery.manage")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> Upload(IFormFile file, [FromForm] string? caption, [FromForm] string? notes, [FromForm] Guid? memberId, [FromForm] Guid? eventId, [FromForm] Guid? ancestralHallId, [FromForm] Guid? albumId)
    {
        if (file == null || file.Length == 0) return BadRequest(new { message = "Vui lòng chọn ảnh." });
        if (!new[] { "image/jpeg", "image/png", "image/webp", "image/gif" }.Contains(file.ContentType, StringComparer.OrdinalIgnoreCase)) return BadRequest(new { message = "Định dạng ảnh không được hỗ trợ." });
        var treeId = _familyTreeService.FamilyTreeId;
        if (memberId.HasValue && !await _context.Members.AnyAsync(member => member.Id == memberId && member.FamilyTreeId == treeId)) return BadRequest(new { message = "Thành viên không thuộc cây hiện tại." });
        if (eventId.HasValue && !await _context.FamilyEvents.AnyAsync(item => item.Id == eventId && item.FamilyTreeId == treeId)) return BadRequest(new { message = "Sự kiện không thuộc cây hiện tại." });
        if (ancestralHallId.HasValue && !await _context.AncestralHalls.AnyAsync(item => item.Id == ancestralHallId && item.FamilyTreeId == treeId)) return BadRequest(new { message = "Nhà thờ không thuộc cây hiện tại." });
        if (albumId.HasValue && !await _context.GalleryAlbums.AnyAsync(item => item.Id == albumId)) return BadRequest(new { message = "Bộ ảnh không thuộc cây hiện tại." });
        if (albumId.HasValue && (eventId.HasValue || ancestralHallId.HasValue)) return BadRequest(new { message = "Ảnh sự kiện / nhà thờ họ không thể đưa vào bộ ảnh." });
        var limitError = await GalleryImageLimits.CheckAsync(_context, treeId, eventId);
        if (limitError != null) return BadRequest(new { message = limitError });
        var folder = Path.Combine("uploads", "gallery", treeId.ToString());
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var id = Guid.NewGuid();
        var fileName = $"{id}{extension}";
        await using (var stream = file.OpenReadStream()) await _storage.SaveAsync($"{folder.Replace('\\', '/')}/{fileName}", stream, file.ContentType, HttpContext.RequestAborted);
        var image = new GalleryImage { Id = id, FamilyTreeId = treeId, MemberId = memberId, EventId = eventId, AncestralHallId = ancestralHallId, AlbumId = albumId, FileName = file.FileName, FileUrl = $"/{folder.Replace('\\', '/')}/{fileName}", Caption = caption, Notes = notes };
        _context.GalleryImages.Add(image); await _context.SaveChangesAsync();
        return Ok(new { image.Id, image.FileUrl });
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = "gallery.manage")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var image = await _context.GalleryImages.FirstOrDefaultAsync(item => item.Id == id);
        if (image == null) return NotFound();
        _context.GalleryImages.Remove(image); await _context.SaveChangesAsync();
        return Ok(new { message = "Đã xóa ảnh." });
    }

    // ===== Bộ ảnh =====

    [HttpGet("albums")]
    [Authorize(Policy = "gallery.view")]
    public async Task<IActionResult> GetAlbums() => Ok(await _context.GalleryAlbums
        .OrderByDescending(album => album.CreatedAt)
        .Select(album => new { album.Id, album.Name, album.Description, album.CreatedAt, ImageCount = album.Images.Count })
        .ToListAsync());

    [HttpPost("albums")]
    [Authorize(Policy = "gallery.manage")]
    public async Task<IActionResult> CreateAlbum([FromBody] AlbumRequest request)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name)) return BadRequest(new { message = "Vui lòng nhập tên bộ ảnh." });
        var album = new GalleryAlbum { FamilyTreeId = _familyTreeService.FamilyTreeId, Name = name, Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim() };
        _context.GalleryAlbums.Add(album);
        await _context.SaveChangesAsync();
        return Ok(new { album.Id, album.Name, album.Description, album.CreatedAt, ImageCount = 0 });
    }

    [HttpPut("albums/{id:guid}")]
    [Authorize(Policy = "gallery.manage")]
    public async Task<IActionResult> UpdateAlbum(Guid id, [FromBody] AlbumRequest request)
    {
        var album = await _context.GalleryAlbums.FirstOrDefaultAsync(item => item.Id == id);
        if (album == null) return NotFound();
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name)) return BadRequest(new { message = "Vui lòng nhập tên bộ ảnh." });
        album.Name = name;
        album.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        await _context.SaveChangesAsync();
        return Ok(new { album.Id, album.Name, album.Description });
    }

    /// <summary>Xóa bộ ảnh; ảnh bên trong được giữ lại thành ảnh lẻ.</summary>
    [HttpDelete("albums/{id:guid}")]
    [Authorize(Policy = "gallery.manage")]
    public async Task<IActionResult> DeleteAlbum(Guid id)
    {
        var album = await _context.GalleryAlbums.Include(item => item.Images).FirstOrDefaultAsync(item => item.Id == id);
        if (album == null) return NotFound();
        foreach (var image in album.Images) image.AlbumId = null;
        _context.GalleryAlbums.Remove(album);
        await _context.SaveChangesAsync();
        return Ok(new { message = "Đã xóa bộ ảnh.", released = album.Images.Count });
    }

    /// <summary>Chuyển ảnh vào bộ ảnh (albumId = null: đưa ra thành ảnh lẻ). Không áp dụng cho ảnh sự kiện / nhà thờ họ.</summary>
    [HttpPost("move")]
    [Authorize(Policy = "gallery.manage")]
    public async Task<IActionResult> MoveImages([FromBody] MoveImagesRequest request)
    {
        var ids = request.ImageIds?.Distinct().ToList() ?? new List<Guid>();
        if (ids.Count == 0) return BadRequest(new { message = "Chưa chọn ảnh nào." });
        if (request.AlbumId.HasValue && !await _context.GalleryAlbums.AnyAsync(item => item.Id == request.AlbumId)) return BadRequest(new { message = "Bộ ảnh không tồn tại." });
        var images = await _context.GalleryImages.Where(image => ids.Contains(image.Id)).ToListAsync();
        if (images.Count != ids.Count) return BadRequest(new { message = "Có ảnh không tồn tại hoặc không thuộc dòng họ hiện tại." });
        if (images.Any(image => image.EventId != null || image.AncestralHallId != null))
            return BadRequest(new { message = "Ảnh sự kiện và ảnh nhà thờ họ nằm trong album riêng, không chuyển được." });
        foreach (var image in images) image.AlbumId = request.AlbumId;
        await _context.SaveChangesAsync();
        return Ok(new { moved = images.Count });
    }

    public class AlbumRequest
    {
        [MaxLength(255)] public string? Name { get; set; }
        [MaxLength(1000)] public string? Description { get; set; }
    }

    public class MoveImagesRequest
    {
        public List<Guid>? ImageIds { get; set; }
        public Guid? AlbumId { get; set; }
    }
}
