using Ebbinghaus.Domain.Algorithms;
using Ebbinghaus.Domain.Entities;

namespace Ebbinghaus.Domain.Tests;

/// <summary>SM-2 变体调度器：四档评分、EF 夹取、间隔上限与预测文案。</summary>
public sealed class Sm2ReviewSchedulerTests
{
    private static readonly DateTimeOffset ReviewedAt = new(2024, 3, 1, 8, 0, 0, TimeSpan.Zero);

    private static readonly string[] TimeUnits = { "分钟", "小时", "天", "个月", "年" };

    private readonly Sm2ReviewScheduler _scheduler = new();

    private static ReviewState NewCard(double ease = 2.5) => new()
    {
        MemoryItemId = Guid.NewGuid(),
        EaseFactor = ease,
        IntervalDays = 0,
        RepetitionCount = 0,
        LapseCount = 0,
        Status = ReviewCardStatus.New,
        NextReviewAt = ReviewedAt
    };

    private static ReviewState ReviewedCard(double intervalDays, int repetitions, double ease = 2.5, int lapses = 0) => new()
    {
        MemoryItemId = Guid.NewGuid(),
        EaseFactor = ease,
        IntervalDays = intervalDays,
        RepetitionCount = repetitions,
        LapseCount = lapses,
        Status = ReviewCardStatus.Review,
        NextReviewAt = ReviewedAt
    };

    [Fact]
    public void ScheduleNext_首次记住_一天后复习且状态进入复习()
    {
        var result = _scheduler.ScheduleNext(NewCard(), ReviewRating.Good, ReviewedAt);

        // 新卡第一次「记住」固定推到 1 天后，保证明天还能见到它
        Assert.Equal(1d, result.IntervalDays, 6);
        Assert.Equal(TimeSpan.FromDays(1), result.Interval);
        Assert.Equal(1, result.RepetitionCount);
        Assert.Equal(ReviewCardStatus.Review, result.Status);
        Assert.Equal(ReviewedAt.AddDays(1), result.NextReviewAt);
        Assert.Equal(ReviewedAt, result.ReviewedAt);
        Assert.Equal(2.5d, result.EaseFactor, 6);
    }

    [Fact]
    public void ScheduleNext_第二三次记住_按3天再乘EF递增()
    {
        var second = _scheduler.ScheduleNext(ReviewedCard(1, 1), ReviewRating.Good, ReviewedAt);

        // 第 2 次固定 3 天
        Assert.Equal(3d, second.IntervalDays, 6);
        Assert.Equal(2, second.RepetitionCount);
        Assert.Equal(ReviewedAt.AddDays(3), second.NextReviewAt);

        var third = _scheduler.ScheduleNext(ReviewedCard(3, 2), ReviewRating.Good, ReviewedAt);

        // 第 3 次起用「原间隔 × EF」，3 × 2.5 = 7.5 天
        Assert.Equal(7.5d, third.IntervalDays, 6);
        Assert.Equal(3, third.RepetitionCount);
        Assert.Equal(ReviewCardStatus.Review, third.Status);
    }

    [Fact]
    public void ScheduleNext_新卡忘记_十分钟后重来并扣减EF()
    {
        var result = _scheduler.ScheduleNext(NewCard(), ReviewRating.Again, ReviewedAt);

        // 10 分钟是为了同一轮复习能再次抽到这张卡
        Assert.Equal(TimeSpan.FromMinutes(10), result.Interval);
        Assert.Equal(ReviewedAt.AddMinutes(10), result.NextReviewAt);
        Assert.Equal(0, result.RepetitionCount);
        Assert.Equal(1, result.LapseCount);
        Assert.Equal(2.3d, result.EaseFactor, 6);
        Assert.Equal(ReviewCardStatus.Learning, result.Status);
    }

    [Fact]
    public void ScheduleNext_已复习卡忘记_进入重学并累计lapse()
    {
        var result = _scheduler.ScheduleNext(ReviewedCard(10, 4, lapses: 1), ReviewRating.Again, ReviewedAt);

        Assert.Equal(ReviewCardStatus.Relearning, result.Status);
        Assert.Equal(2, result.LapseCount);
        Assert.Equal(0, result.RepetitionCount);
        Assert.Equal(TimeSpan.FromMinutes(10), result.Interval);
    }

    [Fact]
    public void ScheduleNext_困难_间隔乘1点2且EF减0点15()
    {
        var result = _scheduler.ScheduleNext(ReviewedCard(10, 3), ReviewRating.Hard, ReviewedAt);

        // 10 × 1.2 = 12 天；EF 2.5 - 0.15 = 2.35
        Assert.Equal(12d, result.IntervalDays, 6);
        Assert.Equal(2.35d, result.EaseFactor, 6);
        Assert.Equal(4, result.RepetitionCount);
        Assert.Equal(ReviewCardStatus.Review, result.Status);
    }

    [Fact]
    public void ScheduleNext_新卡困难_间隔下限一天()
    {
        var result = _scheduler.ScheduleNext(NewCard(), ReviewRating.Hard, ReviewedAt);

        // 原间隔 0 × 1.2 = 0，必须被抬到 1 天，否则会出现「马上又要复习」
        Assert.Equal(1d, result.IntervalDays, 6);
        Assert.Equal(ReviewedAt.AddDays(1), result.NextReviewAt);
    }

    [Fact]
    public void ScheduleNext_简单_前两次2天6天之后乘EF与1点3加成()
    {
        var first = _scheduler.ScheduleNext(NewCard(), ReviewRating.Easy, ReviewedAt);
        Assert.Equal(2d, first.IntervalDays, 6);
        Assert.Equal(2.65d, first.EaseFactor, 6);
        Assert.Equal(1, first.RepetitionCount);

        var second = _scheduler.ScheduleNext(ReviewedCard(2, 1, 2.65), ReviewRating.Easy, ReviewedAt);
        Assert.Equal(6d, second.IntervalDays, 6);
        Assert.Equal(2, second.RepetitionCount);

        var third = _scheduler.ScheduleNext(ReviewedCard(6, 2, 2.65), ReviewRating.Easy, ReviewedAt);

        // 第 3 次起 原间隔 × 新EF × 1.3；EF 2.65 + 0.15 已被夹到上界 2.80
        Assert.Equal(2.8d, third.EaseFactor, 6);
        Assert.Equal(21.84d, third.IntervalDays, 6);
        Assert.Equal(3, third.RepetitionCount);
    }

    [Fact]
    public void ScheduleNext_连续忘记_EF夹在下界1点3()
    {
        var state = NewCard();

        for (var i = 0; i < 10; i++)
            state.Apply(_scheduler.ScheduleNext(state, ReviewRating.Again, ReviewedAt));

        Assert.Equal(1.3d, state.EaseFactor, 6);
        Assert.Equal(10, state.LapseCount);
        Assert.Equal(10, state.TotalReviews);
    }

    [Fact]
    public void ScheduleNext_连续简单_EF夹在上界2点8()
    {
        var state = NewCard();

        for (var i = 0; i < 6; i++)
            state.Apply(_scheduler.ScheduleNext(state, ReviewRating.Easy, ReviewedAt));

        Assert.Equal(2.8d, state.EaseFactor, 6);
    }

    [Fact]
    public void ScheduleNext_超大原间隔_被夹到365天上限()
    {
        var result = _scheduler.ScheduleNext(ReviewedCard(1000, 5), ReviewRating.Good, ReviewedAt);

        // 1000 × 2.5 = 2500 天，必须夹到 365 天，避免出现「十年后复习」
        Assert.Equal(365d, result.IntervalDays, 6);
        Assert.Equal(ReviewedAt.AddDays(365), result.NextReviewAt);
    }

    [Fact]
    public void ScheduleNext_EaseFactor为零的脏数据_回落初始EF2点5()
    {
        var result = _scheduler.ScheduleNext(ReviewedCard(10, 2, ease: 0), ReviewRating.Good, ReviewedAt);

        // 旧数据 EaseFactor 缺失（0）时按初始值 2.5 计算，10 × 2.5 = 25 天
        Assert.Equal(2.5d, result.EaseFactor, 6);
        Assert.Equal(25d, result.IntervalDays, 6);
    }

    [Fact]
    public void ScheduleNext_null状态_抛ArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => _scheduler.ScheduleNext(null!, ReviewRating.Good, ReviewedAt));
    }

    [Fact]
    public void Preview_新卡_返回四档且顺序固定()
    {
        var forecasts = _scheduler.Preview(NewCard(), ReviewedAt);

        Assert.Equal(4, forecasts.Count);

        // 顺序必须是 忘记/困难/记住/简单，UI 按钮按此顺序渲染
        Assert.Equal(
            new[] { ReviewRating.Again, ReviewRating.Hard, ReviewRating.Good, ReviewRating.Easy },
            forecasts.Select(x => x.Rating).ToArray());
    }

    [Fact]
    public void Preview_每档文案_不抛异常且带时间单位()
    {
        var forecasts = _scheduler.Preview(NewCard(), ReviewedAt);

        foreach (var forecast in forecasts)
        {
            var text = forecast.ToHumanText();

            Assert.False(string.IsNullOrWhiteSpace(text));
            Assert.Contains(TimeUnits, unit => text.Contains(unit, StringComparison.Ordinal));
        }

        // 忘记应该是分钟级，简单应该是 2 天
        Assert.Contains("分钟", forecasts[0].ToHumanText());
        Assert.Contains("天", forecasts[3].ToHumanText());
        Assert.Equal(ReviewedAt.AddMinutes(10), forecasts[0].NextReviewAt);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(180)]
    [InlineData(4320)]
    [InlineData(86400)]
    [InlineData(576000)]
    public void ToHumanText_各量级间隔_都落到合法单位(int minutes)
    {
        var forecast = new ReviewForecast(ReviewRating.Good, TimeSpan.FromMinutes(minutes), ReviewedAt);

        var text = forecast.ToHumanText();

        Assert.False(string.IsNullOrWhiteSpace(text));
        Assert.Contains(TimeUnits, unit => text.Contains(unit, StringComparison.Ordinal));
    }
}