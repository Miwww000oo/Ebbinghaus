using System;
using System.IO;
using System.Text.Json;

namespace Ebbinghaus.App.Splash;

/// <summary>
/// 读取启动画面配置。
///
/// 必须**同步**读：启动画面出现时数据服务还没初始化完（实测约 779ms），
/// 配置不能走数据库里的设置。读不到或读坏一律回落默认值 —— 配置不该让应用起不来。
/// </summary>
public static class SplashConfigLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    /// <summary>配置文件路径：环境变量 <c>EBBINGHAUS_SPLASH</c> 优先，否则是 exe 同目录的 splash.json。</summary>
    public static string ResolvePath()
    {
        var custom = Environment.GetEnvironmentVariable("EBBINGHAUS_SPLASH");
        return string.IsNullOrWhiteSpace(custom)
            ? Path.Combine(AppContext.BaseDirectory, "splash.json")
            : custom;
    }

    public static SplashConfig Load()
    {
        try
        {
            var path = ResolvePath();
            if (!File.Exists(path))
                return SplashConfig.Default;

            return JsonSerializer.Deserialize<SplashConfig>(File.ReadAllText(path), Options)?.Normalized()
                   ?? SplashConfig.Default;
        }
        catch
        {
            return SplashConfig.Default;
        }
    }
}
