using Ebbinghaus.Application.Abstractions;

namespace Ebbinghaus.Infrastructure.Data;

/// <summary>
/// 应用数据目录布局。数据库、附件、备份、临时文件各占一个子目录。
/// MSIX 打包后 LocalApplicationData 仍指向 %LOCALAPPDATA%，只是被系统重定向到包容器内，
/// 因此这里无需区分打包/未打包两种形态。
/// </summary>
public sealed class AppDataPaths : IDatabaseFileProvider
{
    public AppDataPaths(string dataDirectory)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory))
            throw new ArgumentException("数据目录不能为空。", nameof(dataDirectory));

        DataDirectory = Path.GetFullPath(dataDirectory);
        DatabaseFilePath = Path.Combine(DataDirectory, "ebbinghaus.db");
        AttachmentsDirectory = Path.Combine(DataDirectory, "attachments");
        BackupsDirectory = Path.Combine(DataDirectory, "backups");
        TempDirectory = Path.Combine(DataDirectory, "temp");

        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(AttachmentsDirectory);
        Directory.CreateDirectory(BackupsDirectory);
        Directory.CreateDirectory(TempDirectory);
    }

    /// <summary>默认数据目录：%LOCALAPPDATA%\Ebbinghaus。</summary>
    public static string DefaultDataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ebbinghaus");

    public string DataDirectory { get; }

    public string DatabaseFilePath { get; }

    public string AttachmentsDirectory { get; }

    public string BackupsDirectory { get; }

    public string TempDirectory { get; }

    string IDatabaseFileProvider.DatabaseFilePath => DatabaseFilePath;

    string IDatabaseFileProvider.DataDirectory => DataDirectory;
}