using LacVietGenealogy.Core.Interfaces;

namespace LacVietGenealogy.Infrastructure.Services.Storage;

/// <summary>
/// Lưu file trên ổ đĩa như trước: key "uploads/..." nằm trong wwwroot (UseStaticFiles phục vụ),
/// các key khác nằm trong App_Data. Chỉ dùng khi máy chủ có ổ đĩa bền (dev, VPS).
/// </summary>
public sealed class LocalFileStorage : IFileStorage
{
    private readonly string _webRoot;
    private readonly string _privateRoot;

    public LocalFileStorage(string webRoot, string contentRoot)
    {
        _webRoot = Path.GetFullPath(webRoot);
        _privateRoot = Path.GetFullPath(Path.Combine(contentRoot, "App_Data"));
    }

    public async Task SaveAsync(string key, Stream content, string contentType, CancellationToken ct = default)
    {
        var path = Resolve(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = File.Create(path);
        await content.CopyToAsync(file, ct);
    }

    public Task<StoredFile?> OpenReadAsync(string key, CancellationToken ct = default)
    {
        var path = Resolve(key);
        if (!File.Exists(path)) return Task.FromResult<StoredFile?>(null);
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, useAsync: true);
        return Task.FromResult<StoredFile?>(new StoredFile(stream, null, stream.Length));
    }

    public Task DeleteAsync(string key, CancellationToken ct = default)
    {
        var path = Resolve(key);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    public Task DeletePrefixAsync(string prefix, CancellationToken ct = default)
    {
        var folder = Resolve(prefix.TrimEnd('/'));
        if (Directory.Exists(folder))
            foreach (var file in Directory.GetFiles(folder)) File.Delete(file);
        return Task.CompletedTask;
    }

    private string Resolve(string key)
    {
        var relative = StorageKeys.Normalize(key);
        var isPublic = relative.StartsWith("uploads/", StringComparison.Ordinal);
        var root = isPublic ? _webRoot : _privateRoot;
        var path = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Đường dẫn file không hợp lệ.");
        return path;
    }
}
