using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Application.Models;
using Ebbinghaus.Application.Services;
using Ebbinghaus.Domain.Algorithms;
using Ebbinghaus.Domain.Content;
using Ebbinghaus.Domain.Entities;

namespace Ebbinghaus.Application.Tests;

/// <summary>复习编排：今日队列的到期/软删/新卡上限，以及评分落库。</summary>
public sealed class ReviewServiceTests
{
    private readonly FakeStore _store = new();
    private readonly FakeClock _clock = new(new DateTimeOffset(2024, 5, 20, 12, 0, 0, TimeSpan.Zero));
    private readonly FakeSettingsService _settings = new();
    private readonly MemoryItemService _cards;
    private readonly ReviewService _service;

    public ReviewServiceTests()
    {
        _cards = new MemoryItemService(
            new FakeMemoryItemRepository(_store),
            new FakeReviewStateRepository(_store),
            new FakeFileStorage(),
            _clock);

        _service = new ReviewService(
            new FakeMemoryItemRepository(_store),
            new FakeReviewStateRepository(_store),
            new FakeReviewLogRepository(_store),
            new Sm2ReviewScheduler(),
            _clock,
            _settings);
    }

    private Task<MemoryItemDetail> AddCardAsync(string front) => _cards.CreateAsync(new SaveCardRequest
    {
        Kind = MemoryContentKind.Word,
        Front = front,
        Back = front + "的释义"
    });

    private ReviewState StateOf(Guid id) => _store.States.Single(x => x.MemoryItemId == id);

    [Fact]
    public async Task GetQueueAsync_只有到期卡片进入队列()
    {
        var due = await AddCardAsync("due");
        var future = await AddCardAsync("future");

        // 手动把第二张推到 5 天后，模拟刚复习过
        var futureState = StateOf(future.Id);
        futureState.NextReviewAt = _clock.UtcNow.AddDays(5);
        futureState.Status = ReviewCardStatus.Review;

        var queue = await _service.GetQueueAsync();

        var card = Assert.Single(queue);
        Assert.Equal(due.Id, card.Id);
        Assert.True(card.IsNew);
        Assert.Equal("due", card.Front);
        Assert.Equal("due的释义", card.Back);
    }

    [Fact]
    public async Task GetQueueAsync_已软删除卡片_不出现在队列()
    {
        var keep = await AddCardAsync("keep");
        var removed = await AddCardAsync("removed");

        await _cards.DeleteAsync(removed.Id);

        var card = Assert.Single(await _service.GetQueueAsync());
        Assert.Equal(keep.Id, card.Id);
    }

    [Fact]
    public async Task GetQueueAsync_limit为零_直接返回空()
    {
        await AddCardAsync("apple");

        Assert.Empty(await _service.GetQueueAsync(0));
    }
    [Fact]
    public async Task GetQueueAsync_三十张新卡_只放每日上限那么多张()
    {
        _settings.Current = new AppSettings { NewCardsPerDay = 20 };

        for (var i = 0; i < 30; i++)
            await AddCardAsync("word" + i);

        var queue = await _service.GetQueueAsync();

        // 每日新卡上限来自设置，避免一次涌入几百张
        Assert.Equal(20, queue.Count);
        Assert.All(queue, card => Assert.True(card.IsNew));
    }

    [Fact]
    public async Task GetQueueAsync_每日新卡上限为零_只出复习卡()
    {
        _settings.Current = new AppSettings { NewCardsPerDay = 0 };

        var review = await AddCardAsync("review");
        StateOf(review.Id).Status = ReviewCardStatus.Review;
        StateOf(review.Id).NextReviewAt = _clock.UtcNow.AddMinutes(-1);

        await AddCardAsync("new");

        var queue = await _service.GetQueueAsync();

        var card = Assert.Single(queue);
        Assert.False(card.IsNew);
    }

    [Fact]
    public async Task GetQueueAsync_今天已学过的新卡_占掉每日额度()
    {
        _settings.Current = new AppSettings { NewCardsPerDay = 2 };

        for (var i = 0; i < 5; i++)
            await AddCardAsync("word" + i);

        // 今天已经首次复习过 2 张，额度用完，剩下 3 张新卡今天不该再出现
        await _service.SubmitAsync(_store.Items[0].Id, ReviewRating.Good);
        await _service.SubmitAsync(_store.Items[1].Id, ReviewRating.Good);

        Assert.Empty(await _service.GetQueueAsync());
    }

    [Fact]
    public async Task GetQueueAsync_新卡上限只约束新卡_复习卡不受影响()
    {
        for (var i = 0; i < 25; i++)
        {
            var card = await AddCardAsync("review" + i);
            var state = StateOf(card.Id);
            state.Status = ReviewCardStatus.Review;
            state.RepetitionCount = 3;
            state.IntervalDays = 5;
            state.NextReviewAt = _clock.UtcNow.AddMinutes(-1);
        }

        for (var i = 0; i < 5; i++)
            await AddCardAsync("new" + i);

        var queue = await _service.GetQueueAsync();

        Assert.Equal(30, queue.Count);
        Assert.Equal(25, queue.Count(x => !x.IsNew));
        Assert.Equal(5, queue.Count(x => x.IsNew));
    }

    [Fact]
    public async Task GetQueueAsync_大批新卡_不会把到期复习卡挤出队列()
    {
        _settings.Current = new AppSettings { NewCardsPerDay = 10 };

        // 250 张新卡的到期时间都早于复习卡；共用一个 Take 窗口时复习卡会被整个挤出去
        for (var i = 0; i < 250; i++)
        {
            var card = await AddCardAsync("new" + i);
            StateOf(card.Id).NextReviewAt = _clock.UtcNow.AddHours(-2);
        }

        for (var i = 0; i < 5; i++)
        {
            var card = await AddCardAsync("review" + i);
            var state = StateOf(card.Id);
            state.Status = ReviewCardStatus.Review;
            state.NextReviewAt = _clock.UtcNow.AddHours(-1);
        }

        var queue = await _service.GetQueueAsync();

        Assert.Equal(5, queue.Count(x => !x.IsNew));
        Assert.Equal(10, queue.Count(x => x.IsNew));
    }

    [Fact]
    public async Task CountDueAsync_与队列长度一致()
    {
        _settings.Current = new AppSettings { NewCardsPerDay = 3 };

        for (var i = 0; i < 10; i++)
        {
            var card = await AddCardAsync("new" + i);
            StateOf(card.Id).NextReviewAt = _clock.UtcNow.AddHours(-2);
        }

        for (var i = 0; i < 4; i++)
        {
            var card = await AddCardAsync("review" + i);
            var state = StateOf(card.Id);
            state.Status = ReviewCardStatus.Review;
            state.NextReviewAt = _clock.UtcNow.AddHours(-1);
        }

        var queue = await _service.GetQueueAsync();

        Assert.Equal(7, queue.Count);
        Assert.Equal(queue.Count, await _service.CountDueAsync());
    }

    [Fact]
    public async Task SubmitAsync_记住_写一条日志并推进状态()
    {
        var created = await AddCardAsync("apple");

        var receipt = await _service.SubmitAsync(created.Id, ReviewRating.Good, 1234);

        var log = Assert.Single(_store.Logs);
        Assert.Equal(created.Id, log.MemoryItemId);
        Assert.Equal((int)ReviewRating.Good, log.Rating);
        Assert.Equal(0d, log.PreviousIntervalDays, 6);
        Assert.Equal(1d, log.NextIntervalDays, 6);
        Assert.Equal(2.5d, log.EaseFactorAfter, 6);
        Assert.Equal(1234, log.ElapsedMilliseconds);
        Assert.Equal(ReviewCardStatus.Review, log.StatusAfter);
        Assert.Equal(_clock.UtcNow, log.ReviewedAt);

        var state = StateOf(created.Id);
        Assert.Equal(1, state.TotalReviews);
        Assert.Equal(ReviewCardStatus.Review, state.Status);
        Assert.Equal(_clock.UtcNow, state.LastReviewedAt!.Value);
        Assert.Equal(_clock.UtcNow.AddDays(1), state.NextReviewAt);
        Assert.Equal(1d, state.IntervalDays, 6);

        Assert.Equal(1d, receipt.Interval.TotalDays, 6);
        Assert.Equal(_clock.UtcNow.AddDays(1), receipt.NextReviewAt);
        Assert.Equal(ReviewRating.Good, receipt.Rating);
        Assert.False(string.IsNullOrWhiteSpace(receipt.IntervalText));
    }
    [Fact]
    public async Task SubmitAsync_连续三次记住_间隔递增()
    {
        var created = await AddCardAsync("apple");

        var first = await _service.SubmitAsync(created.Id, ReviewRating.Good);
        var second = await _service.SubmitAsync(created.Id, ReviewRating.Good);
        var third = await _service.SubmitAsync(created.Id, ReviewRating.Good);

        // 1 天 → 3 天 → 3 × EF(2.5) = 7.5 天
        Assert.Equal(1d, first.Interval.TotalDays, 6);
        Assert.Equal(3d, second.Interval.TotalDays, 6);
        Assert.Equal(7.5d, third.Interval.TotalDays, 6);
        Assert.True(second.Interval > first.Interval);
        Assert.True(third.Interval > second.Interval);

        Assert.Equal(3, _store.Logs.Count);
        Assert.Equal(3, StateOf(created.Id).TotalReviews);
    }

    [Fact]
    public async Task SubmitAsync_忘记_日志留存上次间隔并把卡打回重学()
    {
        var created = await AddCardAsync("apple");

        await _service.SubmitAsync(created.Id, ReviewRating.Good);
        await _service.SubmitAsync(created.Id, ReviewRating.Again, -5);

        var log = _store.Logs[^1];
        Assert.Equal(1d, log.PreviousIntervalDays, 6);
        Assert.Equal(TimeSpan.FromMinutes(10).TotalDays, log.NextIntervalDays, 6);
        Assert.Equal(0, log.ElapsedMilliseconds);      // 负数被夹到 0
        Assert.Equal(ReviewCardStatus.Relearning, log.StatusAfter);

        var state = StateOf(created.Id);
        Assert.Equal(2, state.TotalReviews);
        Assert.Equal(1, state.LapseCount);
        Assert.Equal(0, state.RepetitionCount);
        Assert.Equal(_clock.UtcNow.AddMinutes(10), state.NextReviewAt);
    }

    [Fact]
    public async Task GetForecastAsync_返回四档预测()
    {
        var created = await AddCardAsync("apple");

        var forecasts = await _service.GetForecastAsync(created.Id);

        Assert.Equal(4, forecasts.Count);
        Assert.Equal(ReviewRating.Again, forecasts[0].Rating);
        Assert.Equal(ReviewRating.Easy, forecasts[3].Rating);
    }

    [Fact]
    public async Task CountDueAsync与CountNewAsync_与仓储一致()
    {
        var a = await AddCardAsync("a");
        var b = await AddCardAsync("b");

        StateOf(b.Id).NextReviewAt = _clock.UtcNow.AddDays(3);

        Assert.Equal(1, await _service.CountDueAsync());
        Assert.Equal(2, await _service.CountNewAsync());
        Assert.Equal(ReviewCardStatus.New, StateOf(a.Id).Status);
    }
}