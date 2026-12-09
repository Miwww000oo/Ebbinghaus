using System;
using System.Linq;
using System.Threading.Tasks;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.App.Views;
using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Application.Models;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;

namespace Ebbinghaus.App;

public sealed partial class MainWindow : Window
{
    private sealed record Route(string Tag, string Title, string Subtitle, Type PageType);

    private static readonly Route[] Routes =
    {
        new("home", "学习首页", "让今天的每一次学习，都成为长期记忆。", typeof(DashboardPage)),
        new("library", "我的知识库", "所有知识卡片都在这里，随时检索、编辑与整理。", typeof(LibraryPage)),
        new("review", "今日复习", "按艾宾浩斯节奏，把今天到期的卡片过一遍。", typeof(ReviewPage)),
        new("statistics", "学习统计", "看见坚持的轨迹，也看见记忆的强度。", typeof(StatisticsPage)),
        new("calendar", "学习日历", "每天复习了多少张，一眼就能看清。", typeof(CalendarPage)),
        new("settings", "设置", "外观、学习目标、数据目录与备份恢复。", typeof(SettingsPage))
    };

    private ElementTheme _currentTheme = ElementTheme.Default;
    private bool _syncingSelection;
    private bool _initialized;

    public MainWindow()
    {
        InitializeComponent();
        Closed += OnClosed;
    }

    /// <summary>由 App 在窗口显示后调用：先初始化数据服务，再装载首页。</summary>
    public async Task InitializeAsync()
    {
        ShowLoading(true);

        try
        {
            await AppServices.InitializeAsync();

            _currentTheme = ThemeHelper.Parse(AppServices.CurrentSettings.Theme);
            ApplyTheme(_currentTheme);

            _initialized = true;
            ShowLoading(false);

            var startTag = AppServices.CurrentSettings.StartWithReview ? "review" : "home";
            SelectTag(startTag);
        }
        catch (Exception ex)
        {
            ShowFailure(ex);
        }
    }

    private void ShowLoading(bool visible)
    {
        LoadingOverlay.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        LoadingErrorText.Visibility = Visibility.Collapsed;
        RetryButton.Visibility = Visibility.Collapsed;
    }

    private void ShowFailure(Exception ex)
    {
        LoadingOverlay.Visibility = Visibility.Visible;
        LoadingErrorText.Text = $"初始化失败：{ex.Message}";
        LoadingErrorText.Visibility = Visibility.Visible;
        RetryButton.Visibility = Visibility.Visible;
    }

    private async void RetryButton_Click(object sender, RoutedEventArgs e)
    {
        await InitializeAsync();
    }

    private void SelectTag(string tag)
    {
        var route = Routes.FirstOrDefault(r => r.Tag == tag);
        if (route is null)
            return;

        var target = FindNavigationItem(tag);
        if (target is not null && ReferenceEquals(RootNavigation.SelectedItem, target))
        {
            NavigateTo(route, null);
            return;
        }

        if (target is not null)
        {
            RootNavigation.SelectedItem = target;
            return;
        }

        NavigateTo(route, null);
    }

    private NavigationViewItem? FindNavigationItem(string tag)
    {
        foreach (var item in RootNavigation.MenuItems.Concat(RootNavigation.FooterMenuItems))
        {
            if (item is NavigationViewItem navigationItem &&
                string.Equals(navigationItem.Tag as string, tag, StringComparison.Ordinal))
            {
                return navigationItem;
            }
        }

        return null;
    }

    private void NavigateTo(Route route, object? parameter)
    {
        if (ContentFrame.CurrentSourcePageType == route.PageType && parameter is null)
        {
            UpdateChrome(route.PageType, null);
            return;
        }

        ContentFrame.Navigate(route.PageType, parameter, new EntranceNavigationTransitionInfo());
        UpdateChrome(route.PageType, parameter);
    }

    private void RootNavigation_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (_syncingSelection)
            return;

        if (args.SelectedItem is not NavigationViewItem item)
            return;

        var tag = item.Tag as string ?? "home";
        var route = Routes.FirstOrDefault(r => r.Tag == tag);

        if (route is null)
        {
            // 没有对应页面（例如「设置」之外的扩展位）。
            _syncingSelection = true;
            SelectedItemRestore(item);
            _syncingSelection = false;
            return;
        }

        NavigateTo(route, null);
    }

    private void SelectedItemRestore(NavigationViewItem item) => RootNavigation.SelectedItem = item;

    private void ContentFrame_Navigated(object sender, NavigationEventArgs e)
    {
        UpdateChrome(e.SourcePageType, e.Parameter);

        var route = Routes.FirstOrDefault(r => r.PageType == e.SourcePageType);
        if (route is null)
            return;

        var target = FindNavigationItem(route.Tag);
        if (target is null || ReferenceEquals(RootNavigation.SelectedItem, target))
            return;

        _syncingSelection = true;
        RootNavigation.SelectedItem = target;
        _syncingSelection = false;
    }

    private void UpdateChrome(Type pageType, object? parameter)
    {
        if (pageType == typeof(CardEditorPage))
        {
            var editing = parameter is Guid;
            PageTitle.Text = editing ? "编辑知识" : "新建知识";
            PageSubtitle.Text = editing
                ? "修改内容、标签或图片，保存后复习计划保持不变。"
                : "把新的知识点收进记忆库，剩下的交给复习计划。";
            AddKnowledgeButton.Visibility = Visibility.Collapsed;
            return;
        }

        var route = Routes.FirstOrDefault(r => r.PageType == pageType);
        if (route is null)
            return;

        PageTitle.Text = route.Title;
        PageSubtitle.Text = route.Subtitle;
        AddKnowledgeButton.Visibility = route.Tag is "library" or "review"
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    private void ApplyTheme(ElementTheme theme)
    {
        if (Content is FrameworkElement root)
            root.RequestedTheme = theme;
    }

    private async void ThemeButton_Click(object sender, RoutedEventArgs e)
    {
        _currentTheme = _currentTheme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
        ApplyTheme(_currentTheme);

        try
        {
            var settings = AppServices.CurrentSettings;
            var updated = new AppSettings
            {
                Theme = ThemeHelper.ToSetting(_currentTheme),
                DailyGoal = settings.DailyGoal,
                NewCardsPerDay = settings.NewCardsPerDay,
                StartWithReview = settings.StartWithReview
            };

            await AppServices.SaveSettingsAsync(updated);
        }
        catch
        {
            // 主题切换失败不影响当前会话的显示效果。
        }
    }

    private void AddButton_Click(object sender, RoutedEventArgs e)
    {
        ContentFrame.Navigate(typeof(CardEditorPage), null, new EntranceNavigationTransitionInfo());
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        if (_initialized)
            _ = AppServices.DisposeAsync().AsTask();
    }
}