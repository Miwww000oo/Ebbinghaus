using System;
using Ebbinghaus.App.ViewModels;
using Ebbinghaus.App.ViewModels.Items;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Ebbinghaus.App.Views;

/// <summary>知识库：搜索 / 标签 / 收藏筛选 + 卡片列表 + 进入编辑或删除。</summary>
public sealed partial class LibraryPage : Page
{
    private bool _loaded;

    public LibraryViewModel ViewModel { get; } = new();

    public LibraryPage()
    {
        InitializeComponent();
        DataContext = ViewModel;
        Loaded += OnPageLoaded;
    }

    private async void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        if (_loaded)
            return;

        _loaded = true;

        if (ViewModel.LoadCommand.CanExecute(null))
            await ViewModel.LoadCommand.ExecuteAsync(null);
    }

    private async void OnKeywordChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox box)
            ViewModel.Keyword = box.Text ?? string.Empty;

        if (_loaded)
            await ViewModel.RefreshCommand.ExecuteAsync(null);
    }

    private async void OnTagChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox combo)
            ViewModel.SelectedTag = combo.SelectedItem as string;

        if (_loaded)
            await ViewModel.RefreshCommand.ExecuteAsync(null);
    }

    private async void OnFavoriteToggled(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleSwitch toggle)
            ViewModel.OnlyFavorite = toggle.IsOn;

        if (_loaded)
            await ViewModel.RefreshCommand.ExecuteAsync(null);
    }

    private async void OnClearFilters(object sender, RoutedEventArgs e)
    {
        ViewModel.ResetFilters();
        await ViewModel.RefreshCommand.ExecuteAsync(null);
    }

    private async void OnRefreshClick(object sender, RoutedEventArgs e)
        => await ViewModel.RefreshCommand.ExecuteAsync(null);

    private void OnCreateCard(object sender, RoutedEventArgs e)
        => Frame?.Navigate(typeof(CardEditorPage), null);

    private void OnItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is CardRow row)
            Frame?.Navigate(typeof(CardEditorPage), row.Id);
    }

    private async void OnToggleFavorite(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is CardRow row)
            await ViewModel.ToggleFavoriteAsync(row);
    }

    private async void OnDeleteCard(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not CardRow row)
            return;

        var dialog = new ContentDialog
        {
            Title = "删除这张卡片？",
            Content = $"「{row.Title}」以及它的复习记录会被一起删除，无法恢复。",
            PrimaryButtonText = "删除",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            await ViewModel.DeleteAsync(row);
    }
}