using System;
using System.Collections.Generic;
using System.Numerics;
using Ebbinghaus.App.Helpers;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;

namespace Ebbinghaus.App.Controls;

/// <summary>
/// 内容上、下两条边的渐进高斯模糊：往下滚时底部进来的内容由模糊渐渐变清楚，
/// 往上滚出顶部的内容由清楚渐渐变模糊；页面到顶 / 到底时对应那条边自动淡出。
///
/// 模糊是真的高斯模糊（Win2D 的 GaussianBlurEffect 直接读合成器里的背景），不是「清晰 ↔ 糊掉」
/// 的不透明度叠化：每条边叠两层不同半径的模糊，每层用一条纵向渐变遮罩在相邻两层之间过渡，
/// 越靠边越糊，内容始终看得见形状，不会被抹成一块灰雾。
///
/// 不用 LiquidGlassBrush：它的原生运行时读不了「背后还有另一块真折射玻璃」的区域，
/// 而页面上到处是这种玻璃，带子一到卡片上面就整片失效。
/// 合成层建不起来时退回 Acrylic 条带 + 逐条不透明度。
/// </summary>
public sealed class ScrollEdgeBlur : Grid
{
    /// <summary>降级条带的数量。</summary>
    private const int StripCount = 24;

    /// <summary>每条边的高度。</summary>
    private const double EdgeHeight = 120;

    /// <summary>模糊从满强度化开到 0 所对应的滚动距离。</summary>
    private const double FadeDistance = 48;

    /// <summary>
    /// 贴边那头从 0 拉满的过渡长度。顶栏收成小胶囊之后，模糊带的外边露在背景上，
    /// 满强度起头会留下一条横贯整列的硬边；MainWindow 的负外边距必须不小于它，
    /// 这样过渡正好落在没有内容的空当里，内容区的上沿仍然是满强度。
    /// </summary>
    private const double OuterRamp = 10;

    /// <summary>
    /// 模糊层级：半径（像素）、这段距离以内完全不透明、到这段距离化开成 0。
    /// 距离都从贴边那条边量起（0 = 贴边，EdgeHeight = 靠内容中间那头）。
    /// </summary>
    private static readonly (double Radius, double FullUntil, double GoneAt)[] Levels =
    [
        // 原来三层（2.5 / 7 / 16）。滚动时每条边每帧要跑三次全宽高斯模糊，两条边就是六次；
        // 合成两层：靠边重糊（12）、靠内轻糊（3），过渡带互相叠，观感差别很小。
        (3.0, 90, 120),
        (12.0, 10, 70),
    ];

    private readonly Band _top;
    private readonly Band _bottom;
    private ScrollViewer? _scroller;
    private FrameworkElement? _content;
    private bool _composition;

    public ScrollEdgeBlur()
    {
        IsHitTestVisible = false;

        RowDefinitions.Add(new RowDefinition { Height = new GridLength(EdgeHeight) });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(EdgeHeight) });

        _top = BuildBand(inverted: true);
        _bottom = BuildBand(inverted: false);

        Grid.SetRow(_top.Host, 0);
        Grid.SetRow(_bottom.Host, 2);
        Children.Add(_top.Host);
        Children.Add(_bottom.Host);

        Loaded += (_, _) => ApplyBrushes();
        SizeChanged += (_, _) => UpdateFade();
    }

    /// <summary>降级机身的画刷（亚克力，实时模糊窗口里的内容）。</summary>
    public static readonly DependencyProperty BodyBrushProperty = DependencyProperty.Register(
        nameof(BodyBrush), typeof(Brush), typeof(ScrollEdgeBlur),
        new PropertyMetadata(null, (d, _) => ((ScrollEdgeBlur)d).ApplyBrushes()));

    public Brush? BodyBrush
    {
        get => (Brush?)GetValue(BodyBrushProperty);
        set => SetValue(BodyBrushProperty, value);
    }

    private sealed class Band
    {
        public required Grid Host { get; init; }

        public Border[]? Strips { get; set; }

        public required bool Inverted { get; init; }

        public CompositionEffectBrush?[] Brushes { get; } = new CompositionEffectBrush?[Levels.Length];

        public SpriteVisual?[] Sprites { get; } = new SpriteVisual?[Levels.Length];

        public ContainerVisual? Container { get; set; }

        public double Fade { get; set; } = -1;
    }

    private Band BuildBand(bool inverted)
    {
        var host = new Grid { Visibility = Visibility.Collapsed };
        var band = new Band { Host = host, Inverted = inverted };
        host.SizeChanged += (_, e) => Resize(band, e.NewSize);
        return band;
    }

    private static Border[] EnsureFallbackStrips(Band band)
    {
        if (band.Strips is not null)
            return band.Strips;

        var strips = new Border[StripCount];
        for (var i = 0; i < StripCount; i++)
        {
            band.Host.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var strip = new Border();
            Grid.SetRow(strip, i);
            strips[i] = strip;
            band.Host.Children.Add(strip);
        }

        band.Strips = strips;
        return strips;
    }

    private static void Resize(Band band, Size size)
    {
        foreach (var sprite in band.Sprites)
            sprite?.Size = new Vector2((float)size.Width, (float)size.Height);
    }

    /// <summary>合成层建得起来就用真模糊，建不起来才惰性创建 48 条降级亚克力条带。</summary>
    private void ApplyBrushes()
    {
        _composition = TryBuildVisuals();

        if (_composition)
        {
            if (_top.Strips is not null)
            {
                foreach (var strip in _top.Strips)
                    strip.Visibility = Visibility.Collapsed;
            }

            if (_bottom.Strips is not null)
            {
                foreach (var strip in _bottom.Strips)
                    strip.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            var topStrips = EnsureFallbackStrips(_top);
            var bottomStrips = EnsureFallbackStrips(_bottom);
            for (var i = 0; i < StripCount; i++)
            {
                var top = topStrips[i];
                var bottom = bottomStrips[i];

                top.Visibility = Visibility.Visible;
                bottom.Visibility = Visibility.Visible;
                top.Background = BodyBrush;
                bottom.Background = BodyBrush;
                top.Opacity = RampAt(StripCount - 1 - i);
                bottom.Opacity = RampAt(i);
            }
        }

        _top.Fade = _bottom.Fade = -1;
        UpdateFade();
    }

    private bool TryBuildVisuals()
    {
        try
        {
            var compositor = ElementCompositionPreview.GetElementVisual(this).Compositor;

            foreach (var band in new[] { _top, _bottom })
            {
                var container = compositor.CreateContainerVisual();

                for (var i = 0; i < Levels.Length; i++)
                {
                    var (radius, fullUntil, goneAt) = Levels[i];

                    var blur = new GaussianBlurEffect
                    {
                        Source = new CompositionEffectSourceParameter("backdrop"),
                        BlurAmount = (float)radius,
                        BorderMode = EffectBorderMode.Hard,
                    };

                    var brush = compositor.CreateEffectFactory(blur).CreateBrush();
                    brush.SetSourceParameter("backdrop", compositor.CreateBackdropBrush());

                    var maskBrush = compositor.CreateMaskBrush();
                    maskBrush.Source = brush;
                    maskBrush.Mask = BuildMask(compositor, band.Inverted, fullUntil, goneAt);

                    var sprite = compositor.CreateSpriteVisual();
                    sprite.Brush = maskBrush;
                    sprite.Size = new Vector2((float)band.Host.ActualWidth, (float)band.Host.ActualHeight);

                    band.Brushes[i] = brush;
                    band.Sprites[i] = sprite;
                    container.Children.InsertAtTop(sprite);
                }

                band.Container = container;
                ElementCompositionPreview.SetElementChildVisual(band.Host, container);
            }

            return true;
        }
        catch
        {
            _top.Container = _bottom.Container = null;
            return false;
        }
    }

    /// <summary>一条纵向渐变遮罩：贴边那头从 0 拉满，往内容中间化开成 0。</summary>
    private static CompositionLinearGradientBrush BuildMask(
        Compositor compositor, bool inverted, double fullUntil, double goneAt)
    {
        // 底边 y = 1 - d / EdgeHeight（y = 0 是靠内容中间那头），顶边反过来。
        float Y(double distance) => (float)(inverted ? distance / EdgeHeight : 1 - distance / EdgeHeight);

        var full = Math.Max(fullUntil, OuterRamp);

        var stops = inverted
            ? new List<(float Offset, byte Alpha)>
            {
                (0f, 0), (Y(OuterRamp), 255), (Y(full), 255), (Y(goneAt), 0), (1f, 0),
            }
            : new List<(float Offset, byte Alpha)>
            {
                (0f, 0), (Y(goneAt), 0), (Y(full), 255), (Y(OuterRamp), 255), (1f, 0),
            };

        var mask = compositor.CreateLinearGradientBrush();
        mask.StartPoint = new Vector2(0, 0);
        mask.EndPoint = new Vector2(0, 1);

        var last = -1f;
        foreach (var (offset, alpha) in stops)
        {
            if (Math.Abs(offset - last) < 0.0005f)
                continue;

            last = offset;
            mask.ColorStops.Add(compositor.CreateColorGradientStop(offset, Color.FromArgb(alpha, 255, 255, 255)));
        }

        return mask;
    }

    private static double RampAt(int index) => Math.Pow((index + 1d) / StripCount, 1.4);

    /// <summary>接管当前页面的滚动：页面根是 ScrollViewer 才生效，否则两条边保持隐藏。</summary>
    public void Attach(FrameworkElement? page)
    {
        Detach();

        if (page is Page { Content: ScrollViewer scroller })
        {
            _scroller = scroller;
            _content = scroller.Content as FrameworkElement;

            scroller.ViewChanged += OnViewChanged;
            scroller.SizeChanged += OnScrollerSizeChanged;
            if (_content is not null)
                _content.SizeChanged += OnScrollerSizeChanged;
        }

        UpdateFade();
    }

    /// <summary>材质或内容变了之后重新量一次。</summary>
    public void Refresh() => UpdateFade();

    private void Detach()
    {
        if (_scroller is not null)
        {
            _scroller.ViewChanged -= OnViewChanged;
            _scroller.SizeChanged -= OnScrollerSizeChanged;
        }

        if (_content is not null)
            _content.SizeChanged -= OnScrollerSizeChanged;

        _scroller = null;
        _content = null;
    }

    private void OnViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        FrameProbe.Tag("scroll");
        UpdateFade();
    }

    private void OnScrollerSizeChanged(object sender, SizeChangedEventArgs e) => UpdateFade();

    /// <summary>
    /// 顶边：上面还有内容可滚才显形，滚回顶部时淡出。
    /// 底边：下面还有内容可滚才显形，滚到底时淡出。
    /// 系统关闭透明效果（或高对比度）时两条边都关掉；PerfSwitches.NoEdgeBlur 是实测用的诊断开关。
    /// </summary>
    private void UpdateFade()
    {
        var top = 0d;
        var bottom = 0d;

        if (_scroller is not null && MaterialHelper.TransparencyEnabled && !PerfSwitches.NoEdgeBlur)
        {
            top = Math.Clamp(_scroller.VerticalOffset / FadeDistance, 0, 1);
            bottom = Math.Clamp((_scroller.ScrollableHeight - _scroller.VerticalOffset) / FadeDistance, 0, 1);
        }

        ApplyEdge(_top, top);
        ApplyEdge(_bottom, bottom);
    }

    private void ApplyEdge(Band band, double fade)
    {
        band.Host.Visibility = fade > 0.001 ? Visibility.Visible : Visibility.Collapsed;

        if (Math.Abs(fade - band.Fade) < 0.002)
            return;

        band.Fade = fade;

        if (_composition)
            band.Container!.Opacity = (float)fade;
        else
            band.Host.Opacity = fade;
    }
}
