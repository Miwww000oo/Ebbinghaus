using Ebbinghaus.Domain.Entities;

namespace Ebbinghaus.Domain.Algorithms;

/// <summary>
/// SM-2 变体调度器。
///
/// 规则（与 Anki 的初学步进思路一致，参数见 <see cref="ReviewSchedulerOptions"/>）：
/// 忘记 → 回到重学，10 分钟后重来，EF -0.20，lapse+1；
/// 困难 → EF -0.15，间隔 = max(1 天, 原间隔 × 1.2)；
/// 记住 → 第 1 次 1 天，第 2 次 3 天，之后 原间隔 × EF；
/// 简单 → EF +0.15，第 1 次 2 天，第 2 次 6 天，之后 原间隔 × EF × 1.3。
/// EF 夹在 [1.3, 2.8]，间隔上限 365 天。
/// </summary>
public sealed class Sm2ReviewScheduler : IReviewScheduler
{
    private readonly ReviewSchedulerOptions _options;

    public Sm2ReviewScheduler()
        : this(ReviewSchedulerOptions.Default)
    {
    }

    public Sm2ReviewScheduler(ReviewSchedulerOptions options)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    public ReviewResult ScheduleNext(ReviewState state, ReviewRating rating, DateTimeOffset reviewedAt)
    {
        ArgumentNullException.ThrowIfNull(state);

        var ease = ClampEase(state.EaseFactor <= 0 ? _options.InitialEaseFactor : state.EaseFactor);
        var intervalDays = state.IntervalDays < 0 ? 0 : state.IntervalDays;
        var repetitions = Math.Max(0, state.RepetitionCount);
        var lapses = Math.Max(0, state.LapseCount);

        int newRepetitions;
        double newEase = ease;
        double newIntervalDays;
        ReviewCardStatus status;

        switch (rating)
        {
            case ReviewRating.Again:
            {
                newEase = ClampEase(ease - _options.EasePenaltyAgain);
                newRepetitions = 0;
                lapses++;
                status = state.Status == ReviewCardStatus.New
                    ? ReviewCardStatus.Learning
                    : ReviewCardStatus.Relearning;
                newIntervalDays = _options.RelearnInterval.TotalDays;
                break;
            }

            case ReviewRating.Hard:
            {
                newEase = ClampEase(ease - _options.EasePenaltyHard);
                newRepetitions = repetitions + 1;
                status = ReviewCardStatus.Review;
                // intervalDays 在方法开头已夹到 >= 0
                newIntervalDays = Math.Max(1, intervalDays * _options.HardIntervalMultiplier);
                break;
            }

            case ReviewRating.Easy:
            {
                newEase = ClampEase(ease + _options.EaseBonusEasy);
                newRepetitions = repetitions + 1;
                status = ReviewCardStatus.Review;
                newIntervalDays = newRepetitions switch
                {
                    1 => _options.EasyFirstIntervalDays,
                    2 => _options.EasySecondIntervalDays,
                    _ => Math.Max(1, intervalDays) * newEase * _options.EasyBonusMultiplier
                };
                break;
            }

            default:
            {
                // 记住
                newRepetitions = repetitions + 1;
                status = ReviewCardStatus.Review;
                newIntervalDays = newRepetitions switch
                {
                    1 => _options.FirstIntervalDays,
                    2 => _options.SecondIntervalDays,
                    _ => Math.Max(1, intervalDays) * ease
                };
                break;
            }
        }

        newIntervalDays = Math.Clamp(newIntervalDays, 0, _options.MaxIntervalDays);
        var interval = newIntervalDays <= 0
            ? _options.RelearnInterval
            : TimeSpan.FromDays(newIntervalDays);

        return new ReviewResult
        {
            ReviewedAt = reviewedAt,
            NextReviewAt = reviewedAt + interval,
            RepetitionCount = newRepetitions,
            EaseFactor = newEase,
            Interval = interval,
            Status = status,
            LapseCount = lapses
        };
    }

    public IReadOnlyList<ReviewForecast> Preview(ReviewState state, DateTimeOffset reviewedAt)
    {
        ArgumentNullException.ThrowIfNull(state);

        var list = new List<ReviewForecast>(AllRatings.Length);
        foreach (var rating in AllRatings)
        {
            var result = ScheduleNext(state, rating, reviewedAt);
            list.Add(new ReviewForecast(rating, result.Interval, result.NextReviewAt));
        }

        return list;
    }

    /// <summary>预测按钮的固定顺序；静态缓存，避免每次 Preview 都分配一个新数组。</summary>
    private static readonly ReviewRating[] AllRatings =
        { ReviewRating.Again, ReviewRating.Hard, ReviewRating.Good, ReviewRating.Easy };

    private double ClampEase(double ease) =>
        Math.Clamp(ease, _options.MinEaseFactor, _options.MaxEaseFactor);
}