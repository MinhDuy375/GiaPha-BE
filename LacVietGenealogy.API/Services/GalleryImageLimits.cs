using LacVietGenealogy.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LacVietGenealogy.API.Services;

/// <summary>
/// Giới hạn số ảnh trong thư viện (bảng GalleryImages). Dòng họ không giới hạn tổng số ảnh;
/// chỉ còn giới hạn số ảnh mỗi sự kiện.
/// </summary>
public static class GalleryImageLimits
{
    public const int PerEvent = 6;

    /// <summary>Trả về thông báo lỗi nếu vượt hạn mức, null nếu còn được tải thêm.</summary>
    public static async Task<string?> CheckAsync(AppDbContext context, Guid familyTreeId, Guid? eventId = null, CancellationToken cancellationToken = default)
    {
        if (eventId.HasValue)
        {
            var eventCount = await context.GalleryImages.CountAsync(image => image.EventId == eventId, cancellationToken);
            if (eventCount >= PerEvent)
                return $"Sự kiện đã có {eventCount}/{PerEvent} ảnh, đạt giới hạn. Hãy xóa bớt ảnh của sự kiện trước khi tải thêm.";
        }

        return null;
    }

    public static async Task<object> UsageAsync(AppDbContext context, Guid familyTreeId, CancellationToken cancellationToken = default) => new
    {
        Used = await context.GalleryImages.CountAsync(image => image.FamilyTreeId == familyTreeId, cancellationToken),
        Limit = (int?)null,
        PerEventLimit = PerEvent,
    };
}
