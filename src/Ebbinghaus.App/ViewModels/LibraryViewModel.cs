using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.App.ViewModels.Items;

namespace Ebbinghaus.App.ViewModels;

public sealed partial class LibraryViewModel : ViewModelBase
{
    private int _refreshVersion;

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
        await RefreshAsync();
    }

    [RelayCommand]
    private async Task RefreshAsync()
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

            if (version != _refreshVersion)
                return;

            Cards.Clear();
            foreach (var item in items)
                Cards.Add(CardRow.From(item));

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

            TagOptions.Clear();
            foreach (var tag in tags)
                TagOptions.Add(tag);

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
        CountText = $"共 {Cards.Count} 张卡片";
        IsEmpty = Cards.Count == 0;
    }
}