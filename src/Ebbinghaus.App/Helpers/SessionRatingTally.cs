using System;
using Ebbinghaus.Domain.Algorithms;

namespace Ebbinghaus.App.Helpers;

/// <summary>
/// 本次运行期间的评分计数。
/// 说明：IStatisticsService 目前只提供留存率与每日次数，没有四档评分明细，
/// 所以统计页的「评分分布」用这里累计的本次会话数据；若后续快照补上四档字段可直接替换。
/// </summary>
public static class SessionRatingTally
{
    private static readonly object Gate = new();
    private static readonly int[] Counts = new int[4];

    public static void Record(ReviewRating rating)
    {
        var index = (int)rating;
        if (index < 0 || index > 3)
            return;

        lock (Gate)
            Counts[index]++;
    }

    public static int[] Snapshot()
    {
        lock (Gate)
            return (int[])Counts.Clone();
    }

    public static int Total
    {
        get
        {
            var snapshot = Snapshot();
            var total = 0;
            foreach (var count in snapshot)
                total += count;

            return total;
        }
    }

    public static void Reset()
    {
        lock (Gate)
            Array.Clear(Counts, 0, Counts.Length);
    }
}