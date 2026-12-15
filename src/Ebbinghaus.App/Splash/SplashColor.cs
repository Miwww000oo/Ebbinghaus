using System;
using System.Globalization;
using Windows.UI;

namespace Ebbinghaus.App.Splash;

/// <summary>解析配置里的主题色。支持 #RGB / #RRGGBB / #AARRGGBB，写错返回 null（回落默认强调色）。</summary>
public static class SplashColor
{
    public static Color? Parse(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return null;

        var text = hex.Trim().TrimStart('#');

        if (text.Length == 3)
            text = string.Concat(text[0], text[0], text[1], text[1], text[2], text[2]);

        // 6 位按 #RRGGBB 解析（不透明），8 位按 #AARRGGBB。
        if (text.Length == 6)
        {
            return TryByte(text, 0, out var r) && TryByte(text, 2, out var g) && TryByte(text, 4, out var b)
                ? Color.FromArgb(255, r, g, b)
                : null;
        }

        if (text.Length == 8)
        {
            return TryByte(text, 0, out var a) && TryByte(text, 2, out var r)
                   && TryByte(text, 4, out var g) && TryByte(text, 6, out var b)
                ? Color.FromArgb(a, r, g, b)
                : null;
        }

        return null;
    }

    private static bool TryByte(string text, int index, out byte value)
        => byte.TryParse(text.AsSpan(index, 2), NumberStyles.HexNumber, null, out value);
}
