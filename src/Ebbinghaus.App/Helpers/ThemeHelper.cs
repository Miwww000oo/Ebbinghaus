using System;
using Microsoft.UI.Xaml;

namespace Ebbinghaus.App.Helpers;

/// <summary>主题名（AppSettings.Theme）与 ElementTheme 互相转换并立即生效。</summary>
public static class ThemeHelper
{
    public const string SystemName = "System";
    public const string LightName = "Light";
    public const string DarkName = "Dark";

    public static string ToSetting(ElementTheme theme) => theme switch
    {
        ElementTheme.Dark => DarkName,
        ElementTheme.Light => LightName,
        _ => SystemName
    };

    public static ElementTheme Parse(string? theme) => theme switch
    {
        DarkName => ElementTheme.Dark,
        LightName => ElementTheme.Light,
        _ => ElementTheme.Default
    };

    public static int ToIndex(string? theme) => theme switch
    {
        LightName => 1,
        DarkName => 2,
        _ => 0
    };

    public static string FromIndex(int index) => index switch
    {
        1 => LightName,
        2 => DarkName,
        _ => SystemName
    };

    /// <summary>主题通过统一入口切换后触发，供当前打开的设置页同步选中态。</summary>
    public static event EventHandler<ElementTheme>? ThemeApplied;

    /// <summary>立即作用到主窗口与全部缓存页，确保所有 ThemeResource 同步刷新。</summary>
    public static void Apply(ElementTheme theme)
    {
        if (App.MainWindow is { } window)
            window.ApplyTheme(theme);
        else if (App.RootElement is FrameworkElement root)
            root.RequestedTheme = theme;

        ThemeApplied?.Invoke(null, theme);
    }

    public static void Apply(string? themeName) => Apply(Parse(themeName));
}