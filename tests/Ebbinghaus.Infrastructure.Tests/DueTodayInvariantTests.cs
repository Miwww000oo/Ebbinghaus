using Ebbinghaus.Domain.Entities;
using Ebbinghaus.Infrastructure.Repositories;

namespace Ebbinghaus.Infrastructure.Tests;

/// <summary>待复习计数的不变式：只统计「卡片仍然存在且未软删除」的状态记录。</summary>
public sealed class DueTodayInvariantTests
{
    [Fact]
    public async Task CountDue_IgnoresSoftDeletedCards()
    {
        await using var db = new TestDatabase();
        await db.InitializeAsync();

        var now = db.Clock.UtcNow;
        var card = new MemoryItem { Title = "due-card" };

        db.Db.MemoryItems.Add(card);
        db.Db.ReviewStates.Add(new ReviewState { MemoryItemId = card.Id, NextReviewAt = now.AddDays(-1) });
        await db.Db.SaveChangesAsync();

        var repo = new ReviewStateRepository(db.Db);
        Assert.Equal(1, await repo.CountDueAsync(now));

        card.DeletedAt = now;
        await db.Db.SaveChangesAsync();

        Assert.Equal(0, await repo.CountDueAsync(now));
    }

    [Fact]
    public async Task DueQueue_IgnoresSoftDeletedCards()
    {
        await using var db = new TestDatabase();
        await db.InitializeAsync();

        var now = db.Clock.UtcNow;
        var keep = new MemoryItem { Title = "keep" };
        var removed = new MemoryItem { Title = "removed" };

        db.Db.MemoryItems.Add(keep);
        db.Db.MemoryItems.Add(removed);
        // 被删的那张到期更早，不过滤的话它会先占掉 limit 名额
        db.Db.ReviewStates.Add(new ReviewState { MemoryItemId = removed.Id, NextReviewAt = now.AddDays(-2) });
        db.Db.ReviewStates.Add(new ReviewState { MemoryItemId = keep.Id, NextReviewAt = now.AddDays(-1) });
        await db.Db.SaveChangesAsync();

        removed.DeletedAt = now;
        await db.Db.SaveChangesAsync();

        var repo = new ReviewStateRepository(db.Db);
        var due = await repo.GetDueAsync(now, 10, 10);

        Assert.Equal(keep.Id, Assert.Single(due).MemoryItemId);
    }

    [Fact]
    public async Task DueQueue_NewCardsCannotCrowdOutReviewCards()
    {
        await using var db = new TestDatabase();
        await db.InitializeAsync();

        var now = db.Clock.UtcNow;
        var cards = new List<MemoryItem>();
        for (var i = 0; i < 5; i++)
        {
            var card = new MemoryItem { Title = "new" + i };
            cards.Add(card);
            db.Db.MemoryItems.Add(card);
            // 新卡的到期时间比复习卡早，共用 Take 窗口时会把复习卡挤出去
            db.Db.ReviewStates.Add(new ReviewState { MemoryItemId = card.Id, NextReviewAt = now.AddHours(-2), Status = ReviewCardStatus.New });
        }

        var review = new MemoryItem { Title = "review" };
        db.Db.MemoryItems.Add(review);
        db.Db.ReviewStates.Add(new ReviewState { MemoryItemId = review.Id, NextReviewAt = now.AddHours(-1), Status = ReviewCardStatus.Review });
        await db.Db.SaveChangesAsync();

        var repo = new ReviewStateRepository(db.Db);
        var due = await repo.GetDueAsync(now, limit: 3, maxNew: 2);

        Assert.Equal(3, due.Count);
        Assert.Contains(due, x => x.MemoryItemId == review.Id);
        Assert.Equal(2, due.Count(x => x.Status == ReviewCardStatus.New));
    }

    [Fact]
    public async Task CountNew_IgnoresSoftDeletedCards()
    {
        await using var db = new TestDatabase();
        await db.InitializeAsync();

        var now = db.Clock.UtcNow;
        var keep = new MemoryItem { Title = "keep" };
        var removed = new MemoryItem { Title = "removed" };

        db.Db.MemoryItems.Add(keep);
        db.Db.MemoryItems.Add(removed);
        db.Db.ReviewStates.Add(new ReviewState { MemoryItemId = keep.Id, NextReviewAt = now, Status = ReviewCardStatus.New });
        db.Db.ReviewStates.Add(new ReviewState { MemoryItemId = removed.Id, NextReviewAt = now, Status = ReviewCardStatus.New });
        await db.Db.SaveChangesAsync();

        var repo = new ReviewStateRepository(db.Db);
        Assert.Equal(2, await repo.CountNewAsync());

        removed.DeletedAt = now;
        await db.Db.SaveChangesAsync();

        Assert.Equal(1, await repo.CountNewAsync());
    }
}
