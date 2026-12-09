using System;
using Ebbinghaus.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Ebbinghaus.App.Views;

/// <summary>学习统计：六项指标 + 近 14 天趋势 + 本次会话评分分布。</summary>
public sealed partial class StatisticsPage : Page
{
    private bool _loaded;

    public StatisticsViewModel ViewModel { get; } = new();

    public StatisticsPage()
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

        if (ViewModel.RefreshCommand.CanExecute(null))
            await ViewModel.RefreshCommand.ExecuteAsync(null);
    }
}