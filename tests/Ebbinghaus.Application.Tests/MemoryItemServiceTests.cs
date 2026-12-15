using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Application.Models;
using Ebbinghaus.Application.Services;
using Ebbinghaus.Domain.Algorithms;
using Ebbinghaus.Domain.Content;
using Ebbinghaus.Domain.Entities;

namespace Ebbinghaus.Application.Tests;

/// <summary>卡片 CRUD：落库、检索文本同步、软删除、收藏翻转、调度重置。</summary>
public sealed class MemoryItemServiceTests
{
    private readonly FakeStore _store = new();
    private readonly FakeClock _clock = new(new DateTimeOffset(2024, 5, 20, 12, 0, 0, TimeSpan.Zero));
    private readonly MemoryItemService _service;

    public MemoryItemServiceTests()
    {
        _service = new MemoryItemService(
            new FakeMemoryItemRepository(_store),
            new FakeReviewStateRepository(_store),
            new FakeFileStorage(),
            _clock);
    }

    private static SaveCardRequest Word(string front, string back, params string[] tags) => new()
    {
        Kind = MemoryContentKind.Word,
        Front = front,
        Back = back,
        Tags = tags
    };

    [Fact]
    public async Task CreateAsync_正常内容_卡片可查且立即可复习()
    {
        var detail = await _service.CreateAsync(Word("apple", "苹果", "英语", "水果"));

        // 卡片与调度状态必须成对落库，否则新卡不会进入今日队列
        Assert.Single(_store.Items);
        Assert.Single(_store.States);

        var loaded = await _service.GetAsync(detail.Id);

        Assert.NotNull(loaded);
        Assert.Equal("apple", loaded!.Content.Front);
        Assert.Equal("苹果", loaded.Content.Back);
        Assert.Equal(MemoryItemType.Word, loaded.ItemType);
        Assert.Equal(new[] { "英语", "水果" }, loaded.Tags);
        Assert.Equal(ReviewCardStatus.New, loaded.Status);

        // NextReviewAt 必须已经到期，否则创建完不会出现在今日队列
        var state = await new FakeReviewStateRepository(_store).GetAsync(detail.Id);
        Assert.NotNull(state);
        Assert.True(state!.NextReviewAt <= _clock.UtcNow);
    }
    [Fact]
    public async Task CreateAsync_搜索摘要_形态标签与预览正确()
    {
        await _service.CreateAsync(new SaveCardRequest
        {
            Kind = MemoryContentKind.QuestionAnswer,
            Front = "水的沸点是多少",
            Back = "100 摄氏度",
            Notes = "标准大气压",
            Tags = new[] { "物理" }
        });

        var summary = Assert.Single(await _service.SearchAsync(new MemoryItemQuery()));

        Assert.Equal(MemoryContentKind.QuestionAnswer, summary.Kind);
        Assert.Equal("问答", summary.KindText);
        Assert.Equal("水的沸点是多少", summary.Title);
        Assert.Equal("100 摄氏度", summary.Preview);
        Assert.Equal(new[] { "物理" }, summary.Tags);
        Assert.Equal(ReviewCardStatus.New, summary.Status);
        Assert.True(summary.DueAt <= _clock.UtcNow);
    }

    [Fact]
    public async Task CreateAsync_空内容_抛InvalidOperationException()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.CreateAsync(new SaveCardRequest()));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.CreateAsync(new SaveCardRequest { Front = "  ", Back = "\n", Notes = " " }));

        // 空内容不能留下半条脏数据
        Assert.Empty(_store.Items);
        Assert.Empty(_store.States);
    }

    [Fact]
    public async Task CreateAsync_仅有图片_允许创建()
    {
        var detail = await _service.CreateAsync(new SaveCardRequest
        {
            Kind = MemoryContentKind.Image,
            ImagePath = "attachments/cat.png"
        });

        Assert.Equal("attachments/cat.png", detail.Content.ImagePath);
        Assert.Equal("未命名卡片", _store.Items[0].Title);
    }
    [Fact]
    public async Task UpdateAsync_改标题与标签_检索文本随之更新()
    {
        var created = await _service.CreateAsync(Word("apple", "苹果", "英语"));

        var updated = await _service.UpdateAsync(created.Id, Word("banana", "香蕉", "水果"));

        Assert.Equal("banana", updated.Content.Front);
        Assert.Equal("香蕉", updated.Content.Back);
        Assert.Equal(new[] { "水果" }, updated.Tags);
        Assert.Equal("banana", _store.Items[0].Title);

        // SearchText 必须随之重建：新词能搜到，旧词必须搜不到
        Assert.Single(await _service.SearchAsync(new MemoryItemQuery { Keyword = "banana" }));
        Assert.Single(await _service.SearchAsync(new MemoryItemQuery { Keyword = "水果" }));
        Assert.Empty(await _service.SearchAsync(new MemoryItemQuery { Keyword = "apple" }));
        Assert.Empty(await _service.SearchAsync(new MemoryItemQuery { Keyword = "英语" }));
    }

    [Fact]
    public async Task UpdateAsync_不存在的卡片_抛InvalidOperationException()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.UpdateAsync(Guid.NewGuid(), Word("apple", "苹果")));
    }

    [Fact]
    public async Task DeleteAsync_软删除后_检索与详情都查不到()
    {
        var created = await _service.CreateAsync(Word("apple", "苹果"));

        Assert.True(await _service.DeleteAsync(created.Id));

        Assert.Empty(await _service.SearchAsync(new MemoryItemQuery()));
        Assert.Null(await _service.GetAsync(created.Id));
        Assert.NotNull(_store.Items[0].DeletedAt);

        // 重复删除返回 false，不抛异常
        Assert.False(await _service.DeleteAsync(created.Id));
    }

    [Fact]
    public async Task ToggleFavoriteAsync_连续调用_返回值与状态同步翻转()
    {
        var created = await _service.CreateAsync(Word("apple", "苹果"));

        Assert.True(await _service.ToggleFavoriteAsync(created.Id));
        Assert.True(_store.Items[0].IsFavorite);

        Assert.False(await _service.ToggleFavoriteAsync(created.Id));
        Assert.False(_store.Items[0].IsFavorite);

        // 卡片不存在时直接返回 false
        Assert.False(await _service.ToggleFavoriteAsync(Guid.NewGuid()));
    }
    [Fact]
    public async Task ResetScheduleAsync_复习过的卡_恢复成新卡且立即到期()
    {
        var created = await _service.CreateAsync(Word("apple", "苹果"));

        // 先真的复习一次，让状态离开「新卡」并带上间隔
        var review = new ReviewService(
            new FakeMemoryItemRepository(_store),
            new FakeReviewStateRepository(_store),
            new FakeReviewLogRepository(_store),
            new Sm2ReviewScheduler(),
            _clock,
            new FakeSettingsService());
        await review.SubmitAsync(created.Id, ReviewRating.Good, 1200);

        var before = _store.States[0];
        Assert.Equal(1, before.TotalReviews);
        Assert.Equal(ReviewCardStatus.Review, before.Status);
        Assert.Equal(1d, before.IntervalDays, 6);

        Assert.True(await _service.ResetScheduleAsync(created.Id));

        var after = _store.States[0];
        Assert.Equal(ReviewCardStatus.New, after.Status);
        Assert.Equal(0, after.TotalReviews);
        Assert.Equal(0, after.RepetitionCount);
        Assert.Equal(0, after.LapseCount);
        Assert.Equal(0d, after.IntervalDays, 6);
        Assert.Equal(2.5d, after.EaseFactor, 6);
        Assert.Null(after.LastReviewedAt);
        Assert.True(after.NextReviewAt <= _clock.UtcNow);

        var detail = await _service.GetAsync(created.Id);
        Assert.Equal(ReviewCardStatus.New, detail!.Status);
        Assert.Equal(0, detail.ReviewCount);
    }

    [Fact]
    public async Task ResetScheduleAsync_卡片不存在_返回false()
    {
        Assert.False(await _service.ResetScheduleAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetTagsAsync_多张卡片_汇总去重()
    {
        await _service.CreateAsync(Word("apple", "苹果", "英语", "水果"));
        await _service.CreateAsync(Word("pear", "梨", "英语"));
        await _service.CreateAsync(Word("plus", "加", "数学"));

        var tags = await _service.GetTagsAsync();

        Assert.Equal(3, tags.Count);
        Assert.Equal("英语", tags[0]);      // 出现两次，排最前
        Assert.Contains("水果", tags);
        Assert.Contains("数学", tags);
    }
}