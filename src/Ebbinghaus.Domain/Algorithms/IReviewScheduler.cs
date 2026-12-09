using Ebbinghaus.Domain.Entities;

namespace Ebbinghaus.Domain.Algorithms;

public interface IReviewScheduler
{
    /// <summary>根据当前状态与评分，算出下一次复习安排。</summary>
    ReviewResult ScheduleNext(
        ReviewState state,
        ReviewRating rating,
        DateTimeOffset reviewedAt);

    /// <summary>不改变状态，预测四档评分的结果，用于复习按钮上的间隔提示。</summary>
    IReadOnlyList<ReviewForecast> Preview(ReviewState state, DateTimeOffset reviewedAt);
}