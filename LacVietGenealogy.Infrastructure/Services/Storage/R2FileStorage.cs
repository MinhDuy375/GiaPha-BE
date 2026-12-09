using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using LacVietGenealogy.Core.Interfaces;

namespace LacVietGenealogy.Infrastructure.Services.Storage;

public sealed class R2StorageOptions
{
    public string AccountId { get; set; } = string.Empty;
    public string AccessKeyId { get; set; } = string.Empty;
    public string SecretAccessKey { get; set; } = string.Empty;
    public string Bucket { get; set; } = string.Empty;

    /// <summary>Tùy chọn: endpoint S3 khác (Backblaze B2, Supabase...). Bỏ trống để dùng R2 theo AccountId.</summary>
    public string? ServiceUrl { get; set; }
}

/// <summary>
/// Lưu file trên Cloudflare R2 (API tương thích S3). Bucket để private: file công khai được API
/// phục vụ lại qua /uploads/..., file riêng tư qua các endpoint có kiểm quyền như trước.
/// </summary>
public sealed class R2FileStorage : IFileStorage, IDisposable
{
    private readonly AmazonS3Client _client;
    private readonly string _bucket;

    public R2FileStorage(R2StorageOptions options)
    {
        var serviceUrl = !string.IsNullOrWhiteSpace(options.ServiceUrl)
            ? options.ServiceUrl
            : string.IsNullOrWhiteSpace(options.AccountId) ? null : $"https://{options.AccountId}.r2.cloudflarestorage.com";
        if (serviceUrl == null || string.IsNullOrWhiteSpace(options.AccessKeyId) ||
            string.IsNullOrWhiteSpace(options.SecretAccessKey) || string.IsNullOrWhiteSpace(options.Bucket))
            throw new InvalidOperationException("Thiếu cấu hình Storage:R2 (AccountId hoặc ServiceUrl, AccessKeyId, SecretAccessKey, Bucket).");

        _bucket = options.Bucket;
        _client = new AmazonS3Client(
            new BasicAWSCredentials(options.AccessKeyId, options.SecretAccessKey),
            new AmazonS3Config
            {
                ServiceURL = serviceUrl,
                AuthenticationRegion = "auto",
                ForcePathStyle = true,
                // R2 không hỗ trợ đầy đủ checksum mặc định của AWS SDK mới
                RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
                ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED
            });
    }

    public async Task SaveAsync(string key, Stream content, string contentType, CancellationToken ct = default)
    {
        await _client.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _bucket,
            Key = StorageKeys.Normalize(key),
            InputStream = content,
            ContentType = contentType,
            AutoCloseStream = false,
            DisablePayloadSigning = true,
            DisableDefaultChecksumValidation = true
        }, ct);
    }

    public async Task<StoredFile?> OpenReadAsync(string key, CancellationToken ct = default)
    {
        try
        {
            var response = await _client.GetObjectAsync(_bucket, StorageKeys.Normalize(key), ct);
            return new StoredFile(response.ResponseStream, response.Headers.ContentType, response.ContentLength);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task DeleteAsync(string key, CancellationToken ct = default)
    {
        await _client.DeleteObjectAsync(_bucket, StorageKeys.Normalize(key), ct);
    }

    public async Task DeletePrefixAsync(string prefix, CancellationToken ct = default)
    {
        var request = new ListObjectsV2Request { BucketName = _bucket, Prefix = StorageKeys.Normalize(prefix) };
        ListObjectsV2Response response;
        do
        {
            response = await _client.ListObjectsV2Async(request, ct);
            foreach (var item in response.S3Objects ?? [])
                await _client.DeleteObjectAsync(_bucket, item.Key, ct);
            request.ContinuationToken = response.NextContinuationToken;
        } while (response.IsTruncated == true);
    }

    public void Dispose() => _client.Dispose();
}
