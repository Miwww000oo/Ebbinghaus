using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Numerics;
using System.Text;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.App.ViewModels.Items;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.UI;

namespace Ebbinghaus.App.Controls;

/// <summary>
/// 趋势折线图：平滑曲线 + 渐变面积 + 数据点，数据到位后从左到右把线画出来。
///
/// 揭示动画跑在**合成线程**上：曲线与面积只构建一次，揭示靠动一个我们自己创建的
/// <see cref="InsetClip"/> 的 <c>RightInset</c> —— 裁剪对象是自己的合成对象，XAML 不会覆写它。
/// 这条已用 A/B 截图逐像素比对验证过（起点整块被裁、终点完全显示、裁到右半时左半 0 差异）。
/// 圆点与数值标签各自只播一条一次性 Storyboard（延迟按横轴位置算），不再有 16ms 定时器逐帧重建几何。
/// </summary>
public sealed partial class TrendLineChart : UserControl
{
    private const double PadTop = 26;
    private const double PadBottom = 24;
    private const double RevealMs = 760;

    /// <summary>圆点与数值标签冒出来的时长（毫秒）。</summary>
    private const double PopMs = 220;

    private const int SamplesPerSegment = 12;

    /// <summary>只有一个数据点时，折线画成多长的短横线（单点折线本身不画）。</summary>
    private const double SinglePointSpan = 12;

    /// <summary>
    /// 数据点超过这个数就只淡入、不做缩放：每点 4 条动画会随点数线性涨上去。
    /// 目前最多 14 个点（统计页固定近 14 天），所以这一档暂时不会触发。
    /// </summary>
    private const int PopScaleLimit = 20;

    private SolidColorBrush? _hitTransparentBrush;
    private CubicEase? _popFadeEase;
    private BackEase? _popGrowEase;

    private readonly List<Point> _anchors = new();
    private readonly List<Point> _curve = new();
    private readonly List<Ellipse> _dots = new();
    private readonly List<ScaleTransform> _dotScales = new();
    private readonly List<TextBlock> _values = new();

    private INotifyCollectionChanged? _observed;
    private InsetClip? _revealClip;
    private Compositor? _revealCompositor;
    private Storyboard? _popStoryboard;
    private double _step;
    private double _bottom;
    private double _revealFrom;
    private double _revealTo;
    private bool _pending;
    private bool _animateNext = true;

    /// <summary>上一次真正建过几何的尺寸与数据签名：都没变就不必再重建。</summary>
    private double _builtWidth = -1;
    private double _builtHeight = -1;
    private string? _builtSignature;

    public TrendLineChart()
    {
        InitializeComponent();
        ActualThemeChanged += (_, _) => ScheduleRebuild();

        // 页面被缓存复用后重新上树：尺寸与数据多半都没变，但卸载时揭示动画被停掉了，
        // 得走一趟 Rebuild 才知道该重建还是只把状态摆回终点。
        Loaded += (_, _) => ScheduleRebuild();

        Unloaded += (_, _) =>
        {
            StopReveal();

            // 卸载后这个裁剪可能还挂在已经作废的交接视觉上，而下次上树拿到的是另一个视觉实例
            // （compositor 也可能不同）。直接丢掉，下次按新的 compositor 重新建。
            _revealClip = null;
            _revealCompositor = null;
        };
    }

    public static readonly DependencyProperty ItemsSourceProperty =
        DependencyProperty.Register(nameof(ItemsSource), typeof(IEnumerable), typeof(TrendLineChart),
            new PropertyMetadata(null, OnItemsSourceChanged));

    public IEnumerable? ItemsSource
    {
        get => (IEnumerable?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    private static void OnItemsSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var chart = (TrendLineChart)d;

        if (chart._observed is not null)
            chart._observed.CollectionChanged -= chart.OnItemsChanged;

        chart._observed = e.NewValue as INotifyCollectionChanged;

        if (chart._observed is not null)
            chart._observed.CollectionChanged += chart.OnItemsChanged;

        chart._animateNext = true;
        chart.ScheduleRebuild();
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        _animateNext = true;
        ScheduleRebuild();
    }

    private void OnPlotSizeChanged(object sender, SizeChangedEventArgs e) => ScheduleRebuild();

    /// <summary>Clear + 一串 Add 合成一次重建：先占位，交给 dispatcher 排一次队。</summary>
    private void ScheduleRebuild()
    {
        if (_pending)
            return;

        _pending = true;
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, Rebuild);
    }

    private void Rebuild()
    {
        _pending = false;

        var width = Plot.ActualWidth;
        var height = Plot.ActualHeight;

        var items = new List<DayBar>();
        if (ItemsSource is not null)
        {
            foreach (var item in ItemsSource)
            {
                if (item is DayBar bar)
                    items.Add(bar);
            }
        }

        var signature = width > 0 && height > 0 && items.Count > 0 ? BuildSignature(items) : null;

        // 尺寸与数据都没变：曲线、面积与标记都还在屏幕上，重建只是白扔一遍几何，
        // 还要把 N × 4 条弹出动画重播一次。
        // 这里不能直接返回 —— 卸载时 StopReveal 停掉了弹出动画，圆点会退回透明，
        // 得把状态摆回终点（ShowAll 只写属性，一个元素都不建）。
        if (signature is not null
            && width.Equals(_builtWidth) && height.Equals(_builtHeight)
            && string.Equals(signature, _builtSignature, StringComparison.Ordinal))
        {
            ShowAll();
            return;
        }

        StopReveal();

        Marks.Children.Clear();
        _dots.Clear();
        _dotScales.Clear();
        _values.Clear();
        _anchors.Clear();
        _curve.Clear();
        Line.Points = new PointCollection();
        Area.Points = new PointCollection();
        Baseline.X2 = 0;

        _builtWidth = -1;
        _builtHeight = -1;
        _builtSignature = null;

        if (width <= 0 || height <= 0)
            return;

        if (items.Count == 0)
            return;

        var animate = _animateNext;
        _animateNext = false;

        _bottom = Math.Max(height - PadBottom, PadTop);
        _step = width / items.Count;

        var max = 0;
        foreach (var item in items)
            max = Math.Max(max, item.Value);

        for (var i = 0; i < items.Count; i++)
        {
            var ratio = max <= 0 ? 0 : (double)items[i].Value / max;
            _anchors.Add(new Point(_step * (i + 0.5), _bottom - ratio * (_bottom - PadTop)));
        }

        BuildCurve();

        // 曲线与面积只在这里构建一次：揭示动画只动裁剪，不再每帧重建点集。
        var line = new PointCollection();
        foreach (var point in _curve)
            line.Add(point);

        Line.Points = line;
        Area.Points = BuildAreaPoints();

        Baseline.X1 = 0;
        Baseline.Y1 = _bottom;
        Baseline.X2 = width;
        Baseline.Y2 = _bottom;

        _revealFrom = _anchors[0].X - _step / 2;
        _revealTo = _anchors[^1].X + _step / 2;

        BuildMarks(items, height);

        _builtWidth = width;
        _builtHeight = height;
        _builtSignature = signature;

        if (animate && Motion.Enabled && items.Count > 1)
            StartReveal();
        else
            ShowAll();
    }

    /// <summary>当前这份数据画出来是什么样（主题 + 每个点的标签 / 数值 / 提示）。</summary>
    private string BuildSignature(List<DayBar> items)
    {
        var builder = new StringBuilder();
        builder.Append(ActualTheme).Append('|').Append(items.Count).Append('|');

        foreach (var item in items)
        {
            builder.Append(item.Label).Append('/')
                   .Append(item.Value).Append('/')
                   .Append(item.ValueText).Append('/')
                   .Append(item.Tooltip).Append(';');
        }

        return builder.ToString();
    }

    /// <summary>Catmull-Rom 样条转贝塞尔后密集采样，折线用圆角连接，看起来就是一条平滑曲线。</summary>
    private void BuildCurve()
    {
        if (_anchors.Count == 1)
        {
            // 只有一个数据点：折线单点不画、面积也退化成一条线，整张图会只剩圆点。
            // 补一条过这个点的短横线，面积随之变成一小块，读起来就是「这天只有这么多」。
            var only = _anchors[0];
            _curve.Add(new Point(only.X - SinglePointSpan, only.Y));
            _curve.Add(new Point(only.X + SinglePointSpan, only.Y));
            return;
        }

        if (_anchors.Count < 2)
        {
            _curve.AddRange(_anchors);
            return;
        }

        for (var i = 0; i < _anchors.Count - 1; i++)
        {
            var p0 = _anchors[Math.Max(i - 1, 0)];
            var p1 = _anchors[i];
            var p2 = _anchors[i + 1];
            var p3 = _anchors[Math.Min(i + 2, _anchors.Count - 1)];

            var c1 = new Point(p1.X + (p2.X - p0.X) / 6, p1.Y + (p2.Y - p0.Y) / 6);
            var c2 = new Point(p2.X - (p3.X - p1.X) / 6, p2.Y - (p3.Y - p1.Y) / 6);

            for (var s = 0; s < SamplesPerSegment; s++)
            {
                var point = SampleBezier(p1, c1, c2, p2, (double)s / SamplesPerSegment);
                _curve.Add(new Point(point.X, Math.Clamp(point.Y, PadTop, _bottom)));
            }
        }

        _curve.Add(_anchors[^1]);
    }

    private static Point SampleBezier(Point p0, Point p1, Point p2, Point p3, double t)
    {
        var u = 1 - t;
        var a = u * u * u;
        var b = 3 * u * u * t;
        var c = 3 * u * t * t;
        var d = t * t * t;

        return new Point(
            a * p0.X + b * p1.X + c * p2.X + d * p3.X,
            a * p0.Y + b * p1.Y + c * p2.Y + d * p3.Y);
    }

    /// <summary>整块面积：曲线 + 落回基线的两个角。</summary>
    private PointCollection BuildAreaPoints()
    {
        var area = new PointCollection();
        foreach (var point in _curve)
            area.Add(point);

        if (_curve.Count > 0)
        {
            area.Add(new Point(_curve[^1].X, _bottom));
            area.Add(new Point(_curve[0].X, _bottom));
        }

        return area;
    }

    private void BuildMarks(List<DayBar> items, double height)
    {
        var accent = AccentProbe.Background;
        var labelStyle = Microsoft.UI.Xaml.Application.Current.Resources.ContainsKey("StatLabelText")
            ? Microsoft.UI.Xaml.Application.Current.Resources["StatLabelText"] as Style
            : null;

        var hitBrush = _hitTransparentBrush ??= new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        Area.Fill = BuildAreaBrush(accent);

        for (var i = 0; i < items.Count; i++)
        {
            var anchor = _anchors[i];

            var hit = new Border
            {
                Width = _step,
                Height = height,
                Background = hitBrush
            };
            Canvas.SetLeft(hit, anchor.X - _step / 2);
            Canvas.SetTop(hit, 0);
            ToolTipService.SetToolTip(hit, items[i].Tooltip);
            Marks.Children.Add(hit);

            var scale = new ScaleTransform();
            var dot = new Ellipse
            {
                Width = 9,
                Height = 9,
                Fill = accent,
                Stroke = SurfaceProbe.Background,
                StrokeThickness = 2,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = scale,
                Opacity = 0
            };
            Canvas.SetLeft(dot, anchor.X - 4.5);
            Canvas.SetTop(dot, anchor.Y - 4.5);
            ToolTipService.SetToolTip(dot, items[i].Tooltip);
            Marks.Children.Add(dot);
            _dots.Add(dot);
            _dotScales.Add(scale);

            var value = NewLabel(items[i].ValueText, labelStyle);
            value.Opacity = 0;
            Canvas.SetLeft(value, anchor.X - _step / 2);
            Canvas.SetTop(value, Math.Max(0, anchor.Y - 24));
            Marks.Children.Add(value);
            _values.Add(value);

            var label = NewLabel(items[i].Label, labelStyle);
            Canvas.SetLeft(label, anchor.X - _step / 2);
            Canvas.SetTop(label, _bottom + 6);
            Marks.Children.Add(label);
        }
    }

    private TextBlock NewLabel(string text, Style? style)
    {
        var block = new TextBlock
        {
            Text = text,
            Width = _step,
            TextAlignment = TextAlignment.Center
        };

        if (style is not null)
            block.Style = style;

        return block;
    }

    private static Brush BuildAreaBrush(Brush accent)
    {
        var color = accent is SolidColorBrush solid ? solid.Color : Microsoft.UI.Colors.Blue;

        return new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1),
            GradientStops =
            {
                new GradientStop { Color = Color.FromArgb(0x59, color.R, color.G, color.B), Offset = 0 },
                new GradientStop { Color = Color.FromArgb(0x00, color.R, color.G, color.B), Offset = 1 }
            }
        };
    }

    /// <summary>
    /// 揭示：给 Plot 的交接视觉挂一个我们自己的 <see cref="InsetClip"/>，动它的 RightInset。
    /// 动画跑在合成线程上，几何一个点都不用重建。
    /// </summary>
    private void StartReveal()
    {
        var visual = ElementCompositionPreview.GetElementVisual(Plot);
        var compositor = visual.Compositor;

        // 裁剪只能挂在与它同一个 compositor 的视觉上：页面重入后拿到的可能是另一个实例，
        // 跨 compositor 赋 Clip 会抛异常，所以按 compositor 身份决定要不要重建。
        if (_revealClip is null || !ReferenceEquals(_revealCompositor, compositor))
        {
            _revealClip = compositor.CreateInsetClip();
            _revealCompositor = compositor;
        }

        visual.Clip = _revealClip;

        // 起点只露出最左边一截：右内缩 = 画布宽 - 起点横坐标。
        var start = (float)Math.Max(0, Plot.ActualWidth - _revealFrom);
        _revealClip.StopAnimation("RightInset");
        _revealClip.RightInset = start;

        var animation = compositor.CreateScalarKeyFrameAnimation();
        animation.Duration = TimeSpan.FromMilliseconds(RevealMs);

        // 原来的 1 - (1 - p)³：三次方 ease-out，用贝塞尔逼近。
        animation.InsertKeyFrame(1f, 0f, compositor.CreateCubicBezierEasingFunction(new Vector2(0.33f, 1f), new Vector2(0.68f, 1f)));
        _revealClip.StartAnimation("RightInset", animation);

        StartPops();
    }

    /// <summary>圆点与数值标签：各自一条一次性 Storyboard，延迟按它在横轴上的位置算。</summary>
    private void StartPops()
    {
        _popStoryboard?.Stop();
        var fadeEase = _popFadeEase ??= new CubicEase { EasingMode = EasingMode.EaseOut };
        var growEase = _popGrowEase ??= new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseOut };
        var storyboard = new Storyboard();
        var span = Math.Max(_revealTo - _revealFrom, 1);

        // 点多时每点 4 条动画会线性涨上去，超出上限就只留淡入（圆点本来就是 1 倍大小，不播缩放即就位）。
        var withScale = _dots.Count <= PopScaleLimit;

        for (var i = 0; i < _dots.Count; i++)
        {
            var ratio = Math.Clamp((_anchors[i].X - _revealFrom) / span, 0, 1);

            // 揭示是 ease-out，边缘比匀速快：延迟按七成算，圆点才不会明显落后于线条。
            var delay = ratio * RevealMs * 0.7;

            var fade = new DoubleAnimation
            {
                To = 1,
                Duration = new Duration(TimeSpan.FromMilliseconds(PopMs)),
                BeginTime = TimeSpan.FromMilliseconds(delay),
                EasingFunction = fadeEase
            };
            Storyboard.SetTarget(fade, _dots[i]);
            Storyboard.SetTargetProperty(fade, "Opacity");
            storyboard.Children.Add(fade);

            if (withScale)
            {
                foreach (var axis in new[] { "ScaleX", "ScaleY" })
                {
                    var grow = new DoubleAnimation
                    {
                        From = 0.4,
                        To = 1,
                        Duration = new Duration(TimeSpan.FromMilliseconds(PopMs)),
                        BeginTime = TimeSpan.FromMilliseconds(delay),
                        EasingFunction = growEase
                    };
                    Storyboard.SetTarget(grow, _dotScales[i]);
                    Storyboard.SetTargetProperty(grow, axis);
                    storyboard.Children.Add(grow);
                }
            }

            var value = new DoubleAnimation
            {
                To = 1,
                Duration = new Duration(TimeSpan.FromMilliseconds(PopMs)),
                BeginTime = TimeSpan.FromMilliseconds(delay),
                EasingFunction = fadeEase
            };
            Storyboard.SetTarget(value, _values[i]);
            Storyboard.SetTargetProperty(value, "Opacity");
            storyboard.Children.Add(value);
        }

        _popStoryboard = storyboard;
        storyboard.Begin();
    }

    /// <summary>不播动画（系统关动画 / 只有一个数据点）：直接全部显示。</summary>
    private void ShowAll()
    {
        StopReveal();

        if (_revealClip is not null)
            _revealClip.RightInset = 0;

        for (var i = 0; i < _dots.Count; i++)
        {
            _dots[i].Opacity = 1;
            _dotScales[i].ScaleX = _dotScales[i].ScaleY = 1;
            _values[i].Opacity = 1;
        }
    }

    private void StopReveal()
    {
        if (_revealClip is not null)
        {
            _revealClip.StopAnimation("RightInset");

            // 停在半路会留下一块被裁掉一半的图（重建时数据可能已经清空，那时没人再把它展开）。
            _revealClip.RightInset = 0;
        }

        if (_popStoryboard is null)
            return;

        _popStoryboard.Stop();
        _popStoryboard = null;
    }
}
