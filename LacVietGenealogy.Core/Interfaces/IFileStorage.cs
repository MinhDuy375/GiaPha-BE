namespace LacVietGenealogy.Core.Interfaces;

/// <summary>
/// Nơi lưu file tải lên (ảnh, tư liệu, chứng từ, tệp tin nhắn). Key dạng đường dẫn dùng "/":
/// - "uploads/..."  : file công khai, phục vụ qua URL /uploads/... (avatar, gallery, lịch sử).
/// - "documents/...", "finance/...", "messages/..." : file riêng tư, chỉ tải qua API có kiểm quyền.
/// Local lưu trên ổ đĩa (wwwroot / App_Data), R2 lưu trên Cloudflare R2 (dùng khi host không có ổ đĩa bền).
/// </summary>
public interface IFileStorage
{
    Task SaveAsync(string key, Stream content, string contentType, CancellationToken ct = default);

    /// <summary>Mở file để đọc; null nếu không tồn tại. Người gọi chịu trách nhiệm dispose Content.</summary>
    Task<StoredFile?> OpenReadAsync(string key, CancellationToken ct = default);

    Task DeleteAsync(string key, CancellationToken ct = default);

    /// <summary>Xóa mọi file có key bắt đầu bằng prefix (prefix nên kết thúc bằng "/").</summary>
    Task DeletePrefixAsync(string prefix, CancellationToken ct = default);
}

public sealed record StoredFile(Stream Content, string? ContentType, long? Length);
