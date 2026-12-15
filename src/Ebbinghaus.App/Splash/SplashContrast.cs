using System;
using Windows.UI;

namespace Ebbinghaus.App.Splash;

/// <summary>
/// 主题色门槛：品牌标识是图形，按 WCAG 非文本对比度要 ≥ 3:1 才读得出形状。
///
/// 与 <c>CalendarPage</c> 里那套私有的对比度计算是同一套公式；这里单独放一份，
/// 是为了不为了一个启动画面去动日历页的代码。
/// </summary>
public static class SplashContrast
{
    /// <summary>图形可辨的对比度底线（WCAG 非文本对比度）。</summary>
    public const double MinimumGraphicContrast = 3.0;

    public static double Contrast(Color foreground, Color background)
    {
        // 配置允许 #AARRGGBB；半透明品牌色必须先与不透明画布合成，
        // 不能直接拿 RGB 通道算，否则「看起来透明」的颜色会被误判成高对比。
        if (foreground.A < 255)
        {
            var alpha = foreground.A / 255d;
            byte Composite(byte foregroundChannel, byte backgroundChannel)
                => (byte)Math.Round(foregroundChannel * alpha + backgroundChannel * (1 - alpha));

            foreground = Color.FromArgb(255,
                Composite(foreground.R, background.R),
                Composite(foreground.G, background.G),
                Composite(foreground.B, background.B));
        }

        var first = Luminance(foreground);
        var second = Luminance(background);
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    public static double Luminance(Color color)
    {
        static double Channel(byte value)
        {
            var srgb = value / 255d;
            return srgb <= 0.03928 ? srgb / 12.92 : Math.Pow((srgb + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));
    }
}
