using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Application.Services;

namespace Ebbinghaus.Infrastructure.Storage;

/// <summary>
/// 本地附件存储：附件按 yyyy/MM/{guid}{ext} 落在附件目录下，库里只保存以 / 分隔的相对路径。
/// 所有对外路径入口都会做穿越校验，禁止 .. 或绝对路径逃出根目录。
/// </summary>
public sealed class LocalFileStorage : IFileStorage
{
    private readonly IClock _clock;

    public LocalFileStorage(string rootDirectory, IClock? clock = null)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory))
            throw new ArgumentException("附件根目录不能为空。", nameof(rootDirectory));

        RootDirectory = Path.GetFullPath(rootDirectory);
        Directory.CreateDirectory(RootDirectory);
        _clock = clock ?? new SystemClock();
    }

    public string RootDirectory { get; }

    public async Task<string> ImportAsync(string sourcePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
            throw new ArgumentException("源文件路径不能为空。", nameof(sourcePath));

        if (!File.Exists(sourcePath))
            throw new FileNotFoundException($"源文件不存在：{sourcePath}", sourcePath);

        var extension = NormalizeExtension(Path.GetExtension(sourcePath));
        var relativePath = BuildRelativePath(extension);
        var fullPath = ResolvePath(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        await Task.Run(() => File.Copy(sourcePath, fullPath, overwrite: false), cancellationToken)
            .ConfigureAwait(false);

        return relativePath;
    }

    public async Task<string> SaveBytesAsync(byte[] bytes, string fileName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        var extension = NormalizeExtension(Path.GetExtension(fileName));
        if (extension.Length == 0)
            extension = DetectExtension(bytes);

        var relativePath = BuildRelativePath(extension);
        var fullPath = ResolvePath(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        await File.WriteAllBytesAsync(fullPath, bytes, cancellationToken).ConfigureAwait(false);
        return relativePath;
    }

    /// <summary>相对路径转绝对路径；任何试图跳出附件目录的输入都会抛异常。</summary>
    public string ResolvePath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            throw new ArgumentException("附件相对路径不能为空。", nameof(relativePath));

        var normalized = relativePath.Replace('\\', '/').TrimStart('/');
        if (normalized.Length == 0 || normalized.Contains("..", StringComparison.Ordinal))
            throw new UnauthorizedAccessException($"附件路径非法，禁止跳出附件目录：{relativePath}");

        var candidate = Path.GetFullPath(
            Path.Combine(RootDirectory, normalized.Replace('/', Path.DirectorySeparatorChar)));

        var root = Path.TrimEndingDirectorySeparator(RootDirectory) + Path.DirectorySeparatorChar;
        if (!candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException($"附件路径越界，禁止跳出附件目录：{relativePath}");

        return candidate;
    }

    public bool Exists(string relativePath) => File.Exists(ResolvePath(relativePath));

    public Task DeleteAsync(string relativePath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var fullPath = ResolvePath(relativePath);
        if (File.Exists(fullPath))
            File.Delete(fullPath);

        return Task.CompletedTask;
    }
    private string BuildRelativePath(string extension) =>
        $"{_clock.UtcNow:yyyy}/{_clock.UtcNow:MM}/{Guid.NewGuid():N}{extension}";

    /// <summary>只保留安全的小写扩展名，可疑字符一律退回空串。</summary>
    private static string NormalizeExtension(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
            return string.Empty;

        var trimmed = extension.Trim().TrimStart('.').ToLowerInvariant();
        if (trimmed.Length is 0 or > 10)
            return string.Empty;

        foreach (var ch in trimmed)
        {
            if (!char.IsAsciiLetterOrDigit(ch) && ch != '_')
                return string.Empty;
        }

        return "." + trimmed;
    }

    /// <summary>没有文件名时按文件头猜一个常见扩展名，方便查看器识别。</summary>
    private static string DetectExtension(byte[] bytes)
    {
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
            return ".png";

        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return ".jpg";

        if (bytes.Length >= 6 && bytes[0] == 0x47 && bytes[1] == 0x49 && bytes[2] == 0x46)
            return ".gif";

        if (bytes.Length >= 12 &&
            bytes[0] == 0x52 && bytes[1] == 0x49 && bytes[2] == 0x46 && bytes[3] == 0x46 &&
            bytes[8] == 0x57 && bytes[9] == 0x45 && bytes[10] == 0x42 && bytes[11] == 0x50)
            return ".webp";

        if (bytes.Length >= 4 && bytes[0] == 0x25 && bytes[1] == 0x50 && bytes[2] == 0x44 && bytes[3] == 0x46)
            return ".pdf";

        return ".bin";
    }
}