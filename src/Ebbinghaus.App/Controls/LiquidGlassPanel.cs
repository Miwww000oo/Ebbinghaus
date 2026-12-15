using System;
using System.Collections.Generic;
using System.Numerics;
using Ebbinghaus.App.Helpers;
using LiquidGlassWinUI;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Foundation;
using Windows.UI;

namespace Ebbinghaus.App.Controls;

/// <summary>
/// 液态玻璃容器：机身上叠加软边折射圈、定向斜面光、棱镜色散、顶部高光与指针跟随光。
///
/// 机身默认是 Acrylic；探测到真折射可用（GlassSupport）时换成 LiquidGlassBrush，
/// 面板后面的内容会被真实折射、色散并带上菲涅尔边缘光。探测不通过就保持 Acrylic，
/// 装饰层全部由 XAML 画刷与合成动画构成，所以降级后仍然是一块完整的玻璃。
/// 模板见 Styles/Materials.xaml 的 LiquidGlassPanelTemplate，样式键仍是 GlassPanel / GlassCard / GlassToolbar / GlassTile。
/// </summary>
public sealed class LiquidGlassPanel : ContentControl
{
    private Border? _root;
    private Border? _glassBody;
    private SquirclePath? _fallbackBody;
    private Grid? _fallbackDecorations;
    private Grid? _fakeGlass;
    private SquirclePath? _depthLayer;
    private SquirclePath? _bevelLayer;
    private SquirclePath? _prismLayer;
    private SquirclePath? _sheen;
    private LiquidGlassBrush? _glass;
    private bool _glassPending;
    private bool _hasShadow;
    private double _lastShapeRadius = -1;
    private readonly List<(SquirclePath Layer, double Outer, double Inner)> _rim = new();

    public LiquidGlassPanel()
    {
        IsTabStop = false;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;

        SizeChanged += (_, _) => UpdateRim();
        Loaded += (_, _) => GlassSupport.Changed += OnGlassSupportChanged;
        Unloaded += (_, _) => GlassSupport.Changed -= OnGlassSupportChanged;
        ActualThemeChanged += (_, _) =>
        {
            ApplyShadow();
            SyncGlassParameters();

            // ThemeResource 在 ActualThemeChanged 同步阶段可能尚未切换到新字典的画刷实例，低优先级再同步一次着色参数（原地更新常量缓冲，不拆建管线）。
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, SyncGlassParameters);
        };

        // 圆角直接用 Control 自带的 CornerRadius（连续曲率由 Squircle 换算成角占位）。
        RegisterPropertyChangedCallback(CornerRadiusProperty, (_, _) => UpdateRim());

        UpdateInsets();
    }

    /// <summary>软边折射圈宽度（像素）。0 表示按圆角半径自动取一半。</summary>
    public static readonly DependencyProperty RimWidthProperty = DependencyProperty.Register(
        nameof(RimWidth), typeof(double), typeof(LiquidGlassPanel),
        new PropertyMetadata(0d, OnRimWidthChanged));

    public double RimWidth
    {
        get => (double)GetValue(RimWidthProperty);
        set => SetValue(RimWidthProperty, value);
    }

    /// <summary>定向斜面光的环宽。</summary>
    public static readonly DependencyProperty BevelThicknessProperty = DependencyProperty.Register(
        nameof(BevelThickness), typeof(Thickness), typeof(LiquidGlassPanel),
        new PropertyMetadata(new Thickness(2), (d, _) => ((LiquidGlassPanel)d).UpdateRim()));

    public Thickness BevelThickness
    {
        get => (Thickness)GetValue(BevelThicknessProperty);
        set => SetValue(BevelThicknessProperty, value);
    }

    /// <summary>投影强度（0 = 不投影）。用合成层 DropShadow 实现，模糊半径与偏移随强度变化。</summary>
    public static readonly DependencyProperty ShadowDepthProperty = DependencyProperty.Register(
        nameof(ShadowDepth), typeof(double), typeof(LiquidGlassPanel),
        new PropertyMetadata(0d, OnShadowDepthChanged));

    public double ShadowDepth
    {
        get => (double)GetValue(ShadowDepthProperty);
        set => SetValue(ShadowDepthProperty, value);
    }

    /// <summary>是否允许换成真折射画刷。玻璃不可用时自动退回 Acrylic 机身。</summary>
    public static readonly DependencyProperty UseRefractionProperty = DependencyProperty.Register(
        nameof(UseRefraction), typeof(bool), typeof(LiquidGlassPanel),
        new PropertyMetadata(true, (d, _) => ((LiquidGlassPanel)d).ApplyGlass()));

    public bool UseRefraction
    {
        get => (bool)GetValue(UseRefractionProperty);
        set => SetValue(UseRefractionProperty, value);
    }

    /// <summary>
    /// 这一块是不是玻璃。false = 内容层：近实心机身，折射、装饰层、指针光与投影全部关掉。
    ///
    /// 玻璃是交互层的信号 —— 看到玻璃就知道这一层能点，底下才是内容。所以内容一律落在实心底上，
    /// 只有可点的东西（导航、工具栏、按钮、可点的列表行）才给玻璃。
    /// </summary>
    public static readonly DependencyProperty IsGlassProperty = DependencyProperty.Register(
        nameof(IsGlass), typeof(bool), typeof(LiquidGlassPanel),
        new PropertyMetadata(true, (d, _) => ((LiquidGlassPanel)d).ApplyGlass()));

    public bool IsGlass
    {
        get => (bool)GetValue(IsGlassProperty);
        set => SetValue(IsGlassProperty, value);
    }

    /// <summary>折射带宽度（像素）。面板默认 26；按钮这类矮控件要调小，否则整块都会被弯成一片。</summary>
    public static readonly DependencyProperty RefThicknessProperty = DependencyProperty.Register(
        nameof(RefThickness), typeof(double), typeof(LiquidGlassPanel),
        new PropertyMetadata(26d, OnGlassParameterChanged));

    public double RefThickness
    {
        get => (double)GetValue(RefThicknessProperty);
        set => SetValue(RefThicknessProperty, value);
    }

    /// <summary>菲涅尔边缘光的带宽（像素）。</summary>
    public static readonly DependencyProperty RefFresnelRangeProperty = DependencyProperty.Register(
        nameof(RefFresnelRange), typeof(double), typeof(LiquidGlassPanel),
        new PropertyMetadata(38d, OnGlassParameterChanged));

    public double RefFresnelRange
    {
        get => (double)GetValue(RefFresnelRangeProperty);
        set => SetValue(RefFresnelRangeProperty, value);
    }

    /// <summary>眩光条带的宽度（像素）。</summary>
    public static readonly DependencyProperty GlareRangeProperty = DependencyProperty.Register(
        nameof(GlareRange), typeof(double), typeof(LiquidGlassPanel),
        new PropertyMetadata(34d, OnGlassParameterChanged));

    public double GlareRange
    {
        get => (double)GetValue(GlareRangeProperty);
        set => SetValue(GlareRangeProperty, value);
    }

    /// <summary>
    /// 玻璃的着色。纯色与亚克力画刷会按它们的颜色与不透明度给玻璃上色（着色器内部上色，边缘光不被压暗）；
    /// 其它画刷只当降级机身用，玻璃保持无色。
    /// </summary>
    public static readonly DependencyProperty TintBrushProperty = DependencyProperty.Register(
        nameof(TintBrush), typeof(Brush), typeof(LiquidGlassPanel),
        new PropertyMetadata(null, OnGlassParameterChanged));

    public Brush? TintBrush
    {
        get => (Brush?)GetValue(TintBrushProperty);
        set => SetValue(TintBrushProperty, value);
    }

    /// <summary>机身提亮量（-1..1）。大面板默认 0.03：背景已经有色块可透，提亮再多就成了一层奶白；按钮这类要透出背景的小控件设 0。</summary>
    public static readonly DependencyProperty BodyBrightnessProperty = DependencyProperty.Register(
        nameof(BodyBrightness), typeof(double), typeof(LiquidGlassPanel),
        new PropertyMetadata(0.03, OnGlassParameterChanged));

    public double BodyBrightness
    {
        get => (double)GetValue(BodyBrightnessProperty);
        set => SetValue(BodyBrightnessProperty, value);
    }

    private static void OnGlassParameterChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((LiquidGlassPanel)d).SyncGlassParameters();

    private void SyncGlassParameters()
    {
        if (_glass is null)
            return;

        _glass.RefThickness = RefThickness;
        _glass.RefFresnelRange = RefFresnelRange;
        _glass.GlareRange = GlareRange;
        _glass.Brightness = BodyBrightness;

        switch (TintBrush)
        {
            case SolidColorBrush solid:
                _glass.TintR = solid.Color.R;
                _glass.TintG = solid.Color.G;
                _glass.TintB = solid.Color.B;
                _glass.TintA = solid.Opacity * (solid.Color.A / 255d);
                break;

            // 亚克力机身和玻璃共用设计系统里同一支画刷：把它的着色原样交给着色器，
            // 折射可用与降级成亚克力时才是同一块材质。
            case AcrylicBrush acrylic:
                _glass.TintR = acrylic.TintColor.R;
                _glass.TintG = acrylic.TintColor.G;
                _glass.TintB = acrylic.TintColor.B;
                _glass.TintA = acrylic.TintOpacity * (acrylic.TintColor.A / 255d);
                break;

            default:
                _glass.TintA = 0;
                break;
        }
    }

    // 模板绑定用的派生几何量：机身边缘与描边中线相对面板盒子的内缩。
    // 轮廓一律交给 SquirclePath 按连续曲率重画，CornerRadius 只是「标称半径」。
    public static readonly DependencyProperty BodyInsetProperty = DependencyProperty.Register(
        nameof(BodyInset), typeof(double), typeof(LiquidGlassPanel), new PropertyMetadata(2d));

    /// <summary>机身边缘相对面板盒子的内缩（描边宽度 + 着色器自带的那 1 像素）。由面板自己算，模板只读。</summary>
    public double BodyInset
    {
        get => (double)GetValue(BodyInsetProperty);
        set => SetValue(BodyInsetProperty, value);
    }

    public static readonly DependencyProperty StrokeOffsetProperty = DependencyProperty.Register(
        nameof(StrokeOffset), typeof(double), typeof(LiquidGlassPanel), new PropertyMetadata(1.5d));

    /// <summary>描边中线相对机身边缘的外扩量。由面板自己算，模板只读。</summary>
    public double StrokeOffset
    {
        get => (double)GetValue(StrokeOffsetProperty);
        set => SetValue(StrokeOffsetProperty, value);
    }

    /// <summary>
    /// 降级机身软边折射圈的分层：(这一层的外缘 / 内缘占圈宽的比例, 亮度)。
    /// 贴边最亮，往里按 (1-u)^2.6 化开——和原先四边条带的渐变是同一条曲线，只是现在沿着连续曲率的轮廓走。
    /// </summary>
    private static readonly (double Outer, double Inner, double Alpha)[] RimLayers =
    [
        (0.00, 0.05, 0.94),
        (0.05, 0.11, 0.81),
        (0.11, 0.18, 0.67),
        (0.18, 0.27, 0.52),
        (0.27, 0.38, 0.36),
        (0.38, 0.52, 0.22),
        (0.52, 0.72, 0.09),
        (0.72, 1.00, 0.01),
    ];

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        _root = GetTemplateChild("Root") as Border;
        _glassBody = GetTemplateChild("GlassBody") as Border;
        _fallbackBody = GetTemplateChild("FallbackBody") as SquirclePath;
        _fallbackDecorations = GetTemplateChild("FallbackDecorations") as Grid;
        _fakeGlass = null;
        _depthLayer = null;
        _bevelLayer = null;
        _prismLayer = null;
        _sheen = null;
        _rim.Clear();
        _hasShadow = false;

        ApplyGlass();
        UpdateRim();
    }

    private void OnGlassSupportChanged(object? sender, EventArgs e)
    {
        ApplyGlass();
        UpdateRim();
    }

    /// <summary>降级假玻璃是否实际显示：内容卡（!IsGlass）与真折射激活时都不显示，无需构建或更新那套降级超椭圆装饰层。</summary>
    private bool IsFallbackDecorationVisible =>
        IsGlass && !PerfSwitches.NoGlassBody && !(UseRefraction && GlassSupport.Available);

    /// <summary>
    /// 机身换真折射画刷。画刷直接读合成器里的背景，所以透出来的是面板后面真实的内容，
    /// 而不是模板里那几层渐变；不可用时保持样式给的 Acrylic 机身不动。
    /// </summary>
    private void ApplyGlass()
    {
        if (_glassBody is null)
            return;

        // 诊断开关：连降级机身也不画，整块面板只剩描边与内容 —— 没有任何读背景的画刷。
        // 用它确认「读背景的画刷」到底占每帧成本的多少（降级机身是亚克力，一样要读背景）。
        if (PerfSwitches.NoGlassBody)
        {
            _glassPending = false;
            _glass = null;
            _glassBody.Background = null;

            if (_fallbackDecorations is not null)
                _fallbackDecorations.Visibility = Visibility.Collapsed;
            if (_fallbackBody is not null)
                _fallbackBody.Visibility = Visibility.Collapsed;

            ApplyShadow();
            return;
        }

        // 内容层不是玻璃：折射、装饰层、指针光全部关掉，只留一块实心机身。
        if (!IsGlass)
        {
            _glassPending = false;
            _glass = null;
            _glassBody.Background = null;

            if (_fallbackDecorations is not null)
                _fallbackDecorations.Visibility = Visibility.Collapsed;
            if (_fallbackBody is not null)
                _fallbackBody.Visibility = Visibility.Visible;

            ApplyShadow();
            return;
        }

        var glass = UseRefraction && GlassSupport.Available;

        // 着色器自己会画菲涅尔边缘、眩光和色散，再叠一层假的高光只会把边缘糊掉。
        if (!glass)
            EnsureFallbackDecorations();
        if (_fallbackDecorations is not null)
            _fallbackDecorations.Visibility = glass ? Visibility.Collapsed : Visibility.Visible;
        if (_fallbackBody is not null)
            _fallbackBody.Visibility = glass ? Visibility.Collapsed : Visibility.Visible;

        if (!glass)
        {
            _glassPending = false;
            _glass = null;
            _glassBody.Background = null;
            ApplyShadow();
            return;
        }

        // 画刷要在控件拿到尺寸之后才连上合成器：尺寸还是 0 时连上去，
        // 着色器读到的是一块空背景，之后再大也不会自己重抓。
        if (ActualWidth <= 0 || ActualHeight <= 0)
        {
            _glassPending = true;
            return;
        }

        _glassPending = false;
        _glass ??= CreateGlassBrush();
        UpdateShapeRadius();
        SyncGlassParameters();
        if (!ReferenceEquals(_glassBody.Background, _glass))
            _glassBody.Background = _glass;
        ApplyShadow();
    }

    private void UpdateShapeRadius()
    {
        if (_glass is null)
            return;

        var radius = ComputeShapeRadius();
        if (Math.Abs(radius - _lastShapeRadius) < 0.0005)
            return;

        _lastShapeRadius = radius;
        _glass.ShapeRadius = radius;
    }

    /// <summary>
    /// 着色器里的角占位是「短边一半的百分比」，而面板的 CornerRadius 是标称半径，
    /// 两者不对齐的话折射带会被圆角裁掉，所以按实际尺寸换算成连续曲率的角占位。
    /// </summary>
    private double ComputeShapeRadius()
    {
        var inset = (BorderThickness.Left * 2) + 2;
        var half = (Math.Min(ActualWidth, ActualHeight) - inset) / 2;
        if (half <= 0)
            return 0;

        return Math.Clamp(Squircle.Footprint(CornerRadius.TopLeft, half) / half, 0, 1);
    }

    private LiquidGlassBrush CreateGlassBrush()
    {
        return new LiquidGlassBrush
        {
            // 机身：中等模糊 + 略微提亮，让玻璃比背景亮出一层，读得出「一块玻璃」而不是透明洞。
            BlurAmount = 1.3,
            BloomAmount = 0.12,
            Brightness = BodyBrightness,
            Contrast = 1.06,
            Saturation = 1.2,
            Temperature = 0.06,
            Exposure = 1.0,
            Vibrance = 0.25,

            // 折射带只吃边缘二十几像素：太宽会把整块面板弯成一团，反而看不出玻璃。
            RefThickness = RefThickness,
            RefFactor = 1.55,
            RefDispersion = 7,
            DispersionRange = 0.7,

            // 边缘光：菲涅尔与眩光都压成一条窄亮边，这是苹果玻璃最显眼的特征。
            RefFresnelRange = RefFresnelRange,
            RefFresnelHardness = 0,
            RefFresnelFactor = 68,
            GlareRange = GlareRange,
            GlareHardness = 8,
            GlareFactor = 80,
            GlareConvergence = 55,
            GlareOppositeFactor = 45,
            GlareAngle = -135,

            // 不加色：机身就是折射后的背景本身，深浅色自动跟着背景走，
            // 也就不需要在主题切换时重建画刷（重建会读到还没刷新的主题）。
            // 角按连续曲率走（ShapeRoundness = 2 是圆弧），和 XAML 各层的轮廓同源。
            ShapeRadius = ComputeShapeRadius(),
            ShapeRoundness = Squircle.Exponent,
            TintA = 0
        };
    }

    private static void OnRimWidthChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var panel = (LiquidGlassPanel)d;
        if (panel.RimWidth <= 0)
            panel.UpdateRim();
    }

    private static void OnShadowDepthChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((LiquidGlassPanel)d).ApplyShadow();

    private void UpdateInsets()
    {
        var border = Math.Max(0, BorderThickness.Left);
        BodyInset = border + 1;
        StrokeOffset = border / 2 + 1;
    }

    /// <summary>惰性构建亚克力降级态的纵深、软边折射圈、斜面光、棱镜色散与顶部高光（真折射可用时整组零创建）。</summary>
    private void EnsureFallbackDecorations()
    {
        if (_fakeGlass is not null || _fallbackDecorations is null)
            return;

        var resources = Microsoft.UI.Xaml.Application.Current.Resources;
        _depthLayer = new SquirclePath { Style = (Style)resources["LiquidDepthLayerStyle"] };
        var rimGrid = new Grid();
        _bevelLayer = new SquirclePath { Style = (Style)resources["LiquidBevelLayerStyle"] };
        _prismLayer = new SquirclePath { Style = (Style)resources["LiquidPrismLayerStyle"] };

        _fakeGlass = new Grid();
        _fakeGlass.Children.Add(_depthLayer);
        _fakeGlass.Children.Add(rimGrid);
        _fakeGlass.Children.Add(_bevelLayer);
        _fakeGlass.Children.Add(_prismLayer);

        var rimStyle = (Style)resources["LiquidRimLayerStyle"];
        _rim.Clear();
        foreach (var (outer, inner, alpha) in RimLayers)
        {
            var layer = new SquirclePath { Style = rimStyle, Opacity = alpha };
            rimGrid.Children.Add(layer);
            _rim.Add((layer, outer, inner));
        }

        _sheen = new SquirclePath { Style = (Style)resources["LiquidSheenLayerStyle"] };
        Canvas.SetLeft(_sheen, 0);
        Canvas.SetTop(_sheen, 0);
        var sheenCanvas = new Canvas { IsHitTestVisible = false };
        sheenCanvas.Children.Add(_sheen);

        _fallbackDecorations.Children.Clear();
        _fallbackDecorations.Children.Add(_fakeGlass);
        _fallbackDecorations.Children.Add(sheenCanvas);
    }

    private void UpdateRim()
    {
        UpdateInsets();

        if (IsFallbackDecorationVisible)
        {
            EnsureFallbackDecorations();

            var inset = BorderThickness.Left * 2;
            var width = Math.Max(0, ActualWidth - inset);
            var height = Math.Max(0, ActualHeight - inset);

            // 假玻璃层的折射圈本来会参与测量，而它们的尺寸又取自面板自己的尺寸：
            // 自动高度的控件会被自己的折射圈一轮轮撑大，最后撑到无穷大。给这一层钉死尺寸，
            // 它就只按面板的实际大小铺开，不再反过来影响测量。
            if (_fakeGlass is not null)
            {
                _fakeGlass.Width = width;
                _fakeGlass.Height = height;
            }

            if (_depthLayer is not null)
                _depthLayer.CornerRadius = CornerRadius;

            if (_bevelLayer is not null)
            {
                _bevelLayer.CornerRadius = CornerRadius;
                _bevelLayer.StrokeThickness = BevelThickness.Left;
            }

            if (_prismLayer is not null)
                _prismLayer.CornerRadius = CornerRadius;

            if (_sheen is not null)
                _sheen.CornerRadius = CornerRadius;

            // 圈宽默认取标称半径的一半（胶囊按短边一半算），和原先的四边条带一样宽。
            var half = Math.Max(0, (Math.Min(width, height) - 2) / 2);
            if (RimWidth <= 0)
                RimWidth = Math.Min(Math.Max(0, CornerRadius.TopLeft), half) * 0.5;

            foreach (var (layer, outer, inner) in _rim)
            {
                layer.CornerRadius = CornerRadius;

                // 描边中线落在这一层的中间，两侧各多半像素，盖住相邻两层之间的接缝。
                layer.Offset = 1 - ((outer + inner) / 2 * RimWidth);
                layer.StrokeThickness = ((inner - outer) * RimWidth) + 1;
            }
        }

        UpdateGeometry();
    }

    /// <summary>顶部高光放在 Canvas 里，不参与布局；仅在降级装饰可见时按面板尺寸更新，真折射下只原地同步圆角参数。</summary>
    private void UpdateGeometry()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
            return;

        if (IsFallbackDecorationVisible && _sheen is not null)
        {
            var inset = BorderThickness.Left;
            var width = Math.Max(0, ActualWidth - (inset * 2));
            var height = Math.Max(0, ActualHeight - (inset * 2));

            // 盒子铺满整个子盒、只画上面这一条带：带里的渐变才会按整块面板的顶部对齐。
            _sheen.CornerRadius = CornerRadius;
            _sheen.Width = width;
            _sheen.Height = height;
            _sheen.BandHeight = Math.Min(height * 0.34, 150);
        }

        if (_glassPending)
            ApplyGlass();
        else
            UpdateShapeRadius();
    }

    /// <summary>合成层投影：浅色下用偏蓝的灰，深色下用纯黑，避免浅色背景上出现脏灰边。</summary>
    private void ApplyShadow()
    {
        if (_root is null)
            return;

        // 真折射的机身会把背后的一切都折射出来，投影也在其中 —— 深色下整块面板会被自己的影子压成灰板，
        // 所以深色仍然只在降级到 Acrylic 时保留投影，浮起感交给菲涅尔边缘光。
        // 浅色（纯白背景）不一样：白底上玻璃折射一块白还是白，菲涅尔白边也看不见，
        // 玻璃必须靠投影浮起来才读得出「这是一块能点的玻璃」，所以浅色下真折射也保留投影。
        // 内容层（IsGlass = false）任何时候都不投影 —— 浮起是「能点」的信号。
        // PerfSwitches.NoShadow 是实测用的诊断开关，发布版不会设。
        var dark = ActualTheme == ElementTheme.Dark;
        var wantShadow = ShadowDepth > 0 && IsGlass && !PerfSwitches.NoShadow && !(dark && _glass is not null);
        if (!wantShadow)
        {
            if (!_hasShadow)
                return;

            _hasShadow = false;
            if (ElementCompositionPreview.GetElementVisual(_root) is SpriteVisual existing)
                existing.Shadow = null;

            return;
        }

        // WinUI 3 的合成投影只在 SpriteVisual / LayerVisual 上暴露 Shadow；XAML 元素背后的视觉本身就是 SpriteVisual。
        // 仅在确实需要投影时才取交接视觉，避免无投影的小胶囊、图标按钮与内容卡额外实例化合成对象。
        var visual = ElementCompositionPreview.GetElementVisual(_root);
        if (visual is not SpriteVisual sprite)
            return;

        var compositor = visual.Compositor;
        if (compositor is null)
            return;

        var strength = Math.Clamp(ShadowDepth / 10, 0.3, 2);
        var shadow = compositor.CreateDropShadow();

        // 让阴影沿用机身内容的透明度轮廓，否则圆角面板会拖出一个直角阴影。
        shadow.SourcePolicy = CompositionDropShadowSourcePolicy.InheritFromVisualContent;
        // 浅色用中性灰而不是蓝：背景已经没有颜色了，投影也不该再带一个颜色。
        shadow.Color = dark ? Color.FromArgb(255, 0, 0, 0) : Color.FromArgb(255, 0x14, 0x18, 0x24);
        // 浅色从 0.2 提到 0.3：浅灰底上玻璃的浮起感主要靠投影，太淡就看不出这是一块玻璃。
        shadow.Opacity = (float)(dark ? 0.55 : 0.3) * (float)Math.Min(1.4, strength);
        shadow.BlurRadius = (float)(8 + (ShadowDepth * 1.5));
        shadow.Offset = new Vector3(0, (float)(ShadowDepth * 0.45), 0);
        sprite.Shadow = shadow;
        _hasShadow = true;
    }

}
