using System.Globalization;
using Ebbinghaus.Application.Abstractions;

namespace Ebbinghaus.Infrastructure.Settings;

/// <summary>
/// 设置读写：四个键统一走键值表，缺失或非法值一律回落 AppSettings.Default，
/// 数值再夹到可用区间，避免 UI 被越界配置打爆。
/// </summary>
public sealed class SettingsService(ISettingStore store) : ISettingsService
{
    public const string ThemeKey = "theme";
    public const string DailyGoalKey = "dailyGoal";
    public const string NewCardsPerDayKey = "newCardsPerDay";
    public const string StartWithReviewKey = "startWithReview";

    private const int MinDailyGoal = 1;
    private const int MaxDailyGoal = 500;
    private const int MinNewCardsPerDay = 0;
    private const int MaxNewCardsPerDay = 200;

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
        => FromMap(await store.GetAllAsync(cancellationToken).ConfigureAwait(false));

    /// <summary>把键值表映射成设置；启动快路径直接读 SQLite 时复用同一套解析与兜底规则。</summary>
    public static AppSettings FromMap(IReadOnlyDictionary<string, string> map)
    {
        ArgumentNullException.ThrowIfNull(map);

        return new AppSettings
        {
            Theme = ParseTheme(Get(map, ThemeKey)),
            DailyGoal = ClampInt(Get(map, DailyGoalKey), AppSettings.Default.DailyGoal, MinDailyGoal, MaxDailyGoal),
            NewCardsPerDay = ClampInt(Get(map, NewCardsPerDayKey), AppSettings.Default.NewCardsPerDay, MinNewCardsPerDay, MaxNewCardsPerDay),
            StartWithReview = ParseBool(Get(map, StartWithReviewKey), AppSettings.Default.StartWithReview)
        };
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var theme = ParseTheme(settings.Theme);
        var dailyGoal = Math.Clamp(settings.DailyGoal, MinDailyGoal, MaxDailyGoal);
        var newCards = Math.Clamp(settings.NewCardsPerDay, MinNewCardsPerDay, MaxNewCardsPerDay);

        await store.SetAsync(ThemeKey, theme, cancellationToken).ConfigureAwait(false);
        await store.SetAsync(DailyGoalKey, dailyGoal.ToString(CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false);
        await store.SetAsync(NewCardsPerDayKey, newCards.ToString(CultureInfo.InvariantCulture), cancellationToken).ConfigureAwait(false);
        await store.SetAsync(StartWithReviewKey, settings.StartWithReview ? "true" : "false", cancellationToken).ConfigureAwait(false);
    }

    private static string? Get(IReadOnlyDictionary<string, string> map, string key) =>
        map.TryGetValue(key, out var value) ? value : null;

    /// <summary>主题只接受 System / Light / Dark，大小写不同也算合法。</summary>
    private static string ParseTheme(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return AppSettings.Default.Theme;

        return raw.Trim().ToUpperInvariant() switch
        {
            "SYSTEM" => "System",
            "LIGHT" => "Light",
            "DARK" => "Dark",
            _ => AppSettings.Default.Theme
        };
    }

    private static int ClampInt(string? raw, int fallback, int min, int max)
    {
        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            value = fallback;

        return Math.Clamp(value, min, max);
    }

    private static bool ParseBool(string? raw, bool fallback)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return fallback;

        return raw.Trim().ToLowerInvariant() switch
        {
            "true" or "1" or "yes" or "on" => true,
            "false" or "0" or "no" or "off" => false,
            _ => fallback
        };
    }
}