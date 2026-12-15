using System.Threading.Tasks;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Ebbinghaus.App.Views;

/// <summary>学习首页：欢迎卡 + 指标 + 近 7 天趋势 + 最近添加 + 快捷入口。</summary>
public sealed partial class DashboardPage : Page, IShellPage
{
    private bool _loaded;
    private double _filledValue = double.NaN;
    private double _filledMaximum = double.NaN;

    public DashboardViewModel ViewModel { get; } = new();

    public DashboardPage()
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

        // 进度条只在目标变了的时候才重播铺开：数据没变时两条本来就停在终点，
        // 再播一遍只是白占 UI 线程（实测 fill 那两帧各占 70–120ms）。
        var value = ViewModel.GoalValue;
        var maximum = ViewModel.GoalMaximum;

        if (value.Equals(_filledValue) && maximum.Equals(_filledMaximum))
            return;

        _filledValue = value;
        _filledMaximum = maximum;

        Motion.Fill(GoalBar);
        Motion.Fill(ReviewedBar, 1);
    }

    /// <summary>主行动按钮：有到期卡片进复习，没有卡片直接开编辑，其余情况下按钮已是「今日复习已完成」。</summary>
    private void OnStartReview(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.CanStartReview)
        {
            if (ViewModel.ShowAddFirstCard)
                App.MainWindow?.ShowEditor(null);

            return;
        }

        App.MainWindow?.NavigateToTag("review");
    }

    private void OnAddKnowledge(object sender, RoutedEventArgs e) => App.MainWindow?.ShowEditor(null);

    private void OnOpenLibrary(object sender, RoutedEventArgs e) => App.MainWindow?.NavigateToTag("library");

    private void OnOpenStatistics(object sender, RoutedEventArgs e) => App.MainWindow?.NavigateToTag("statistics");
}