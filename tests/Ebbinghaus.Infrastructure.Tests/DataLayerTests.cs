using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Ebbinghaus.Infrastructure.Tests;

/// <summary>数据层集成测试：每个用例都跑真实 SQLite 文件库。</summary>
public sealed class DataLayerTests
{
    [Fact]
    public async Task EnsureCreated_CreatesAllBusinessTables()
    {
        await using var db = new TestDatabase();
        await db.InitializeAsync();

        var connection = db.Db.Database.GetDbConnection();
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name";

        var names = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            names.Add(reader.GetString(0));

        foreach (var expected in new[] { "MemoryItems", "Decks", "ReviewStates", "ReviewLogs", "Attachments", "SettingEntries" })
            Assert.Contains(expected, names);
    }

    [Fact]
    public async Task MemoryItems_CrudAndSoftDeleteFiltering()
    {
        await using var db = new TestDatabase();
        await db.InitializeAsync();

        var item = TestDatabase.NewItem("第一张卡", "hello world", ",英语,");
        db.Items.Add(item);
        await db.Items.SaveChangesAsync();

        var loaded = await db.Items.GetByIdAsync(item.Id);
        Assert.NotNull(loaded);

        loaded!.Title = "改过的标题";
        loaded.Touch(db.Clock.UtcNow.AddMinutes(5));
        await db.Items.SaveChangesAsync();

        var updated = await db.Items.GetByIdAsync(item.Id);
        Assert.Equal("改过的标题", updated!.Title);

        updated.SoftDelete(db.Clock.UtcNow.AddHours(1));
        await db.Items.SaveChangesAsync();

        Assert.Null(await db.Items.GetByIdAsync(item.Id));
        Assert.Equal(0, await db.Items.CountActiveAsync());
        Assert.Equal(1, await db.Db.MemoryItems.CountAsync());
        Assert.Empty(await db.Items.SearchAsync(MemoryItemQuery.All));

        db.Items.Add(TestDatabase.NewItem("第二张卡"));
        await db.Items.SaveChangesAsync();
        Assert.Equal(1, await db.Items.CountActiveAsync());

        var second = await db.Items.GetRecentAsync(1);
        Assert.Equal("第二张卡", second[0].Title);

        db.Items.Remove(updated);
        await db.Items.SaveChangesAsync();
        Assert.Equal(1, await db.Db.MemoryItems.CountAsync());
    }

    [Fact]
    public async Task Search_FiltersByKeywordDeckTagFavoriteAndSorts()
    {
        await using var db = new TestDatabase();
        await db.InitializeAsync();

        var deckId = Guid.NewGuid();
        var t0 = new DateTimeOffset(2025, 3, 1, 8, 0, 0, TimeSpan.Zero);

        var alpha = TestDatabase.NewItem("Alpha", "alpha apple", ",英语,四级,", false, deckId, t0, t0.AddMinutes(1));
        var beta = TestDatabase.NewItem("Beta", "beta banana", ",英语,", true, null, t0.AddMinutes(2), t0.AddMinutes(3));
        var gamma = TestDatabase.NewItem("Gamma", "gamma cherry", ",数学,", false, deckId, t0.AddMinutes(4), t0);

        db.Items.Add(alpha);
        db.Items.Add(beta);
        db.Items.Add(gamma);
        await db.Items.SaveChangesAsync();

        // 关键字不区分大小写
        var byKeyword = await db.Items.SearchAsync(new MemoryItemQuery { Keyword = "APPLE" });
        Assert.Single(byKeyword);
        Assert.Equal(alpha.Id, byKeyword[0].Id);

        var byDeck = await db.Items.SearchAsync(new MemoryItemQuery { DeckId = deckId });
        Assert.Equal(2, byDeck.Count);

        var byTag = await db.Items.SearchAsync(new MemoryItemQuery { Tag = "英语" });
        Assert.Equal(2, byTag.Count);
        Assert.Equal(2, await db.Items.CountAsync(new MemoryItemQuery { Tag = "英语" }));

        var favorites = await db.Items.SearchAsync(new MemoryItemQuery { OnlyFavorite = true });
        Assert.Single(favorites);
        Assert.Equal(beta.Id, favorites[0].Id);

        var titles = await db.Items.SearchAsync(new MemoryItemQuery { Sort = MemoryItemSort.TitleAsc });
        Assert.Equal(new[] { "Alpha", "Beta", "Gamma" }, titles.Select(x => x.Title));

        var newest = await db.Items.SearchAsync(new MemoryItemQuery { Sort = MemoryItemSort.UpdatedDesc });
        Assert.Equal("Beta", newest[0].Title);

        var oldestCreated = await db.Items.SearchAsync(new MemoryItemQuery { Sort = MemoryItemSort.CreatedDesc });
        Assert.Equal("Gamma", oldestCreated[0].Title);

        var page = await db.Items.SearchAsync(new MemoryItemQuery
        {
            Skip = 1,
            Take = 1,
            Sort = MemoryItemSort.TitleAsc
        });
        Assert.Single(page);
        Assert.Equal("Beta", page[0].Title);
    }
    [Fact]
    public async Task GetAllTags_CountsAndOrdersByFrequency()
    {
        await using var db = new TestDatabase();
        await db.InitializeAsync();

        db.Items.Add(TestDatabase.NewItem("A", tagsCsv: ",英语,四级,"));
        db.Items.Add(TestDatabase.NewItem("B", tagsCsv: ",英语,"));
        db.Items.Add(TestDatabase.NewItem("C", tagsCsv: ",数学,"));
        await db.Items.SaveChangesAsync();

        var tags = await db.Items.GetAllTagsAsync();
        Assert.Equal(3, tags.Count);
        Assert.Equal("英语", tags[0]);
        Assert.Contains("四级", tags);
        Assert.Contains("数学", tags);
    }

    [Fact]
    public async Task ReviewStates_DueQueueOrdersAndCounts()
    {
        await using var db = new TestDatabase();
        await db.InitializeAsync();

        var now = db.Clock.UtcNow;
        var ids = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            var card = TestDatabase.NewItem("卡" + i);
            db.Items.Add(card);
            ids.Add(card.Id);
        }

        await db.Items.SaveChangesAsync();

        db.States.Add(new ReviewState { MemoryItemId = ids[0], NextReviewAt = now.AddHours(-2), Status = ReviewCardStatus.New });
        db.States.Add(new ReviewState { MemoryItemId = ids[1], NextReviewAt = now.AddHours(-1), Status = ReviewCardStatus.Review, TotalReviews = 3 });
        db.States.Add(new ReviewState { MemoryItemId = ids[2], NextReviewAt = now.AddHours(1), Status = ReviewCardStatus.New });
        db.States.Add(new ReviewState { MemoryItemId = ids[3], NextReviewAt = now.AddHours(-3), Status = ReviewCardStatus.New });
        await db.States.SaveChangesAsync();

        var due = await db.States.GetDueAsync(now, 10, 10);
        Assert.Equal(3, due.Count);
        Assert.Equal(ids[3], due[0].MemoryItemId);
        Assert.Equal(ids[0], due[1].MemoryItemId);
        Assert.Equal(ids[1], due[2].MemoryItemId);

        Assert.Equal(3, await db.States.CountDueAsync(now));
        Assert.Equal(2, await db.States.CountDueAsync(now.AddHours(-1.5)));
        Assert.Equal(2, await db.States.CountNewDueAsync(now));
        Assert.Equal(3, await db.States.CountNewAsync());

        // limit 只管复习卡名额，新卡另有 maxNew 名额
        var limited = await db.States.GetDueAsync(now, 2, 1);
        Assert.Equal(2, limited.Count);
        Assert.Equal(ids[3], limited[0].MemoryItemId);
        Assert.Equal(ids[1], limited[1].MemoryItemId);

        Assert.NotNull(await db.States.GetAsync(ids[0]));
        var states = await db.States.GetByItemIdsAsync(ids);
        Assert.Equal(4, states.Count);
    }

    [Fact]
    public async Task ReviewLogs_WriteAndReadByTimeRange()
    {
        await using var db = new TestDatabase();
        await db.InitializeAsync();

        var now = db.Clock.UtcNow;
        var card = TestDatabase.NewItem("日志卡");
        db.Items.Add(card);
        await db.Items.SaveChangesAsync();

        db.Logs.Add(new ReviewLog { MemoryItemId = card.Id, ReviewedAt = now.AddDays(-2), Rating = 2, StatusAfter = ReviewCardStatus.Review });
        db.Logs.Add(new ReviewLog { MemoryItemId = card.Id, ReviewedAt = now.AddDays(-1), Rating = 0, StatusAfter = ReviewCardStatus.Relearning });
        db.Logs.Add(new ReviewLog { MemoryItemId = card.Id, ReviewedAt = now, Rating = 3, StatusAfter = ReviewCardStatus.Review });
        await db.Logs.SaveChangesAsync();

        Assert.Equal(3, await db.Logs.CountAsync());

        var since = await db.Logs.GetSinceAsync(now.AddDays(-1));
        Assert.Equal(2, since.Count);
        Assert.True(since[0].ReviewedAt <= since[1].ReviewedAt);

        var recent = await db.Logs.GetRecentAsync(2);
        Assert.Equal(2, recent.Count);
        Assert.Equal(3, recent[0].Rating);
        Assert.Empty(await db.Logs.GetRecentAsync(0));
    }

    [Fact]
    public async Task ReviewLogs_TotalsAggregateAllHistory()
    {
        await using var db = new TestDatabase();
        await db.InitializeAsync();

        Assert.Equal(new ReviewLogTotals(0, 0, 0), await db.Logs.GetTotalsAsync());

        var card = TestDatabase.NewItem("聚合卡");
        db.Items.Add(card);
        await db.Items.SaveChangesAsync();

        // 跨度远超 400 天，验证聚合不受统计窗口限制
        db.Logs.Add(new ReviewLog { MemoryItemId = card.Id, ReviewedAt = db.Clock.UtcNow.AddDays(-900), Rating = 0, ElapsedMilliseconds = 1000 });
        db.Logs.Add(new ReviewLog { MemoryItemId = card.Id, ReviewedAt = db.Clock.UtcNow.AddDays(-800), Rating = 1, ElapsedMilliseconds = 2000 });
        db.Logs.Add(new ReviewLog { MemoryItemId = card.Id, ReviewedAt = db.Clock.UtcNow.AddDays(-700), Rating = 3, ElapsedMilliseconds = 3000 });
        await db.Logs.SaveChangesAsync();

        var totals = await db.Logs.GetTotalsAsync();

        Assert.Equal(3, totals.Total);
        Assert.Equal(2, totals.Recalled);                     // rating 0（忘记）不计入
        Assert.Equal(2000d, totals.AverageElapsedMilliseconds, 6);
    }
}