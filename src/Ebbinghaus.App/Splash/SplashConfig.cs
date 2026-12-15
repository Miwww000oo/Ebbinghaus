using System;
using System.Linq;

namespace Ebbinghaus.App.Splash;

/// <summary>
/// 启动画面的配置。全部字段都有默认值，配置文件缺项或写坏都不会让应用起不来。
/// </summary>
public sealed record SplashConfig
{
    public string AppName { get; init; } = "Ebbinghaus";

    public string LoadingText { get; init; } = "正在准备你的知识库…";

    public string FailureText { get; init; } = "初始化失败";

    public string RetryText { get; init; } = "重新初始化";

    /// <summary>最短展示时长：实际时长 = max(这个值, 真实加载完成时刻)。</summary>
    public int MinimumDurationMs { get; init; } = 300;

    /// <summary>进入主界面的淡出时长，规格上限 240ms。</summary>
    public int FadeOutMs { get; init; } = 220;

    /// <summary>主题色（#RGB / #RRGGBB / #AARRGGBB），只用在「艾」与加载弧线上。</summary>
    public string? ThemeColor { get; init; }

    /// <summary>深色画布用的主题色变体；为空时两套画布共用 <see cref="ThemeColor"/>。</summary>
    public string? ThemeColorDark { get; init; }

    public static SplashConfig Default { get; } = new();

    /// <summary>把配置收进规格允许的范围，不合规的项回落默认值而不是报错。</summary>
    public SplashConfig Normalized()
    {
        var name = Clean(AppName, Default.AppName);

        // 状态文案：不超过 16 个汉字当量，且不允许出现百分比数字（没有真实进度时给数字是误导）。
        var loading = Clean(LoadingText, Default.LoadingText);
        if (loading.Contains('%') || loading.Contains('％') || FullWidthLength(loading) > 16)
            loading = Default.LoadingText;

        var failure = Clean(FailureText, Default.FailureText);
        if (FullWidthLength(failure) > 16)
            failure = Default.FailureText;

        return this with
        {
            AppName = name,
            LoadingText = loading,
            FailureText = failure,
            RetryText = Clean(RetryText, Default.RetryText),
            MinimumDurationMs = Math.Clamp(MinimumDurationMs, 0, 600),
            FadeOutMs = Math.Clamp(FadeOutMs, 0, 240)
        };
    }

    private static string Clean(string? value, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
            return fallback;

        // 启动画面不允许出现换行：多行文本会让 lockup 散开。
        var single = value.Replace("\r", " ").Replace("\n", " ").Trim();
        return string.IsNullOrEmpty(single) ? fallback : single;
    }

    /// <summary>全角当量：汉字计 1，其余计 0.5（12 个拉丁字符 ≈ 6 个汉字）。</summary>
    private static double FullWidthLength(string text)
        => text.Sum(c => c >= 0x2E80 ? 1d : 0.5d);
}
