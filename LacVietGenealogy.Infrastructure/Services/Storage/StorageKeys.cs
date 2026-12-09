namespace LacVietGenealogy.Infrastructure.Services.Storage;

public static class StorageKeys
{
    /// <summary>Chuẩn hóa key: dùng "/", bỏ "/" đầu, chặn "..".</summary>
    public static string Normalize(string key)
    {
        var normalized = key.Replace('\\', '/').TrimStart('/');
        if (normalized.Length == 0 || normalized.Split('/').Any(part => part is ".." or "."))
            throw new InvalidOperationException("Key file không hợp lệ.");
        return normalized;
    }
}
