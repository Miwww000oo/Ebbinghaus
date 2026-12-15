using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.App.Splash;
using Ebbinghaus.App.Views;
using Ebbinghaus.Application.Abstractions;
using Ebbinghaus.Application.Models;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using Windows.Foundation;
using Windows.Graphics;

namespace Ebbinghaus.App.Controls;

public sealed partial class MainShell : UserControl
{
    private sealed record Route(string Tag, string Title, Type PageType);

    private static readonly Route[] Routes =
    {
        new("home", "学习首页", typeof(DashboardPage)),
        new("review", "今日复习", typeof(ReviewPage)),
        new("library", "我的知识库", typeof(LibraryPage)),
        new("statistics", "学习统计", typeof(StatisticsPage)),
        new("calendar", "学习日历", typeof(CalendarPage)),
        new("settings", "设置", typeof(SettingsPage))
    };

    private static readonly double ExpandedNavWidth = 212;
    private static readonly double CompactNavWidth = 76;
    private static readonly double CompactBreakpoint = 1000;

    private ElementTheme _currentTheme = ElementTheme.Default;
    private bool _syncingSelection;
    private bool _initialized;
    private bool _initializing;
    private bool _isCompact;
    private bool _chromeReady;
    private double _notedWidth;
    private double _notedHeight;
    private double _capsuleX;
    private double _capsuleY;
    private Storyboard? _capsuleStoryboard;
    private string _currentTag = "home";
    private Page? _activePage;
    private CardEditorPage? _activeEditor;
    private bool _prewarmScheduled;
    private bool _closed;

    /// <summary>主界面完成首次布局，可以进入启动画面淡出阶段。</summary>
    public event EventHandler? ShellReady;

    private readonly Window _owner;

    /// <summary>标题栏拖动区；主界面挂进窗口后再交给 Window.SetTitleBar。</summary>
    public UIElement TitleBarDragStrip => DragStrip;

    /// <summary>启动画面配置：同步读 splash.json，遮罩期间数据服务还没好，不能走数据库设置。</summary>
    private readonly SplashConfig _splashConfig = SplashConfigLoader.Load();

    /// <summary>
    /// 主页面实例缓存：切页只换 Content，不再每次重建视觉树和玻璃画刷。
    /// 每块玻璃面板首次布局要建一条折射着色器管线（约 5–10ms），整页重建就是切页那一下卡顿的来源。
    /// </summary>
    private readonly Dictionary<string, Page> _pageCache = new();

    public MainShell(Window owner)
    {
        _owner = owner;
        InitializeComponent();
        _owner.Closed += OnClosed;

        // 窗口级配置由轻量 MainWindow 负责；这里只把主题接到同一个窗口。
        MaterialHelper.ApplyTitleBar(_owner, false);
        MaterialHelper.Apply(_owner);

        RootGrid.Loaded += OnRootLoaded;
        RootGrid.SizeChanged += OnRootSizeChanged;
        RootGrid.ActualThemeChanged += (_, _) =>
        {
            ApplyChromeTheme();
            ApplyBackdropLayer();
        };
        _owner.Activated += OnWindowActivated;

        // 导航条目尺寸变了（首次布局、窗口变窄）都要把胶囊重新对齐。
        NavItems.SizeChanged += (_, _) => SyncCapsule(animate: false);

        // 帧时间探针：滚轮与按下也要打标签 —— 列表滚动发生在内层 ScrollViewer 上，
        // 边缘模糊那条「scroll」标签不触发，不补的话这些慢帧会全被记成空闲。
        RootGrid.AddHandler(UIElement.PointerWheelChangedEvent,
            new PointerEventHandler((_, _) => FrameProbe.Tag("wheel")), true);
        RootGrid.AddHandler(UIElement.PointerPressedEvent,
            new PointerEventHandler((_, _) => FrameProbe.Tag("press")), true);

        _owner.Closed += (_, _) => FrameProbe.Flush();
    }

    private void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        _chromeReady = true;
        ApplyChromeTheme();
        ShellReady?.Invoke(this, EventArgs.Empty);
    }

    private void ApplyBackdropLayer()
    {
        // 两个主题都是不透明的纯色画布（浅色纯白、深色深灰）：背景层全不透明，桌面透不进来；
        // 色块与光带整层关掉 —— 背景一有颜色，眼睛就不知道该看哪了。
        BackdropLayer.Opacity = 1.0;
        AmbientLayer.Visibility = Visibility.Collapsed;
    }

    private bool _backdropApplied;

    /// <summary>
    /// 窗口材质要在窗口真正激活之后才装得上：加载时探测能力会误报不支持，
    /// 激活后同一探测才给出真实结果。
    /// </summary>
    private void OnWindowActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated || _backdropApplied)
            return;

        _backdropApplied = true;
        MaterialHelper.Apply(_owner);
        ApplyBackdropLayer();
        ScrollBlur.Refresh();
    }

    /// <summary>由 App 调用：初始化数据服务并装载首页；启动状态显示在主窗口的轻量启动层上。</summary>
    public async Task<bool> InitializeAsync(SplashView splash, Task? dataInitialization = null)
    {
        if (_initializing)
            return false;

        _initializing = true;
        splash.ShowLoading(_splashConfig);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        try
        {
            // 数据服务与模型预热都放在后台；App 可以更早启动它，与主界面 XAML 创建并行。
            // UI 线程只等结果，圆环继续由合成器驱动；await 仍保证导航在数据就绪之后。
            await (dataInitialization ?? Task.Run(() => AppServices.InitializeAsync()));
            FrameProbe.Note($"启动 · 数据服务 {watch.ElapsedMilliseconds} ms");

            _currentTheme = ThemeHelper.Parse(AppServices.CurrentSettings.Theme);
            ApplyTheme(_currentTheme);
            splash.RequestedTheme = _currentTheme;
            MaterialHelper.ApplyTitleBar(_owner, splash.ActualTheme == ElementTheme.Dark);
            FrameProbe.Note($"启动 · 主题 {watch.ElapsedMilliseconds} ms");

            _initialized = true;

            var startTag = AppServices.CurrentSettings.StartWithReview ? "review" : "home";
            SelectTag(startTag);
            SyncCapsule(animate: false);
            FrameProbe.Note($"启动 · 导航到首页 {watch.ElapsedMilliseconds} ms");

            GlassSupport.Report(LiquidGlassWinUI.LiquidGlassBrush.LastError);
            GlassProbe.Visibility = Visibility.Collapsed;
            FrameProbe.Note($"启动 · 玻璃探测 {watch.ElapsedMilliseconds} ms");

            // 实测日志要能自己说明是在什么条件下量的：真折射有没有开。
            // 窗口尺寸与缩放等第一次 SizeChanged 再记 —— 这时布局已经走完，ActualWidth 才是真值。
            FrameProbe.Note($"真折射 {(GlassSupport.Available ? "已启用" : $"未启用（{GlassSupport.FailureReason}）")}");

            // 最短展示时长：配置值与真实加载完成时刻取大，配置不会成为启动的瓶颈。
            var remaining = _splashConfig.MinimumDurationMs - (int)watch.ElapsedMilliseconds;
            if (remaining > 0)
                await Task.Delay(remaining);

            FrameProbe.Note($"启动 · 主界面就绪 {watch.ElapsedMilliseconds} ms");
            return true;
        }
        catch (Exception ex)
        {
            App.LogError("MainShell.InitializeAsync", ex);
            splash.ShowFailure(_splashConfig);
            return false;
        }
        finally
        {
            _initializing = false;
        }
    }

    /// <summary>等当前页面与主界面各层完成实际布局，并观察到一次真实帧渲染后再留 80ms 合成余量。</summary>
    public async Task WaitForShellReadyAsync()
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            var currentContent = (FrameworkElement?)_activeEditor ?? _activePage;
            var pageReady = currentContent is not null
                            && currentContent.IsLoaded
                            && currentContent.ActualWidth > 0
                            && currentContent.ActualHeight > 0;
            var shellReady = pageReady
                             && NavPanel.ActualWidth > 0
                             && PageTitle.ActualWidth > 0
                             && ContentHost.ActualWidth > 0;

            if (shellReady)
                break;

            await Task.Delay(30);
        }

        var frameRendered = new TaskCompletionSource();
        void OnRendered(object? sender, object e) => frameRendered.TrySetResult();
        CompositionTarget.Rendering += OnRendered;
        try
        {
            await Task.WhenAny(frameRendered.Task, Task.Delay(120));
        }
        finally
        {
            CompositionTarget.Rendering -= OnRendered;
        }

        await Task.Delay(80);
    }

    private void SelectTag(string tag)
    {
        var route = Routes.FirstOrDefault(r => r.Tag == tag);
        if (route is null)
            return;

        _currentTag = tag;
        var button = FindNavButton(tag);
        if (button is not null)
        {
            if (button.IsChecked == true)
            {
                NavigateTo(route);
                return;
            }

            _syncingSelection = true;
            button.IsChecked = true;
            _syncingSelection = false;
        }

        NavigateTo(route);
    }

    private RadioButton? FindNavButton(string tag)
    {
        // 导航项在 XAML 里都有名字，直接按名字取，不依赖视觉树是否已经实现。
        var name = tag switch
        {
            "home" => "NavHome",
            "review" => "NavReview",
            "library" => "NavLibrary",
            "statistics" => "NavStatistics",
            "calendar" => "NavCalendar",
            "settings" => "NavSettings",
            _ => null
        };

        if (name is not null && RootGrid.FindName(name) is RadioButton named)
            return named;

        return EnumerateButtons(NavPanel)
            .FirstOrDefault(b => string.Equals(b.Tag as string, tag, StringComparison.Ordinal));
    }

    private static IEnumerable<RadioButton> EnumerateButtons(DependencyObject root)
    {
        var stack = new Stack<DependencyObject>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            var count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(current);
            for (var i = 0; i < count; i++)
            {
                var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(current, i);
                if (child is RadioButton button)
                    yield return button;
                stack.Push(child);
            }
        }
    }

    private void NavItem_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton button)
            return;

        _currentTag = button.Tag as string ?? "home";
        SyncCapsule(animate: true);

        if (_syncingSelection || ContentHost is null)
            return;

        var route = Routes.FirstOrDefault(r => r.Tag == _currentTag);
        if (route is null)
            return;

        NavigateTo(route);
    }

    /// <summary>切到某个主页面：走缓存，不重建页面实例。页面里的「开始复习」「查看全部」也走这里。</summary>
    public void NavigateToTag(string tag) => SelectTag(tag);

    /// <summary>打开编辑器：每次新建一个实例（要带卡片 id），不进缓存。</summary>
    public void ShowEditor(Guid? cardId)
    {
        RemoveActiveEditor();

        if (_activePage is not null)
        {
            (_activePage as IShellPage)?.OnPageDeactivated();
            _activePage.Visibility = Visibility.Collapsed;
            _activePage = null;
        }

        var editor = new CardEditorPage
        {
            RequestedTheme = _currentTheme
        };

        _activeEditor = editor;
        ContentHost.Children.Add(editor);
        UpdateChrome(typeof(CardEditorPage), cardId);
        ScrollBlur.Attach(editor);
        Motion.EnterPage(editor, sheet: true);
        editor.LoadAsync(cardId);
    }

    /// <summary>从编辑器回到当前主页面（实例来自缓存，不重建）。</summary>
    public void CloseEditor()
        => ShowPage(Routes.FirstOrDefault(r => r.Tag == _currentTag) ?? Routes[0]);

    private void NavigateTo(Route route) => ShowPage(route);

    private void ShowPage(Route route)
    {
        RemoveActiveEditor();

        var page = GetOrCreatePage(route);
        if (page.RequestedTheme != _currentTheme)
            page.RequestedTheme = _currentTheme;

        if (ReferenceEquals(_activePage, page))
        {
            UpdateChrome(route.PageType, null);
            return;
        }

        if (_activePage is not null)
        {
            (_activePage as IShellPage)?.OnPageDeactivated();
            _activePage.Visibility = Visibility.Collapsed;
        }

        // 主页面留在 ContentHost 视觉树中通过 Visibility 切换：
        // LiquidGlassBrush（XamlCompositionBrushBase）一旦脱离视觉树就会触发 OnDisconnected 销毁全部合成画刷，
        // 再次切回时 40+ 块玻璃同帧 OnConnected 重建会造成 70ms+ 卡顿；常驻折叠时既保持管线就绪，又无后台采样开销。
        if (!ContentHost.Children.Contains(page))
            ContentHost.Children.Add(page);

        Canvas.SetZIndex(page, 0);
        page.IsHitTestVisible = true;
        page.Opacity = 1;
        page.Visibility = Visibility.Visible;
        _activePage = page;

        UpdateChrome(route.PageType, null);
        ScrollBlur.Attach(page);
        (page as IShellPage)?.OnPageActivated();
        Motion.EnterPage(page, sheet: false);
    }

    private void RemoveActiveEditor()
    {
        if (_activeEditor is null)
            return;

        ContentHost.Children.Remove(_activeEditor);
        _activeEditor = null;
    }

    /// <summary>启动画面移除后，利用主界面空闲帧在后台静默预热知识库页面与首屏折射画刷。</summary>
    public void ScheduleIdlePrewarm()
    {
        if (_prewarmScheduled)
            return;

        _prewarmScheduled = true;
        _ = PrewarmLibraryOnIdleAsync();
    }

    private async Task PrewarmLibraryOnIdleAsync()
    {
        try
        {
            await Task.Delay(250);

            if (_closed || !_initialized || _activeEditor is not null || _currentTag == "library" || _pageCache.ContainsKey("library"))
                return;

            var route = Routes.FirstOrDefault(r => r.Tag == "library");
            if (route is null)
                return;

            var enqueued = new TaskCompletionSource();
            if (!DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => enqueued.TrySetResult()))
                return;

            await enqueued.Task;

            if (_closed || !_initialized || _activeEditor is not null || _currentTag == "library" || _pageCache.ContainsKey("library"))
                return;

            FrameProbe.Tag("lib-prewarm");
            var libraryPage = (LibraryPage)GetOrCreatePage(route);
            libraryPage.BeginPrewarm();
            Canvas.SetZIndex(libraryPage, -1);
            libraryPage.IsHitTestVisible = false;
            // 用 0.4% 微小不透明度（8 位色深下约 1/255，肉眼不可见）强制合成器在预热帧里真实连接折射画刷；
            // 若设 0，WinUI 会跳过整棵子树的渲染提交与画刷连接，把 46 块画刷的连接全部推迟到首次点击那一帧。
            libraryPage.Opacity = 0.004;
            libraryPage.Visibility = Visibility.Visible;

            if (!ContentHost.Children.Contains(libraryPage))
                ContentHost.Children.Add(libraryPage);

            await libraryPage.PrewarmAsync();

            if (!_closed && !ReferenceEquals(_activePage, libraryPage))
            {
                libraryPage.Visibility = Visibility.Collapsed;
                Canvas.SetZIndex(libraryPage, 0);
            }
        }
        catch (Exception ex)
        {
            App.LogError("MainShell.PrewarmLibraryOnIdleAsync", ex);
        }
    }

    private Page GetOrCreatePage(Route route)
    {
        if (_pageCache.TryGetValue(route.Tag, out var cached))
            return cached;

        var page = (Page)Activator.CreateInstance(route.PageType)!;
        page.RequestedTheme = _currentTheme;
        _pageCache[route.Tag] = page;
        return page;
    }

    private void UpdateChrome(Type pageType, object? parameter)
    {
        if (pageType == typeof(CardEditorPage))
        {
            var editing = parameter is Guid;
            PageTitle.Text = editing ? "编辑知识" : "新建知识";
            AddKnowledgeButton.Visibility = Visibility.Collapsed;
            return;
        }

        var route = Routes.FirstOrDefault(r => r.PageType == pageType);
        if (route is null)
            return;

        PageTitle.Text = route.Title;
        AddKnowledgeButton.Visibility = route.Tag is "library" or "review" or "settings"
            ? Visibility.Collapsed
            : Visibility.Visible;
    }
    public void ApplyTheme(ElementTheme theme)
    {
        _currentTheme = theme;
        FrameProbe.Tag("theme");
        FrameProbe.Note($"主题 → {theme}");
        RootGrid.RequestedTheme = theme;
        ApplyChromeTheme();

        // 只立即刷新当前正在显示的页面；后台缓存页延迟到 ShowPage 切过去时再按需同步，
        // 避免在设置页拨动主题滑块的那一帧把后台 4–5 个隐藏页的重绘全挤进同一帧。
        var currentContent = (FrameworkElement?)_activeEditor ?? _activePage;
        if (currentContent is not null)
            currentContent.RequestedTheme = theme;
    }

    /// <summary>标题栏胶囊按钮与材质需要跟随当前主题重新着色。</summary>
    private void ApplyChromeTheme()
    {
        if (!_chromeReady)
            return;

        var isDark = RootGrid.ActualTheme == ElementTheme.Dark;

        MaterialHelper.ApplyTitleBar(_owner, isDark);
    }

    private async void ThemeButton_Click(object sender, RoutedEventArgs e)
    {
        _currentTheme = _currentTheme switch
        {
            ElementTheme.Default => ElementTheme.Light,
            ElementTheme.Light => ElementTheme.Dark,
            _ => ElementTheme.Default
        };

        ThemeHelper.Apply(_currentTheme);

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

    private void AddButton_Click(object sender, RoutedEventArgs e) => ShowEditor(null);

    /// <summary>窗口变窄时导航栏收缩为图标条（macOS 的自动折叠行为）。</summary>
    private void OnRootSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width != _notedWidth || e.NewSize.Height != _notedHeight)
        {
            _notedWidth = e.NewSize.Width;
            _notedHeight = e.NewSize.Height;

            // 所在显示器的工作区一起记下来：这台机器上挂着好几个虚拟显示器，
            // 帧节奏是显示通路给的，不记清楚就分不清是「应用慢」还是「这块屏只有这么快」。
            var appWindow = _owner.AppWindow;
            var area = appWindow is null
                ? null
                : DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Nearest);
            var screen = area is not null
                ? $" · 显示器工作区 {area.WorkArea.X},{area.WorkArea.Y} {area.WorkArea.Width}×{area.WorkArea.Height}"
                : string.Empty;

            FrameProbe.Note($"窗口 {e.NewSize.Width:N0}×{e.NewSize.Height:N0}"
                + $" · 缩放 {RootGrid.XamlRoot?.RasterizationScale ?? 1:N2}{screen}");
        }

        var compact = e.NewSize.Width < CompactBreakpoint;
        if (compact == _isCompact)
            return;

        _isCompact = compact;
        NavPanel.Width = compact ? CompactNavWidth : ExpandedNavWidth;

        var visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        LblHome.Visibility = visibility;
        LblReview.Visibility = visibility;
        LblLibrary.Visibility = visibility;
        LblStatistics.Visibility = visibility;
        LblCalendar.Visibility = visibility;
        LblSettings.Visibility = visibility;
        BrandText.Visibility = visibility;
        NavSectionLabel.Visibility = visibility;
        NavSectionLabel2.Visibility = visibility;

        NavFooterRow.HorizontalAlignment = compact ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        BrandRow.Margin = compact ? new Thickness(6, 0, 6, 16) : new Thickness(10, 0, 10, 16);

        // 条目宽度变了，等这一轮布局走完再把胶囊就位（不播动画）。
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => SyncCapsule(animate: false));
    }

    /// <summary>把选中胶囊对齐到当前选中的导航项；还没走完布局时排到下一轮再试。</summary>
    private void SyncCapsule(bool animate)
    {
        if (NavCapsule is null || NavItems is null)
            return;

        if (animate)
            FrameProbe.Tag("nav-capsule");

        var button = FindNavButton(_currentTag);
        if (button is null)
            return;

        if (button.ActualHeight > 0 && button.ActualWidth > 0)
        {
            MoveCapsuleTo(button, animate);
            return;
        }

        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => MoveCapsuleTo(FindNavButton(_currentTag), false));
    }

    /// <summary>胶囊滑动：位置用弹簧，材质或系统动画不可用时直接就位。</summary>
    private void MoveCapsuleTo(RadioButton? target, bool animate)
    {
        if (NavCapsule is null || NavItems is null || target is null)
            return;

        // 对齐到导航项模板的根（条目自带 6,1 的内缩），拿不到就退回控件本身。
        var source = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(target) > 0
                     && Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(target, 0) is FrameworkElement root
                     && root.ActualWidth > 0 && root.ActualHeight > 0
            ? root
            : target;

        if (source.ActualWidth <= 0 || source.ActualHeight <= 0)
            return;

        Point origin;
        try
        {
            // 胶囊与 NavItems 同处一行且都贴着行首，所以这里得到的坐标就是胶囊的平移量。
            origin = source.TransformToVisual(NavItems).TransformPoint(new Point(0, 0));
        }
        catch
        {
            return;
        }

        NavCapsule.Width = source.ActualWidth;
        NavCapsule.Height = source.ActualHeight;
        NavCapsule.Opacity = 1;

        // 连点导航时旧胶囊可能还在半途：先取当前实时位移并停掉旧动画，从半途平滑转向而不是瞬移跳到上一次终点。
        var startX = _capsuleX;
        var startY = _capsuleY;
        if (_capsuleStoryboard is not null)
        {
            startX = NavCapsuleOffset.X;
            startY = NavCapsuleOffset.Y;
            _capsuleStoryboard.Stop();
            _capsuleStoryboard = null;
            NavCapsuleOffset.X = startX;
            NavCapsuleOffset.Y = startY;
        }

        if (!animate || !MaterialHelper.AnimationsEnabled)
        {
            NavCapsuleOffset.X = origin.X;
            NavCapsuleOffset.Y = origin.Y;
            _capsuleX = origin.X;
            _capsuleY = origin.Y;
            return;
        }

        // 弹簧曲线采样成关键帧，驱动对象仍是胶囊自己的 TranslateTransform；位移为 0 的轴直接跳过。
        var storyboard = new Storyboard();
        if (Math.Abs(origin.X - startX) >= 0.5)
        {
            var animX = Motion.SpringFrames(startX, origin.X, 340, 0, Motion.Bouncy);
            Storyboard.SetTarget(animX, NavCapsuleOffset);
            Storyboard.SetTargetProperty(animX, "X");
            storyboard.Children.Add(animX);
        }
        else
        {
            NavCapsuleOffset.X = origin.X;
        }

        if (Math.Abs(origin.Y - startY) >= 0.5)
        {
            var animY = Motion.SpringFrames(startY, origin.Y, 340, 0, Motion.Bouncy);
            Storyboard.SetTarget(animY, NavCapsuleOffset);
            Storyboard.SetTargetProperty(animY, "Y");
            storyboard.Children.Add(animY);
        }
        else
        {
            NavCapsuleOffset.Y = origin.Y;
        }

        _capsuleX = origin.X;
        _capsuleY = origin.Y;

        if (storyboard.Children.Count == 0)
            return;

        _capsuleStoryboard = storyboard;
        storyboard.Completed += (_, _) =>
        {
            if (!ReferenceEquals(_capsuleStoryboard, storyboard))
                return;

            _capsuleStoryboard = null;
            NavCapsuleOffset.X = _capsuleX;
            NavCapsuleOffset.Y = _capsuleY;
            storyboard.Stop();
        };

        storyboard.Begin();
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        _closed = true;
        if (_initialized)
            _ = AppServices.DisposeAsync().AsTask();
    }
}