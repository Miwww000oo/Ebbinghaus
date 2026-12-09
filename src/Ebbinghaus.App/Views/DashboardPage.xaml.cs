using System;
using Ebbinghaus.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Ebbinghaus.App.Views;

/// <summary>学习首页：欢迎卡 + 指标 + 近 7 天趋势 + 最近添加 + 快捷入口。</summary>
public sealed partial class DashboardPage : Page
{
    private bool _loaded;

    public DashboardViewModel ViewModel { get; } = new();

    public DashboardPage()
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

    private void OnStartReview(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(ReviewPage), null);

    private void OnAddKnowledge(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(CardEditorPage), null);

    private void OnOpenLibrary(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(LibraryPage), null);

    private void OnOpenStatistics(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(StatisticsPage), null);
}