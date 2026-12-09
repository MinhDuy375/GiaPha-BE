using LacVietGenealogy.API.Services;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using LacVietGenealogy.Core.Entities;
using LacVietGenealogy.Core.Interfaces;
using LacVietGenealogy.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LacVietGenealogy.API.Controllers;

[ApiController]
[Route("api/ancestral-halls")]
[Authorize]
public sealed class AncestralHallController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly ICurrentFamilyTreeService _familyTreeService;
    private readonly IFileStorage _storage;

    public AncestralHallController(AppDbContext context, ICurrentFamilyTreeService familyTreeService, IFileStorage storage)
    {
        _context = context;
        _familyTreeService = familyTreeService;
        _storage = storage;
    }

    /// <summary>Returns public halls and, for authorized users, private halls in the current family tree.</summary>
    [HttpGet]
    public async Task<IActionResult> GetHalls([FromQuery] string? search, [FromQuery] string? visibility, CancellationToken cancellationToken)
    {
        var query = CurrentTreeHalls();
        if (!CanViewPrivateHalls())
            query = query.Where(hall => hall.IsPublic);
        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(hall => hall.Name.Contains(search) || (hall.Address != null && hall.Address.Contains(search)));
        if (visibility == "public")
            query = query.Where(hall => hall.IsPublic);
        else if (visibility == "private")
            query = query.Where(hall => !hall.IsPublic);

        var halls = await query
            .OrderBy(hall => hall.Name)
            .Select(hall => new
            {
                hall.Id,
                hall.Name,
                hall.IsPublic,
                hall.Address,
                hall.MapUrl,
                hall.ManagerName,
                ManagerMemberName = hall.ManagerMember == null ? null : hall.ManagerMember.FullName,
                hall.Distinction,
                HistoryCount = hall.Histories.Count,
                ImageCount = _context.GalleryImages.Count(image => image.AncestralHallId == hall.Id),
                CoverImageUrl = _context.GalleryImages
                    .Where(image => image.AncestralHallId == hall.Id)
                    .OrderByDescending(image => image.CreatedAt)
                    .Select(image => image.FileUrl)
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        return Ok(halls);
    }

    /// <summary>Returns one hall, including its construction and repair history.</summary>
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetHall(Guid id, CancellationToken cancellationToken)
    {
        var hall = await CurrentTreeHalls()
            .AsNoTracking()
            .Include(item => item.ManagerMember)
            .Include(item => item.Histories)
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (hall == null || (!hall.IsPublic && !CanViewPrivateHalls()))
            return NotFound();

        var images = await _context.GalleryImages
            .AsNoTracking()
            .Where(image => image.AncestralHallId == hall.Id)
            .OrderByDescending(image => image.CreatedAt)
            .Select(image => new { image.Id, image.FileUrl, image.FileName, image.Caption, image.Notes, image.CreatedAt })
            .ToListAsync(cancellationToken);

        return Ok(new
        {
            Images = images,
            hall.Id,
            hall.Name,
            hall.IsPublic,
            hall.Description,
            hall.Address,
            hall.MapUrl,
            hall.ManagerName,
            ManagerMemberId = CanViewPrivateHalls() ? hall.ManagerMemberId : null,
            ManagerMemberName = hall.ManagerMember?.FullName,
            hall.Distinction,
            Notes = CanViewPrivateHalls() ? hall.Notes : null,
            Histories = hall.Histories
                .OrderByDescending(history => history.Year)
                .ThenBy(history => history.WorkDescription)
                .Select(history => new
                {
                    history.Id,
                    history.Year,
                    history.WorkDescription,
                    history.FundingSource,
                    history.ResponsiblePerson
                })
        });
    }

    /// <summary>Returns a single construction or repair entry.</summary>
    [HttpGet("{id:guid}/history/{historyId:guid}")]
    public async Task<IActionResult> GetHistory(Guid id, Guid historyId, CancellationToken cancellationToken)
    {
        var hall = await CurrentTreeHalls()
            .Where(item => item.Id == id)
            .Select(item => new { item.Id, item.IsPublic })
            .FirstOrDefaultAsync(cancellationToken);
        if (hall == null || (!hall.IsPublic && !CanViewPrivateHalls()))
            return NotFound();

        var history = await _context.AncestralHallHistories
            .Where(item => item.AncestralHallId == id)
            .Where(item => item.Id == historyId)
            .Select(item => new
            {
                item.Id,
                item.Year,
                item.WorkDescription,
                item.FundingSource,
                item.ResponsiblePerson
            })
            .FirstOrDefaultAsync(cancellationToken);
        return history == null ? NotFound() : Ok(history);
    }

    /// <summary>Lists family members available for the hall manager selector.</summary>
    [HttpGet("members")]
    [Authorize(Policy = "ancestral_hall.manage")]
    public async Task<IActionResult> GetMembers(CancellationToken cancellationToken)
    {
        var treeId = _familyTreeService.FamilyTreeId;
        var members = await _context.Members
            .AsNoTracking()
            .Where(member => member.FamilyTreeId == treeId)
            .OrderBy(member => member.GenerationLevel)
            .ThenBy(member => member.FullName)
            .Select(member => new { member.Id, member.FullName, member.GenerationLevel })
            .ToListAsync(cancellationToken);
        return Ok(members);
    }

    /// <summary>Creates a hall in the current family tree.</summary>
    [HttpPost]
    [Authorize(Policy = "ancestral_hall.manage")]
    public async Task<IActionResult> CreateHall([FromBody] HallRequest request, CancellationToken cancellationToken)
    {
        var validation = await ValidateHallRequest(request, cancellationToken);
        if (validation != null)
            return BadRequest(new { message = validation });

        var hall = new AncestralHall { FamilyTreeId = _familyTreeService.FamilyTreeId };
        ApplyRequest(hall, request);
        _context.AncestralHalls.Add(hall);
        await _context.SaveChangesAsync(cancellationToken);

        return CreatedAtAction(nameof(GetHall), new { id = hall.Id }, new { hall.Id });
    }

    /// <summary>Updates a hall in the current family tree.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = "ancestral_hall.manage")]
    public async Task<IActionResult> UpdateHall(Guid id, [FromBody] HallRequest request, CancellationToken cancellationToken)
    {
        var hall = await CurrentTreeHalls().FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (hall == null)
            return NotFound();

        var validation = await ValidateHallRequest(request, cancellationToken);
        if (validation != null)
            return BadRequest(new { message = validation });

        ApplyRequest(hall, request);
        hall.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    /// <summary>Deletes a hall and its associated construction history.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = "ancestral_hall.manage")]
    public async Task<IActionResult> DeleteHall(Guid id, CancellationToken cancellationToken)
    {
        var hall = await CurrentTreeHalls().FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (hall == null)
            return NotFound();

        _context.AncestralHalls.Remove(hall);
        await _context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Tải ảnh nhà thờ. Ảnh được lưu vào thư viện dòng họ (GalleryImage gắn AncestralHallId)
    /// nên tự xuất hiện thành album của nhà thờ trong "Thư viện dòng họ".
    /// </summary>
    [HttpPost("{id:guid}/images")]
    [Authorize(Policy = "ancestral_hall.manage")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> UploadImage(Guid id, IFormFile file, [FromForm] string? caption, CancellationToken cancellationToken)
    {
        var hall = await CurrentTreeHalls().FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (hall == null) return NotFound();
        if (file == null || file.Length == 0) return BadRequest(new { message = "Vui lòng chọn ảnh." });
        if (!new[] { "image/jpeg", "image/png", "image/webp", "image/gif" }.Contains(file.ContentType, StringComparer.OrdinalIgnoreCase))
            return BadRequest(new { message = "Định dạng ảnh không được hỗ trợ." });
        var limitError = await GalleryImageLimits.CheckAsync(_context, hall.FamilyTreeId, cancellationToken: cancellationToken);
        if (limitError != null) return BadRequest(new { message = limitError });

        var folder = Path.Combine("uploads", "gallery", hall.FamilyTreeId.ToString());
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var imageId = Guid.NewGuid();
        var fileName = $"{imageId}{extension}";
        await using (var stream = file.OpenReadStream())
            await _storage.SaveAsync($"{folder.Replace('\\', '/')}/{fileName}", stream, file.ContentType, cancellationToken);

        var image = new GalleryImage
        {
            Id = imageId,
            FamilyTreeId = hall.FamilyTreeId,
            AncestralHallId = hall.Id,
            FileName = Path.GetFileName(file.FileName),
            FileUrl = $"/{folder.Replace('\\', '/')}/{fileName}",
            Caption = string.IsNullOrWhiteSpace(caption) ? hall.Name : caption.Trim()
        };
        _context.GalleryImages.Add(image);
        await _context.SaveChangesAsync(cancellationToken);
        return Ok(new { image.Id, image.FileUrl, image.Caption });
    }

    [HttpDelete("{id:guid}/images/{imageId:guid}")]
    [Authorize(Policy = "ancestral_hall.manage")]
    public async Task<IActionResult> DeleteImage(Guid id, Guid imageId, CancellationToken cancellationToken)
    {
        var image = await _context.GalleryImages.FirstOrDefaultAsync(item => item.Id == imageId && item.AncestralHallId == id, cancellationToken);
        if (image == null) return NotFound();
        _context.GalleryImages.Remove(image);
        await _context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    /// <summary>Adds a construction or repair entry to a hall.</summary>
    [HttpPost("{id:guid}/history")]
    [Authorize(Policy = "ancestral_hall.manage")]
    public async Task<IActionResult> CreateHistory(Guid id, [FromBody] HallHistoryRequest request, CancellationToken cancellationToken)
    {
        var hall = await CurrentTreeHalls().FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (hall == null)
            return NotFound();
        if (string.IsNullOrWhiteSpace(request.WorkDescription))
            return BadRequest(new { message = "Hạng mục xây dựng hoặc sửa chữa không được để trống." });

        var history = new AncestralHallHistory
        {
            AncestralHallId = hall.Id,
            FamilyTreeId = hall.FamilyTreeId,
            Year = request.Year,
            WorkDescription = request.WorkDescription.Trim(),
            FundingSource = Normalize(request.FundingSource),
            ResponsiblePerson = Normalize(request.ResponsiblePerson)
        };
        _context.AncestralHallHistories.Add(history);
        await _context.SaveChangesAsync(cancellationToken);
        return CreatedAtAction(nameof(GetHistory), new { id, historyId = history.Id }, new { history.Id });
    }

    /// <summary>Updates a construction or repair entry.</summary>
    [HttpPut("{id:guid}/history/{historyId:guid}")]
    [Authorize(Policy = "ancestral_hall.manage")]
    public async Task<IActionResult> UpdateHistory(Guid id, Guid historyId, [FromBody] HallHistoryRequest request, CancellationToken cancellationToken)
    {
        var history = await _context.AncestralHallHistories
            .FirstOrDefaultAsync(item =>
                item.Id == historyId &&
                item.AncestralHallId == id &&
                item.FamilyTreeId == _familyTreeService.FamilyTreeId,
                cancellationToken);
        if (history == null)
            return NotFound();
        if (string.IsNullOrWhiteSpace(request.WorkDescription))
            return BadRequest(new { message = "Hạng mục xây dựng hoặc sửa chữa không được để trống." });

        history.Year = request.Year;
        history.WorkDescription = request.WorkDescription.Trim();
        history.FundingSource = Normalize(request.FundingSource);
        history.ResponsiblePerson = Normalize(request.ResponsiblePerson);
        await _context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    /// <summary>Deletes a construction or repair entry.</summary>
    [HttpDelete("{id:guid}/history/{historyId:guid}")]
    [Authorize(Policy = "ancestral_hall.manage")]
    public async Task<IActionResult> DeleteHistory(Guid id, Guid historyId, CancellationToken cancellationToken)
    {
        var history = await _context.AncestralHallHistories
            .FirstOrDefaultAsync(item =>
                item.Id == historyId &&
                item.AncestralHallId == id &&
                item.FamilyTreeId == _familyTreeService.FamilyTreeId,
                cancellationToken);
        if (history == null)
            return NotFound();

        _context.AncestralHallHistories.Remove(history);
        await _context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    /// <summary>Input for creating or updating a hall.</summary>
    public sealed record HallRequest
    {
        [Required, StringLength(255)]
        public string Name { get; init; } = string.Empty;
        public bool IsPublic { get; init; }
        public string? Description { get; init; }
        [StringLength(500)]
        public string? Address { get; init; }
        [StringLength(2048)]
        public string? MapUrl { get; init; }
        [StringLength(255)]
        public string? ManagerName { get; init; }
        public Guid? ManagerMemberId { get; init; }
        [StringLength(500)]
        public string? Distinction { get; init; }
        public string? Notes { get; init; }
    }

    /// <summary>Input for creating or updating a construction history entry.</summary>
    public sealed record HallHistoryRequest
    {
        [Range(1000, 9999)]
        public int Year { get; init; }
        [Required, StringLength(2000)]
        public string WorkDescription { get; init; } = string.Empty;
        [StringLength(500)]
        public string? FundingSource { get; init; }
        [StringLength(255)]
        public string? ResponsiblePerson { get; init; }
    }

    private IQueryable<AncestralHall> CurrentTreeHalls() =>
        _context.AncestralHalls.Where(hall => hall.FamilyTreeId == _familyTreeService.FamilyTreeId);

    private bool CanViewPrivateHalls() =>
        User.FindAll("permissions").Any(claim =>
            claim.Value is "ancestral_hall.view" or "ancestral_hall.manage");

    private async Task<string?> ValidateHallRequest(HallRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return "Tên nhà thờ không được để trống.";
        if (request.MapUrl != null && !IsGoogleMapsUrl(request.MapUrl))
            return "Vui lòng nhập liên kết HTTPS hợp lệ của Google Maps; không nhập mã iframe.";
        if (request.ManagerMemberId.HasValue &&
            !await _context.Members.AnyAsync(member =>
                member.Id == request.ManagerMemberId.Value &&
                member.FamilyTreeId == _familyTreeService.FamilyTreeId,
                cancellationToken))
            return "Thành viên quản lý không thuộc gia phả hiện tại.";
        return null;
    }

    private static void ApplyRequest(AncestralHall hall, HallRequest request)
    {
        hall.Name = request.Name.Trim();
        hall.IsPublic = request.IsPublic;
        hall.Description = Normalize(request.Description);
        hall.Address = Normalize(request.Address);
        hall.MapUrl = Normalize(request.MapUrl);
        hall.ManagerMemberId = request.ManagerMemberId;
        hall.ManagerName = Normalize(request.ManagerName);
        hall.Distinction = Normalize(request.Distinction);
        hall.Notes = Normalize(request.Notes);
        hall.UpdatedAt = DateTime.UtcNow;
    }

    private static bool IsGoogleMapsUrl(string value)
    {
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps)
            return false;

        var host = uri.Host.ToLowerInvariant();
        return host == "maps.app.goo.gl" ||
               host == "goo.gl" ||
               host == "google.com" ||
               host.EndsWith(".google.com", StringComparison.Ordinal);
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
