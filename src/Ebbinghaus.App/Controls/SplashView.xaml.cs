using System;
using System.Numerics;
using System.Threading.Tasks;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.App.Splash;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Foundation;
using Windows.UI;

namespace Ebbinghaus.App.Controls;

/// <summary>
/// 启动画面：矢量艺术字「艾」固定在圆心，外侧 255° 加载弧线匀速循环。
/// 字、轨道和应用名不做位移动画；只有弧线旋转，因此运动不会干扰字形阅读。
///
/// 规格（docs/SPLASH-SPEC.md）与本轮设计补充：
/// · 唯一视觉重心是「艾」与同心圆组成的品牌标识，应用名和状态文案保持中性色。
/// · 标识高度 = 视口短边的 8%~12%，夹取 48~96px；四周留白不小于短边的 20%。
/// · 品牌色必须过当前画布的 3:1 非文本对比度门槛，不达标回落主题强调色。
/// · 就绪时只做 ≤240ms 的减速淡出；失败时弧线停止并同时显示错误文案与重试按钮。
/// </summary>
public sealed partial class SplashView : UserControl
{
    private const double LoadingTurnMs = 1400;
    private const double ArcSweepDegrees = 255;

    private SplashConfig _config = SplashConfig.Default;
    private Visual? _arcVisual;
    private ScalarKeyFrameAnimation? _loadingAnimation;
    private bool _loading;
    private bool _hiding;
    private int _brandColorRevision;

    public SplashView()
    {
        InitializeComponent();

        Root.SizeChanged += (_, _) => ApplyLayout();
        Loaded += (_, _) =>
        {
            ApplyLayout();
            EnsureArcVisual();
            if (_loading)
                StartLoadingAnimation();
        };
        ActualThemeChanged += (_, _) =>
        {
            // ThemeResource 在 ActualThemeChanged 的同步阶段可能仍是旧值；
            // 先立即算一遍，再在低优先级队列里按落定后的画刷复核一次。
            ApplyBrandColor();
            QueueBrandColorRefresh();
        };
        RetryButton.Click += (_, _) => RetryRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>失败态里点了「重新初始化」。</summary>
    public event EventHandler? RetryRequested;

    /// <summary>冷启动首帧：标识静止，暂不出现状态信息与运动。</summary>
    public void ShowInitial(SplashConfig config)
    {
        _config = config;
        _loading = false;
        _hiding = false;
        StopLoadingAnimation();

        Visibility = Visibility.Visible;
        Opacity = 1;
        ApplyBrand();
        ApplyLayout();

        LoadingArc.Visibility = Visibility.Collapsed;
        StatusText.Visibility = Visibility.Collapsed;
        ErrorText.Visibility = Visibility.Collapsed;
        RetryButton.Visibility = Visibility.Collapsed;
    }

    public void ShowLoading(SplashConfig config)
    {
        _config = config;
        _loading = true;
        _hiding = false;

        Visibility = Visibility.Visible;
        Opacity = 1;
        ApplyBrand();
        ApplyLayout();

        LoadingArc.Visibility = Visibility.Visible;
        StatusText.Text = config.LoadingText;
        StatusText.Visibility = Visibility.Visible;
        ErrorText.Visibility = Visibility.Collapsed;
        RetryButton.Content = config.RetryText;
        RetryButton.Visibility = Visibility.Collapsed;
        StartLoadingAnimation();
    }

    public void ShowFailure(SplashConfig config)
    {
        _config = config;
        _loading = false;
        _hiding = false;
        StopLoadingAnimation();

        Visibility = Visibility.Visible;
        Opacity = 1;
        ApplyBrand();
        ApplyLayout();

        LoadingArc.Visibility = Visibility.Collapsed;
        StatusText.Visibility = Visibility.Collapsed;
        ErrorText.Text = config.FailureText;
        ErrorText.Visibility = Visibility.Visible;
        RetryButton.Content = config.RetryText;
        RetryButton.Visibility = Visibility.Visible;
    }

    /// <summary>淡出并收起来。只有不透明度变化，不位移或缩放遮罩。</summary>
    public async Task HideAsync()
    {
        if (_hiding || Visibility != Visibility.Visible)
            return;

        _hiding = true;
        _loading = false;

        // 弧线由合成器线程驱动，淡出期间继续旋转；收起来之后再停。

        var duration = Math.Clamp(_config.FadeOutMs, 0, 240);
        Visual? visual = null;
        if (duration > 0 && Motion.Enabled)
        {
            try
            {
                // 淡出直接走合成器线程：底层首页在首帧布局/滚动数字时不会拖住淡出帧率。
                visual = ElementCompositionPreview.GetElementVisual(this);
                var compositor = visual.Compositor;
                var fade = compositor.CreateScalarKeyFrameAnimation();
                fade.InsertKeyFrame(0f, 1f);
                fade.InsertKeyFrame(1f, 0f, compositor.CreateCubicBezierEasingFunction(new Vector2(0.33f, 1f), new Vector2(0.68f, 1f)));
                fade.Duration = TimeSpan.FromMilliseconds(duration);
                visual.StartAnimation("Opacity", fade);
            }
            catch
            {
                visual = null;
            }

            if (visual is null)
            {
                var storyboard = new Storyboard();
                var fallback = new DoubleAnimation
                {
                    From = 1,
                    To = 0,
                    Duration = new Duration(TimeSpan.FromMilliseconds(duration)),
                    EasingFunction = Motion.Decelerate(3)
                };
                Storyboard.SetTarget(fallback, this);
                Storyboard.SetTargetProperty(fallback, "Opacity");
                storyboard.Children.Add(fallback);
                storyboard.Begin();
                await Task.Delay(duration);
                storyboard.Stop();
            }
            else
            {
                await Task.Delay(duration);
            }
        }

        Visibility = Visibility.Collapsed;
        StopLoadingAnimation();
        if (visual is not null)
        {
            visual.StopAnimation("Opacity");
            visual.Opacity = 1f;
        }
        Opacity = 1;
        _hiding = false;
    }

    private void StartLoadingAnimation()
    {
        if (!_loading || !EnsureArcVisual())
            return;

        StopLoadingAnimation();
        _arcVisual!.IsVisible = true;
        if (!Motion.Enabled)
        {
            // 系统关闭动画时保留静止弧线，配合状态文案仍能表达加载状态。
            _arcVisual!.RotationAngleInDegrees = 32;
            return;
        }

        _loadingAnimation ??= CreateLoadingAnimation();
        _arcVisual!.RotationAngleInDegrees = 0;
        _arcVisual.StartAnimation("RotationAngleInDegrees", _loadingAnimation);
    }

    private bool EnsureArcVisual()
    {
        if (_arcVisual is not null)
            return true;

        try
        {
            _arcVisual = ElementCompositionPreview.GetElementVisual(ArcHost);
            if (_arcVisual is null)
                return false;

            _arcVisual.RotationAxis = new Vector3(0, 0, 1);
            UpdateArcCenter();
            return true;
        }
        catch
        {
            // 元素尚未连上合成器时等 Loaded 再取；加载文案仍能表达当前状态。
            _arcVisual = null;
            return false;
        }
    }

    private ScalarKeyFrameAnimation CreateLoadingAnimation()
    {
        var compositor = _arcVisual!.Compositor;
        var linear = compositor.CreateLinearEasingFunction();
        var animation = compositor.CreateScalarKeyFrameAnimation();
        animation.InsertKeyFrame(0f, 0f, linear);
        animation.InsertKeyFrame(1f, 360f, linear);
        animation.Duration = TimeSpan.FromMilliseconds(LoadingTurnMs);
        animation.IterationBehavior = AnimationIterationBehavior.Forever;
        return animation;
    }

    private void StopLoadingAnimation()
    {
        if (_arcVisual is null)
            return;

        _arcVisual.StopAnimation("RotationAngleInDegrees");
        // 元素折叠后合成器动画仍可能把弧线留在屏幕上；显式隐藏视觉对象，杜绝主界面上的残留圆环。
        _arcVisual.IsVisible = false;
    }

    private void UpdateArcCenter()
    {
        if (_arcVisual is null)
            return;

        var size = ArcHost.ActualWidth > 0 ? ArcHost.ActualWidth : Mark.Width;
        _arcVisual.CenterPoint = new Vector3((float)(size / 2), (float)(size / 2), 0);
    }

    private void ApplyBrand()
    {
        AppName.Text = _config.AppName;
        ApplyBrandColor();
        QueueBrandColorRefresh();
    }

    private void QueueBrandColorRefresh()
    {
        var revision = ++_brandColorRevision;
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            if (revision == _brandColorRevision)
                ApplyBrandColor();
        });
    }

    /// <summary>品牌色只落在「艾」与加载弧线上；过不了 3:1 就回落默认强调色，再不行用正文色。</summary>
    private void ApplyBrandColor()
    {
        var canvas = (Root.Background as SolidColorBrush)?.Color ?? Microsoft.UI.Colors.Black;
        var dark = ActualTheme == ElementTheme.Dark;
        var configured = SplashColor.Parse(dark && !string.IsNullOrWhiteSpace(_config.ThemeColorDark)
            ? _config.ThemeColorDark
            : _config.ThemeColor);

        Brush selected;
        if (configured is Color candidate
            && SplashContrast.Contrast(candidate, canvas) >= SplashContrast.MinimumGraphicContrast)
        {
            selected = new SolidColorBrush(candidate);
        }
        else if (AccentProbe.Fill is SolidColorBrush accent
                 && SplashContrast.Contrast(accent.Color, canvas) >= SplashContrast.MinimumGraphicContrast)
        {
            selected = new SolidColorBrush(accent.Color);
        }
        else
        {
            var primary = (PrimaryProbe.Fill as SolidColorBrush)?.Color ?? Microsoft.UI.Colors.White;
            selected = new SolidColorBrush(primary);
        }

        ArtMark.Stroke = selected;
        LoadingArc.Stroke = selected;
    }

    private void ApplyLayout()
    {
        var width = Root.ActualWidth;
        var height = Root.ActualHeight;
        if (width <= 0 || height <= 0)
            return;

        var shortSide = Math.Min(width, height);

        // 四周留白不小于短边的 20%：整列最宽只能到短边的 60%。
        Column.MaxWidth = shortSide * 0.6;

        // 标识只随视口缩放，不改变 lockup 的上下关系。
        var markSize = Math.Clamp(shortSide * 0.10, 48, 96);
        Mark.Width = markSize;
        Mark.Height = markSize;
        ArcHost.Width = markSize;
        ArcHost.Height = markSize;

        var ringThickness = Math.Clamp(markSize * 0.04, 2, 4);
        LoadingArc.StrokeThickness = ringThickness;
        LoadingTrack.StrokeThickness = Math.Max(1, ringThickness * 0.5);
        LoadingTrack.Width = markSize - ringThickness;
        LoadingTrack.Height = markSize - ringThickness;
        BuildLoadingArc(markSize, ringThickness);
        UpdateArcCenter();

        ArtMark.Width = markSize * 0.60;
        ArtMark.Height = markSize * 0.60;
        ArtMark.StrokeThickness = Math.Clamp(markSize * 0.04, 1.75, 4);

        AppName.FontSize = Math.Clamp(markSize * 0.22, 14, 20);
        Lockup.Spacing = markSize * 0.5;
        StatusBlock.Margin = new Thickness(0, markSize * 0.45, 0, 0);
        FitAppName();
    }

    /// <summary>按当前尺寸重建 255° 圆弧；字与轨道不参与旋转。</summary>
    private void BuildLoadingArc(double size, double strokeThickness)
    {
        LoadingArc.Width = size;
        LoadingArc.Height = size;

        var radius = Math.Max(1, (size - strokeThickness) / 2);
        var center = new Point(size / 2, size / 2);
        var figure = new PathFigure
        {
            StartPoint = PointOnCircle(center, radius, -90),
            IsClosed = false
        };
        figure.Segments.Add(new ArcSegment
        {
            Point = PointOnCircle(center, radius, -90 + ArcSweepDegrees),
            Size = new Size(radius, radius),
            IsLargeArc = ArcSweepDegrees > 180,
            SweepDirection = SweepDirection.Clockwise
        });

        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        LoadingArc.Data = geometry;
    }

    private static Point PointOnCircle(Point center, double radius, double degrees)
    {
        var radians = degrees * Math.PI / 180;
        return new Point(
            center.X + radius * Math.Cos(radians),
            center.Y + radius * Math.Sin(radians));
    }

    /// <summary>名称永远单行：超出可用宽度就缩字号，不换行也不截断。</summary>
    private void FitAppName()
    {
        var available = Column.MaxWidth;
        if (double.IsNaN(available) || available <= 0)
            return;

        var size = AppName.FontSize;
        var probe = new TextBlock
        {
            FontFamily = AppName.FontFamily,
            FontWeight = AppName.FontWeight,
            CharacterSpacing = AppName.CharacterSpacing,
            Text = AppName.Text,
            FontSize = size
        };

        var infinite = new Size(double.PositiveInfinity, double.PositiveInfinity);
        probe.Measure(infinite);
        while (probe.DesiredSize.Width > available && size > 1)
        {
            size = Math.Max(1, size - 1);
            probe.FontSize = size;
            probe.Measure(infinite);
        }

        AppName.FontSize = size;
    }
}
