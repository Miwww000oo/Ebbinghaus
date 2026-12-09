using Ebbinghaus.Domain.Entities;
using Ebbinghaus.Domain.Statistics;

namespace Ebbinghaus.Domain.Tests;

/// <summary>统计纯计算：连续天数、留存率、按日分桶。</summary>
public sealed class StudyStatisticsCalculatorTests
{
    private static readonly DateOnly Today = new(2024, 5, 20);

    [Fact]
    public void CurrentStreak_今天学过_算上今天()
    {
        var days = new[] { Today, Today.AddDays(-1), Today.AddDays(-2) };
        Assert.Equal(3, StudyStatisticsCalculator.CurrentStreak(days, Today));
    }

    [Fact]
    public void CurrentStreak_今天没学但昨天学了_仍算连续()
    {
        // 今天还没开始刷题，不能把昨天的连续记录清掉
        var days = new[] { Today.AddDays(-1), Today.AddDays(-2) };
        Assert.Equal(2, StudyStatisticsCalculator.CurrentStreak(days, Today));
    }

    [Fact]
    public void CurrentStreak_中间断一天_从断点处归零()
    {
        var days = new[] { Today, Today.AddDays(-2), Today.AddDays(-3) };
        Assert.Equal(1, StudyStatisticsCalculator.CurrentStreak(days, Today));
    }

    [Fact]
    public void CurrentStreak_两天都没学_为零()
    {
        var days = new[] { Today.AddDays(-2), Today.AddDays(-3) };
        Assert.Equal(0, StudyStatisticsCalculator.CurrentStreak(days, Today));
    }

    [Fact]
    public void CurrentStreak_空集合_为零()
    {
        Assert.Equal(0, StudyStatisticsCalculator.CurrentStreak(Array.Empty<DateOnly>(), Today));
    }
    [Fact]
    public void LongestStreak_取最长连续区间()
    {
        var days = new[] { Today, Today.AddDays(-1), Today.AddDays(-2), Today.AddDays(-6), Today.AddDays(-7) };
        Assert.Equal(3, StudyStatisticsCalculator.LongestStreak(days));
    }

    [Fact]
    public void LongestStreak_单天与空集合()
    {
        Assert.Equal(1, StudyStatisticsCalculator.LongestStreak(new[] { Today }));
        Assert.Equal(0, StudyStatisticsCalculator.LongestStreak(Array.Empty<DateOnly>()));
    }

    [Fact]
    public void LongestStreak_重复日期_不重复计数()
    {
        var days = new[] { Today, Today, Today.AddDays(-1) };
        Assert.Equal(2, StudyStatisticsCalculator.LongestStreak(days));
    }

    [Fact]
    public void RetentionRate_忘记不计入回忆成功()
    {
        // Again(0) 不算想起来；Hard(1)/Good(2)/Easy(3) 都算 → 3/4
        Assert.Equal(0.75, StudyStatisticsCalculator.RetentionRate(new[] { 0, 1, 2, 3 }), 6);
    }

    [Fact]
    public void RetentionRate_空集合全忘记与全记住()
    {
        Assert.Equal(0d, StudyStatisticsCalculator.RetentionRate(Array.Empty<int>()), 6);
        Assert.Equal(0d, StudyStatisticsCalculator.RetentionRate(new[] { 0, 0 }), 6);
        Assert.Equal(1d, StudyStatisticsCalculator.RetentionRate(new[] { 1, 2, 3 }), 6);
    }
    [Fact]
    public void BuildRecent_按本地日期分桶_天数不足补零()
    {
        var logs = new[]
        {
            Log(new DateTimeOffset(2024, 5, 20, 9, 0, 0, TimeSpan.Zero), 2, ItemA),
            Log(new DateTimeOffset(2024, 5, 20, 10, 0, 0, TimeSpan.Zero), 0, ItemA),
            Log(new DateTimeOffset(2024, 5, 20, 11, 0, 0, TimeSpan.Zero), 3, ItemB),
            Log(new DateTimeOffset(2024, 5, 18, 11, 0, 0, TimeSpan.Zero), 2, ItemC)
        };

        var stats = StudyStatisticsCalculator.BuildRecent(logs, Today, 4, TimeZoneInfo.Utc);

        Assert.Equal(4, stats.Count);
        Assert.Equal(new DateOnly(2024, 5, 17), stats[0].Date);
        Assert.Equal(0, stats[0].Reviews);          // 没有记录的日子补零
        Assert.Equal(1, stats[1].Reviews);          // 5-18
        Assert.Equal(new DateOnly(2024, 5, 19), stats[2].Date);
        Assert.Equal(0, stats[2].Reviews);
        Assert.Equal(3, stats[3].Reviews);          // 5-20
        Assert.Equal(1, stats[3].Lapses);           // 只有 rating=0 计一次忘记
        Assert.Equal(2, stats[3].NewCards);         // 涉及 2 张不同的卡
    }
    [Fact]
    public void BuildRecent_跨时区_按传入时区切分日期()
    {
        var plus8 = TimeZoneInfo.CreateCustomTimeZone("Test+08", TimeSpan.FromHours(8), "Test+08", "Test+08");
        var minus5 = TimeZoneInfo.CreateCustomTimeZone("Test-05", TimeSpan.FromHours(-5), "Test-05", "Test-05");

        // UTC 3-01 20:00 → +08 是 3-02 04:00，-05 是 3-01 15:00
        var logs = new[] { Log(new DateTimeOffset(2024, 3, 1, 20, 0, 0, TimeSpan.Zero), 2, ItemA) };

        var east = StudyStatisticsCalculator.BuildRecent(logs, new DateOnly(2024, 3, 2), 2, plus8);
        Assert.Equal(new DateOnly(2024, 3, 1), east[0].Date);
        Assert.Equal(0, east[0].Reviews);
        Assert.Equal(new DateOnly(2024, 3, 2), east[1].Date);
        Assert.Equal(1, east[1].Reviews);

        var west = StudyStatisticsCalculator.BuildRecent(logs, new DateOnly(2024, 3, 1), 2, minus5);
        Assert.Equal(new DateOnly(2024, 2, 29), west[0].Date);
        Assert.Equal(0, west[0].Reviews);
        Assert.Equal(new DateOnly(2024, 3, 1), west[1].Date);
        Assert.Equal(1, west[1].Reviews);
    }

    [Fact]
    public void ToLocalDate_按时区换算日期()
    {
        var plus8 = TimeZoneInfo.CreateCustomTimeZone("Test+08b", TimeSpan.FromHours(8), "Test+08b", "Test+08b");
        var value = new DateTimeOffset(2024, 3, 1, 20, 0, 0, TimeSpan.Zero);

        Assert.Equal(new DateOnly(2024, 3, 2), StudyStatisticsCalculator.ToLocalDate(value, plus8));
        Assert.Equal(new DateOnly(2024, 3, 1), StudyStatisticsCalculator.ToLocalDate(value, TimeZoneInfo.Utc));
    }

    [Fact]
    public void BuildRecent_天数为零_返回空()
    {
        Assert.Empty(StudyStatisticsCalculator.BuildRecent(Array.Empty<ReviewLog>(), Today, 0, TimeZoneInfo.Utc));
    }
    private static readonly Guid ItemA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ItemB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid ItemC = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static ReviewLog Log(DateTimeOffset at, int rating, Guid itemId) => new()
    {
        MemoryItemId = itemId,
        ReviewedAt = at,
        Rating = rating,
        PreviousIntervalDays = 1,
        NextIntervalDays = 3,
        ElapsedMilliseconds = 1000
    };
}