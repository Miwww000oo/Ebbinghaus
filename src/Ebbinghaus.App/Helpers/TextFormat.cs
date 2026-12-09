using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Ebbinghaus.App.Helpers;

/// <summary>界面文案格式化：本地时间、间隔、时长、标签。</summary>
public static class TextFormat
{
    private static readonly string[] TagSeparators = { ",", "，", "、", ";", "；", " ", "\t", "\r", "\n" };

    public static string ToLocalText(DateTimeOffset? value, string fallback = "—")
    {
        if (value is null)
            return fallback;

        return value.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.CurrentCulture);
    }

    public static string ToLocalDateText(DateTimeOffset? value, string fallback = "—")
    {
        if (value is null)
            return fallback;

        return value.Value.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.CurrentCulture);
    }

    /// <summary>把「天」为单位的间隔格式化成中文。</summary>
    public static string FormatInterval(double days)
    {
        if (double.IsNaN(days) || days <= 0)
            return "现在";

        var minutes = days * 24 * 60;
        if (minutes < 60)
            return $"{Math.Max(1, (int)Math.Round(minutes))} 分钟";

        var hours = days * 24;
        if (hours < 24)
            return $"{Math.Round(hours, 1):0.#} 小时";

        if (days < 30)
            return $"{Math.Round(days, 1):0.#} 天";

        if (days < 365)
            return $"{Math.Round(days / 30, 1):0.#} 个月";

        return $"{Math.Round(days / 365, 1):0.#} 年";
    }

    /// <summary>下次复习时间的相对描述。</summary>
    public static string FormatDue(DateTimeOffset? dueAt, string fallback = "尚未安排复习")
    {
        if (dueAt is null)
            return fallback;

        var delta = dueAt.Value - DateTimeOffset.Now;
        if (delta.TotalMinutes <= 1)
            return "现在该复习了";

        return FormatInterval(delta.TotalDays) + "后";
    }

    /// <summary>秒数 → 中文时长。</summary>
    public static string FormatDuration(double seconds)
    {
        if (seconds <= 0)
            return "—";

        if (seconds < 60)
            return $"{Math.Round(seconds):0} 秒";

        var totalMinutes = (int)(seconds / 60);
        var restSeconds = (int)Math.Round(seconds - totalMinutes * 60);
        if (totalMinutes < 60)
            return restSeconds == 0 ? $"{totalMinutes} 分" : $"{totalMinutes} 分 {restSeconds} 秒";

        var hours = totalMinutes / 60;
        var minutes = totalMinutes % 60;
        return minutes == 0 ? $"{hours} 小时" : $"{hours} 小时 {minutes} 分";
    }

    /// <summary>字节数 → 可读体积。</summary>
    public static string FormatSize(long bytes)
    {
        if (bytes < 1024)
            return $"{bytes} B";

        double value = bytes;
        string[] units = { "KB", "MB", "GB" };
        var index = -1;
        while (value >= 1024 && index < units.Length - 1)
        {
            value /= 1024;
            index++;
        }

        return $"{value:0.##} {units[index]}";
    }

    /// <summary>标签集合 → "#标签1  #标签2"。</summary>
    public static string FormatTags(IReadOnlyList<string>? tags)
    {
        if (tags is null || tags.Count == 0)
            return string.Empty;

        var builder = new StringBuilder(64);
        foreach (var tag in tags)
        {
            if (string.IsNullOrWhiteSpace(tag))
                continue;

            if (builder.Length > 0)
                builder.Append("  ");

            builder.Append('#').Append(tag);
        }

        return builder.ToString();
    }

    /// <summary>标签输入框 → 去重后的标签集合（逗号 / 空格 / 顿号分隔）。</summary>
    public static IReadOnlyList<string> ParseTags(string? text, int maxCount = 12)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(text))
            return result;

        foreach (var piece in text.Split(TagSeparators, StringSplitOptions.RemoveEmptyEntries))
        {
            var tag = piece.Trim().TrimStart('#');
            if (tag.Length == 0)
                continue;

            if (tag.Length > 24)
                tag = tag[..24];

            if (result.Contains(tag))
                continue;

            result.Add(tag);
            if (result.Count >= maxCount)
                break;
        }

        return result;
    }

    public static string FormatCount(int value) => value.ToString("N0", CultureInfo.CurrentCulture);

    public static string FormatPercent(double ratio) => $"{Math.Round(ratio * 100, 1):0.#}%";

    public static string FormatShortDate(DateOnly date) => date.ToString("M/d", CultureInfo.CurrentCulture);

    public static string FormatMonth(DateOnly date) => $"{date.Year} 年 {date.Month} 月";
}