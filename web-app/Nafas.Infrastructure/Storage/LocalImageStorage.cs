using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Nafas.Application.Abstractions;
using Nafas.Application.Options;

namespace Nafas.Infrastructure.Storage;

/// <summary>Files live under {root}/{userId}/{yyyyMM}/{random}-{kind}{ext}. Paths are validated against traversal.</summary>
public sealed class LocalImageStorage : IImageStorage
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg" };
    private readonly string _root;

    public LocalImageStorage(IOptions<StorageOptions> options, IHostEnvironment env)
    {
        var configured = options.Value.RootPath;
        _root = Path.GetFullPath(Path.IsPathRooted(configured) ? configured : Path.Combine(env.ContentRootPath, configured));
        Directory.CreateDirectory(_root);
    }

    public async Task<string> SaveAsync(string userId, string kind, byte[] data, string extension, CancellationToken ct = default)
    {
        if (!AllowedExtensions.Contains(extension)) throw new ArgumentException("Extension not allowed.", nameof(extension));
        if (!IsSafeSegment(userId) || !IsSafeSegment(kind)) throw new ArgumentException("Unsafe path segment.");

        var relative = $"{userId}/{DateTime.UtcNow:yyyyMM}/{Guid.NewGuid():N}-{kind}{extension.ToLowerInvariant()}";
        var full = Resolve(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await File.WriteAllBytesAsync(full, data, ct);
        return relative;
    }

    public Stream OpenRead(string relativePath) =>
        new FileStream(Resolve(relativePath), FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
            FileOptions.Asynchronous | FileOptions.SequentialScan);

    public Task<byte[]> ReadAllBytesAsync(string relativePath, CancellationToken ct = default) =>
        File.ReadAllBytesAsync(Resolve(relativePath), ct);

    public Task DeleteAsync(string relativePath)
    {
        var full = Resolve(relativePath);
        if (File.Exists(full)) File.Delete(full);
        return Task.CompletedTask;
    }

    private string Resolve(string relativePath)
    {
        var full = Path.GetFullPath(Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Path escapes the storage root.");
        return full;
    }

    private static bool IsSafeSegment(string s) =>
        s.Length is > 0 and <= 64 && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');
}
