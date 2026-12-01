using System.Collections.Concurrent;
using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Logging;
using PlexInk.Core.Common;

namespace PlexInk.Core.Media;

/// <summary>Object storage with two buckets: public portfolio images and private client references. Objects are always served through the API.</summary>
public interface IObjectStorage
{
    Task PutAsync(string bucket, string key, byte[] content, string contentType, CancellationToken cancellationToken);

    Task<byte[]?> ReadAsync(string bucket, string key, CancellationToken cancellationToken);

    Task DeleteAsync(string bucket, string key, CancellationToken cancellationToken);
}

public sealed class FileSystemObjectStorage(StorageSettings settings) : IObjectStorage
{
    public async Task PutAsync(string bucket, string key, byte[] content, string contentType, CancellationToken cancellationToken)
    {
        var path = PathFor(bucket, key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, content, cancellationToken);
    }

    public async Task<byte[]?> ReadAsync(string bucket, string key, CancellationToken cancellationToken)
    {
        var path = PathFor(bucket, key);
        return File.Exists(path) ? await File.ReadAllBytesAsync(path, cancellationToken) : null;
    }

    public Task DeleteAsync(string bucket, string key, CancellationToken cancellationToken)
    {
        var path = PathFor(bucket, key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private string PathFor(string bucket, string key)
    {
        if (key.Contains("..", StringComparison.Ordinal) || Path.IsPathRooted(key) || bucket.Contains('/', StringComparison.Ordinal))
        {
            throw new ArgumentException("Invalid storage key.", nameof(key));
        }

        return Path.Combine(Path.GetFullPath(settings.LocalPath), bucket, key);
    }
}

public sealed class S3ObjectStorage : IObjectStorage, IDisposable
{
    private readonly AmazonS3Client _client;
    private readonly ConcurrentDictionary<string, bool> _readyBuckets = new(StringComparer.Ordinal);
    private readonly ILogger<S3ObjectStorage> _logger;

    public S3ObjectStorage(StorageSettings settings, ILogger<S3ObjectStorage> logger)
    {
        _logger = logger;
        var config = new AmazonS3Config { AuthenticationRegion = settings.Region ?? "us-east-1", Timeout = TimeSpan.FromSeconds(60), MaxErrorRetry = 3 };
        if (!string.IsNullOrWhiteSpace(settings.Endpoint))
        {
            config.ServiceURL = settings.Endpoint;
            config.ForcePathStyle = true;
            config.RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED;
            config.ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED;
        }
        else
        {
            config.RegionEndpoint = Amazon.RegionEndpoint.GetBySystemName(settings.Region ?? "us-east-1");
        }

        _client = new AmazonS3Client(new BasicAWSCredentials(settings.AccessKey, settings.SecretKey), config);
    }

    public async Task PutAsync(string bucket, string key, byte[] content, string contentType, CancellationToken cancellationToken)
    {
        await EnsureBucketAsync(bucket, cancellationToken);
        using var stream = new MemoryStream(content, writable: false);
        await _client.PutObjectAsync(
            new PutObjectRequest { BucketName = bucket, Key = key, InputStream = stream, ContentType = contentType, AutoCloseStream = false, UseChunkEncoding = false },
            cancellationToken);
    }

    public async Task<byte[]?> ReadAsync(string bucket, string key, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _client.GetObjectAsync(bucket, key, cancellationToken);
            using var buffer = new MemoryStream();
            await response.ResponseStream.CopyToAsync(buffer, cancellationToken);
            return buffer.ToArray();
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task DeleteAsync(string bucket, string key, CancellationToken cancellationToken)
    {
        try
        {
            await _client.DeleteObjectAsync(bucket, key, cancellationToken);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
        }
    }

    private async Task EnsureBucketAsync(string bucket, CancellationToken cancellationToken)
    {
        if (_readyBuckets.ContainsKey(bucket))
        {
            return;
        }

        try
        {
            await _client.PutBucketAsync(new PutBucketRequest { BucketName = bucket, UseClientRegion = true }, cancellationToken);
            _logger.LogInformation("Created storage bucket {Bucket}", bucket);
        }
        catch (AmazonS3Exception ex) when (ex.ErrorCode is "BucketAlreadyOwnedByYou" or "BucketAlreadyExists")
        {
        }

        _readyBuckets[bucket] = true;
    }

    public void Dispose() => _client.Dispose();
}
