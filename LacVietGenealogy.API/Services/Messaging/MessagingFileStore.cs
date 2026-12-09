using System.Security.Cryptography;
using System.Text;
using LacVietGenealogy.Core.Entities;
using LacVietGenealogy.Core.Interfaces;
using Microsoft.AspNetCore.StaticFiles;

namespace LacVietGenealogy.API.Services.Messaging;

/// <summary>
/// Lưu tệp đính kèm tin nhắn riêng tư (key messages/&lt;familyTreeId&gt;/... trong IFileStorage) và cấp URL có chữ ký ngắn hạn
/// (thẻ &lt;img&gt; không gửi kèm bearer token được). Chữ ký gắn với dòng họ + tên tệp lưu trữ, nên tải tệp
/// không cần truy vấn DB và không phải bỏ qua global query filter.
/// </summary>
public sealed class MessagingFileStore
{
    public const long MaxImageSize = 10L * 1024 * 1024;
    public const long MaxDocumentSize = 20L * 1024 * 1024;
    public const int MaxFilesPerMessage = 10;
    public const long MaxRequestSize = MaxDocumentSize * MaxFilesPerMessage + 1024 * 1024;
    private static readonly TimeSpan UrlLifetime = TimeSpan.FromHours(6);

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp" };
    private static readonly HashSet<string> DocumentExtensions = new(StringComparer.OrdinalIgnoreCase) { ".pdf", ".docx", ".xlsx" };

    private readonly IFileStorage _storage;
    private readonly byte[] _signingKey;
    private readonly FileExtensionContentTypeProvider _contentTypes = new();

    public MessagingFileStore(IFileStorage storage, IConfiguration configuration)
    {
        _storage = storage;
        var secret = configuration["Jwt:Secret"] ?? throw new InvalidOperationException("Jwt:Secret is not configured.");
        _signingKey = SHA256.HashData(Encoding.UTF8.GetBytes("messaging-files:" + secret));
    }

    public static string AcceptAttribute => string.Join(",", ImageExtensions.Concat(DocumentExtensions));

    /// <summary>Kiểm tra định dạng (đuôi + chữ ký nhị phân) và dung lượng. Trả về thông báo lỗi hoặc null.</summary>
    public string? Validate(IFormFile file, out MessageAttachmentKind kind)
    {
        var extension = Path.GetExtension(file.FileName);
        kind = ImageExtensions.Contains(extension) ? MessageAttachmentKind.Image : MessageAttachmentKind.File;
        if (!ImageExtensions.Contains(extension) && !DocumentExtensions.Contains(extension))
            return $"Tệp \"{file.FileName}\" không đúng định dạng (chỉ nhận ảnh .jpg, .png, .webp và tài liệu .pdf, .docx, .xlsx).";
        var limit = kind == MessageAttachmentKind.Image ? MaxImageSize : MaxDocumentSize;
        if (file.Length > limit)
            return $"Tệp \"{file.FileName}\" vượt quá {limit / 1024 / 1024}MB.";
        if (!HasValidSignature(file, extension))
            return $"Nội dung tệp \"{file.FileName}\" không khớp với định dạng.";
        return null;
    }

    public async Task<MessageAttachment> SaveAsync(Guid familyTreeId, IFormFile file, MessageAttachmentKind kind, CancellationToken ct)
    {
        var storedName = $"{Guid.NewGuid():N}{Path.GetExtension(file.FileName).ToLowerInvariant()}";
        await using (var stream = file.OpenReadStream())
            await _storage.SaveAsync(Key(familyTreeId, storedName), stream, GetContentType(storedName), ct);
        return new MessageAttachment
        {
            FamilyTreeId = familyTreeId,
            Kind = kind,
            FileName = Path.GetFileName(file.FileName),
            StoredFileName = storedName,
            FileSize = file.Length,
            ContentType = _contentTypes.TryGetContentType(file.FileName, out var contentType) ? contentType : "application/octet-stream"
        };
    }

    public async Task DeleteAsync(Guid familyTreeId, string storedFileName, CancellationToken ct)
    {
        var key = ResolveKey(familyTreeId, storedFileName);
        if (key != null) await _storage.DeleteAsync(key, ct);
    }

    /// <summary>URL tương đối tới endpoint tải tệp, kèm hạn và chữ ký.</summary>
    public string BuildUrl(Guid familyTreeId, MessageAttachment attachment)
    {
        var expires = DateTimeOffset.UtcNow.Add(UrlLifetime).ToUnixTimeSeconds();
        // Làm tròn hạn theo giờ để URL ổn định trong một khoảng -> trình duyệt cache được ảnh
        expires -= expires % 3600;
        expires += 3600;
        var signature = Sign(familyTreeId, attachment.StoredFileName, expires);
        return $"/api/messaging/files/{familyTreeId}/{attachment.StoredFileName}?exp={expires}&sig={signature}&name={Uri.EscapeDataString(attachment.FileName)}";
    }

    /// <summary>Mở tệp nếu chữ ký và hạn hợp lệ; null nếu không hợp lệ hoặc không tồn tại.</summary>
    public async Task<StoredFile?> OpenSignedAsync(Guid familyTreeId, string storedFileName, long expires, string signature, CancellationToken ct)
    {
        if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() > expires) return null;
        var expected = Sign(familyTreeId, storedFileName, expires);
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(signature ?? string.Empty)))
            return null;
        var key = ResolveKey(familyTreeId, storedFileName);
        return key == null ? null : await _storage.OpenReadAsync(key, ct);
    }

    public string GetContentType(string fileName) =>
        _contentTypes.TryGetContentType(fileName, out var contentType) ? contentType : "application/octet-stream";

    private static string? ResolveKey(Guid familyTreeId, string storedFileName)
    {
        // Chỉ chấp nhận tên do hệ thống sinh ra: 32 ký tự hex + đuôi hợp lệ
        var name = Path.GetFileName(storedFileName);
        if (name != storedFileName || name.Length < 33) return null;
        if (!name[..32].All(Uri.IsHexDigit)) return null;
        var extension = Path.GetExtension(name);
        if (!ImageExtensions.Contains(extension) && !DocumentExtensions.Contains(extension)) return null;
        return Key(familyTreeId, name);
    }

    private static string Key(Guid familyTreeId, string storedName) => $"messages/{familyTreeId}/{storedName}";

    private string Sign(Guid familyTreeId, string storedFileName, long expires)
    {
        using var hmac = new HMACSHA256(_signingKey);
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes($"{familyTreeId:N}|{storedFileName}|{expires}"));
        return Convert.ToHexString(hash, 0, 16).ToLowerInvariant();
    }

    private static bool HasValidSignature(IFormFile file, string extension)
    {
        Span<byte> header = stackalloc byte[12];
        using var stream = file.OpenReadStream();
        var read = stream.Read(header);
        if (read < 4) return false;
        header = header[..read];
        return extension.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".png" => header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47,
            ".webp" => read >= 12 && header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8),
            ".pdf" => header[..4].SequenceEqual("%PDF"u8),
            ".docx" or ".xlsx" => header[0] == 0x50 && header[1] == 0x4B && header[2] == 0x03 && header[3] == 0x04,
            _ => false
        };
    }
}
