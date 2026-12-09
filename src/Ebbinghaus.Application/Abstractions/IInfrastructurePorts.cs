namespace Ebbinghaus.Application.Abstractions;

/// <summary>附件文件存储。库里只存相对路径，本体在应用数据目录。</summary>
public interface IFileStorage
{
    string RootDirectory { get; }

    /// <summary>把外部文件复制进附件目录，返回相对路径。</summary>
    Task<string> ImportAsync(string sourcePath, CancellationToken cancellationToken = default);

    Task<string> SaveBytesAsync(byte[] bytes, string fileName, CancellationToken cancellationToken = default);

    string ResolvePath(string relativePath);

    bool Exists(string relativePath);

    Task DeleteAsync(string relativePath, CancellationToken cancellationToken = default);
}

public interface ISettingStore
{
    Task<string?> GetAsync(string key, CancellationToken cancellationToken = default);
    Task SetAsync(string key, string value, CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<string, string>> GetAllAsync(CancellationToken cancellationToken = default);
}

/// <summary>备份服务需要知道 SQLite 文件在哪；由 Infrastructure 实现。</summary>
public interface IDatabaseFileProvider
{
    string DatabaseFilePath { get; }
    string DataDirectory { get; }
}