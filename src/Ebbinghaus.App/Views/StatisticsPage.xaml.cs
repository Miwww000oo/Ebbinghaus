using System;
using System.Threading.Tasks;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.App.ViewModels;
using Ebbinghaus.App.ViewModels.Items;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Ebbinghaus.App.Views;

/// <summary>学习统计：六项指标 + 近 14 天趋势 + 本次会话评分分布。</summary>
public sealed partial class StatisticsPage : Page, IShellPage
{
    private bool _loaded;

    public StatisticsViewModel ViewModel { get; } = new();

    public StatisticsPage()
    {
        InitializeComponent();
        DataContext = ViewModel;
        Loaded += OnPageLoaded;
        Unloaded += (_, _) => _loaded = false;
    }

    public void OnPageActivated()
    {
        if (IsLoaded)
            _ = ActivateAsync();
    }

    public void OnPageDeactivated() => _loaded = false;

    private void OnPageLoaded(object sender, RoutedEventArgs e) => _ = ActivateAsync();

    private async Task ActivateAsync()
    {
        if (_loaded)
            return;

        _loaded = true;

        if (ViewModel.RefreshCommand.CanExecute(null))
            await ViewModel.RefreshCommand.ExecuteAsync(null);
    }

    private void OnRatingBarLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not ProgressBar progress || progress.DataContext is not RatingBar item)
            return;

        Motion.Fill(progress, Math.Max(0, ViewModel.RatingBars.IndexOf(item)));
    }
}