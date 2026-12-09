using System.Security.Claims;
using LacVietGenealogy.Core.Entities;
using LacVietGenealogy.Core.Interfaces;
using LacVietGenealogy.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;

namespace LacVietGenealogy.API.Controllers;

/// <summary>
/// Tư liệu dòng họ. File được lưu ngoài wwwroot (App_Data/documents/&lt;familyTreeId&gt;) và chỉ tải được qua API
/// để tư liệu không công khai không bị truy cập trực tiếp bằng đường dẫn tĩnh.
/// </summary>
[ApiController]
[Route("api/family-documents")]
[Authorize]
public sealed class FamilyDocumentController : ControllerBase
{
    private const long MaxFileSize = 50L * 1024 * 1024;

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".rtf", ".odt", ".ods", ".csv",
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp", ".tif", ".tiff",
        ".mp3", ".wav", ".m4a", ".mp4", ".webm", ".mov",
        ".zip", ".rar", ".7z"
    };

    private readonly AppDbContext _context;
    private readonly ICurrentFamilyTreeService _familyTreeService;
    private readonly IFileStorage _storage;

    public FamilyDocumentController(AppDbContext context, ICurrentFamilyTreeService familyTreeService, IFileStorage storage)
    {
        _context = context;
        _familyTreeService = familyTreeService;
        _storage = storage;
    }

    [HttpGet]
    [Authorize(Policy = "family_document.view")]
    public async Task<IActionResult> GetDocuments(CancellationToken cancellationToken)
    {
        var canManage = CanManage();
        var documents = await _context.FamilyDocuments
            .AsNoTracking()
            .Where(item => canManage || item.IsPublic)
            .OrderByDescending(item => item.CreatedAt)
            .Select(item => new
            {
                item.Id,
                item.Title,
                item.Description,
                item.FileName,
                item.ContentType,
                item.FileSize,
                HasFile = item.StoredFileName != null,
                item.ExternalUrl,
                item.IsPublic,
                item.CreatedByName,
                item.CreatedAt,
                item.UpdatedAt
            })
            .ToListAsync(cancellationToken);
        return Ok(documents);
    }

    /// <summary>Tải file tư liệu. inline=true để trình duyệt mở xem trực tiếp (PDF, ảnh...).</summary>
    [HttpGet("{id:guid}/file")]
    [Authorize(Policy = "family_document.view")]
    public async Task<IActionResult> GetFile(Guid id, [FromQuery] bool inline, CancellationToken cancellationToken)
    {
        var document = await _context.FamilyDocuments.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (document == null || (!document.IsPublic && !CanManage()) || document.StoredFileName == null)
            return NotFound();
        var stored = await _storage.OpenReadAsync(DocumentKey(document.FamilyTreeId, document.StoredFileName), cancellationToken);
        if (stored == null)
            return NotFound(new { message = "Không tìm thấy file trên máy chủ." });
        var contentType = document.ContentType ?? "application/octet-stream";
        return inline
            ? File(stored.Content, contentType, enableRangeProcessing: true)
            : File(stored.Content, contentType, document.FileName ?? document.StoredFileName, enableRangeProcessing: true);
    }

    [HttpPost]
    [Authorize(Policy = "family_document.manage")]
    [RequestSizeLimit(MaxFileSize + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxFileSize + 1024 * 1024)]
    public async Task<IActionResult> Create([FromForm] DocumentForm form, CancellationToken cancellationToken)
    {
        var error = Validate(form, requireSource: true, hasExistingFile: false);
        if (error != null) return BadRequest(new { message = error });

        var document = new FamilyDocument { FamilyTreeId = _familyTreeService.FamilyTreeId, CreatedByName = await CurrentUserName(cancellationToken) };
        Apply(document, form);
        if (form.File is { Length: > 0 })
            await SaveFile(document, form.File, cancellationToken);
        _context.FamilyDocuments.Add(document);
        await _context.SaveChangesAsync(cancellationToken);
        return Ok(new { document.Id });
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = "family_document.manage")]
    [RequestSizeLimit(MaxFileSize + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxFileSize + 1024 * 1024)]
    public async Task<IActionResult> Update(Guid id, [FromForm] DocumentForm form, CancellationToken cancellationToken)
    {
        var document = await _context.FamilyDocuments.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (document == null) return NotFound();
        var keepsFile = document.StoredFileName != null && !form.RemoveFile;
        var error = Validate(form, requireSource: true, hasExistingFile: keepsFile);
        if (error != null) return BadRequest(new { message = error });

        Apply(document, form);
        if (form.File is { Length: > 0 })
        {
            await DeleteStoredFile(document, cancellationToken);
            await SaveFile(document, form.File, cancellationToken);
        }
        else if (form.RemoveFile)
        {
            await DeleteStoredFile(document, cancellationToken);
        }
        document.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = "family_document.manage")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var document = await _context.FamilyDocuments.FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (document == null) return NotFound();
        await DeleteStoredFile(document, cancellationToken);
        _context.FamilyDocuments.Remove(document);
        await _context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    public sealed class DocumentForm
    {
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? ExternalUrl { get; set; }
        public bool IsPublic { get; set; }
        public bool RemoveFile { get; set; }
        public IFormFile? File { get; set; }
    }

    private static string? Validate(DocumentForm form, bool requireSource, bool hasExistingFile)
    {
        if (string.IsNullOrWhiteSpace(form.Title)) return "Tên tư liệu không được để trống.";
        if (form.Title.Trim().Length > 255) return "Tên tư liệu không được vượt quá 255 ký tự.";
        if ((form.Description?.Trim().Length ?? 0) > 300) return "Mô tả không được vượt quá 300 ký tự.";
        var url = form.ExternalUrl?.Trim();
        if (!string.IsNullOrEmpty(url))
        {
            if (url.Length > 2048) return "Đường dẫn trực tuyến quá dài.";
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                return "Đường dẫn trực tuyến phải là liên kết http(s) hợp lệ.";
        }
        if (form.File is { Length: > 0 })
        {
            if (form.File.Length > MaxFileSize) return "File không được vượt quá 50MB.";
            if (!AllowedExtensions.Contains(Path.GetExtension(form.File.FileName)))
                return "Định dạng file không được hỗ trợ.";
        }
        var hasSource = form.File is { Length: > 0 } || hasExistingFile || !string.IsNullOrEmpty(url);
        if (requireSource && !hasSource) return "Vui lòng chọn file hoặc nhập đường dẫn file trực tuyến.";
        return null;
    }

    private static void Apply(FamilyDocument document, DocumentForm form)
    {
        document.Title = form.Title.Trim();
        document.Description = string.IsNullOrWhiteSpace(form.Description) ? null : form.Description.Trim();
        document.ExternalUrl = string.IsNullOrWhiteSpace(form.ExternalUrl) ? null : form.ExternalUrl.Trim();
        document.IsPublic = form.IsPublic;
    }

    private async Task SaveFile(FamilyDocument document, IFormFile file, CancellationToken cancellationToken)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var storedName = $"{Guid.NewGuid()}{extension}";
        var contentType = new FileExtensionContentTypeProvider().TryGetContentType(file.FileName, out var type)
            ? type
            : string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType;
        await using (var stream = file.OpenReadStream())
            await _storage.SaveAsync(DocumentKey(document.FamilyTreeId, storedName), stream, contentType, cancellationToken);
        document.StoredFileName = storedName;
        document.FileName = Path.GetFileName(file.FileName);
        document.FileSize = file.Length;
        document.ContentType = contentType;
    }

    private async Task DeleteStoredFile(FamilyDocument document, CancellationToken cancellationToken)
    {
        if (document.StoredFileName != null)
            await _storage.DeleteAsync(DocumentKey(document.FamilyTreeId, document.StoredFileName), cancellationToken);
        document.StoredFileName = null;
        document.FileName = null;
        document.FileSize = null;
        document.ContentType = null;
    }

    private static string DocumentKey(Guid familyTreeId, string storedFileName) =>
        $"documents/{familyTreeId}/{storedFileName}";

    private bool CanManage() =>
        User.FindAll("permissions").Any(claim => claim.Value == "family_document.manage");

    private async Task<string?> CurrentUserName(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)) return null;
        return await _context.Users.Where(user => user.Id == userId).Select(user => user.FullName ?? user.Username).FirstOrDefaultAsync(cancellationToken);
    }
}
