using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.App.ViewModels.Items;

namespace Ebbinghaus.App.ViewModels;

public sealed partial class LibraryViewModel : ViewModelBase
{
    private int _refreshVersion;
    private int _total;

    public ObservableCollection<CardRow> Cards { get; } = new();

    public ObservableCollection<string> TagOptions { get; } = new();

    [ObservableProperty]
    private string keyword = string.Empty;

    [ObservableProperty]
    private string? selectedTag;

    [ObservableProperty]
    private bool onlyFavorite;

    [ObservableProperty]
    private string countText = "共 0 张卡片";

    [ObservableProperty]
    private bool isEmpty;

    [ObservableProperty]
    private bool hasTags;

    /// <summary>首次进入页面：标签 + 列表。</summary>
    [RelayCommand]
    private async Task LoadAsync()
    {
        await LoadTagsAsync();
        await RefreshCoreAsync(backgroundPrewarm: false);
    }

    /// <summary>主界面空闲后台预热：拉取标签与首屏卡片并按更宽松的帧间隔逐行装填，不抢占前台交互帧。</summary>
    public async Task PrewarmAsync()
    {
        await LoadTagsAsync();
        await RefreshCoreAsync(backgroundPrewarm: true);
    }

    [RelayCommand]
    private Task RefreshAsync() => RefreshCoreAsync(backgroundPrewarm: false);

    private async Task RefreshCoreAsync(bool backgroundPrewarm)
    {
        var version = ++_refreshVersion;
        ClearError();

        try
        {
            var query = new MemoryItemQuery
            {
                Keyword = string.IsNullOrWhiteSpace(Keyword) ? null : Keyword.Trim(),
                Tag = string.IsNullOrWhiteSpace(SelectedTag) ? null : SelectedTag,
                OnlyFavorite = OnlyFavorite,
                Take = 200,
                Sort = MemoryItemSort.UpdatedDesc
            };

            var items = await AppServices.MemoryItems.SearchAsync(query);
            var total = await AppServices.MemoryItems.CountAsync(query);

            if (version != _refreshVersion)
                return;

            _total = total;

            var rows = new List<CardRow>(items.Count);
            foreach (var item in items)
                rows.Add(CardRow.From(item));

            // 查回来的列表和屏幕上的一模一样：不重建。
            // 一次重建要建 8 行 × 5 块玻璃 ≈ 40 条着色器管线，是知识库切页卡顿的全部来源。
            if (ContentSync.SameSequence(Cards, rows, static (a, b) => a.SameAs(b)))
            {
                UpdateCounts();
                return;
            }

            Cards.Clear();
            FrameProbe.Tag(backgroundPrewarm ? "lib-prewarm" : "library-load");

            if (backgroundPrewarm)
                await Task.Delay(16);

            // 首屏可见区（约 8 行）加 ItemsStackPanel CacheLength=1.0 缓冲区（约 8 行）共约 16 行会被立即实体化：
            // 对前 16 行逐帧插入（每帧 1 行 = 5 块轻量玻璃），防止第 11–16 行同帧扎堆创建；超出缓冲区的行由虚拟化接管，直接装入即可。
            const int visibleStaggerCount = 16;
            const int rowsPerYield = 1;
            var yieldDelayMs = backgroundPrewarm ? 16 : 1;

            for (var index = 0; index < rows.Count; index++)
            {
                // 期间又有刷新进来（连续输入关键词就会）：让位，别和新的结果叠在一起。
                if (version != _refreshVersion)
                    return;

                Cards.Add(rows[index]);

                if (index < visibleStaggerCount && ((index + 1) % rowsPerYield == 0))
                    await Task.Delay(yieldDelayMs);
            }

            UpdateCounts();
        }
        catch (Exception ex)
        {
            Report(ex, "加载知识库失败：");
        }
    }

    private async Task LoadTagsAsync()
    {
        try
        {
            var tags = await AppServices.MemoryItems.GetTagsAsync();

            // 标签没变就不动集合：清空再填会让下拉框把选项整批重建，还会把当前选中项顶掉。
            ContentSync.ReplaceIfChanged(TagOptions, tags, static (a, b) => string.Equals(a, b, StringComparison.Ordinal));

            HasTags = TagOptions.Count > 0;
        }
        catch (Exception ex)
        {
            Report(ex, "加载标签失败：");
        }
    }

    public async Task DeleteAsync(CardRow? row)
    {
        if (row is null)
            return;

        try
        {
            await AppServices.MemoryItems.DeleteAsync(row.Id);
            Cards.Remove(row);
            _total = Math.Max(0, _total - 1);
            UpdateCounts();
        }
        catch (Exception ex)
        {
            Report(ex, "删除卡片失败：");
        }
    }

    public async Task ToggleFavoriteAsync(CardRow? row)
    {
        if (row is null)
            return;

        try
        {
            var state = await AppServices.MemoryItems.ToggleFavoriteAsync(row.Id);
            row.IsFavorite = state;

            if (OnlyFavorite && !state)
            {
                Cards.Remove(row);
                _total = Math.Max(0, _total - 1);
                UpdateCounts();
            }
        }
        catch (Exception ex)
        {
            Report(ex, "更新收藏失败：");
        }
    }

    public void ResetFilters()
    {
        Keyword = string.Empty;
        SelectedTag = null;
        OnlyFavorite = false;
    }

    private void UpdateCounts()
    {
        // 列表一次只加载前 200 张，标题要显示筛选条件下的真实总数而不是当前页条数。
        CountText = $"共 {_total} 张卡片";
        IsEmpty = Cards.Count == 0;
    }
}