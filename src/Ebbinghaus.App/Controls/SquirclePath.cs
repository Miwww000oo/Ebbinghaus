using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Ebbinghaus.App.Controls;

/// <summary>
/// 自己按连续曲率圆角描轮廓的 Path。面板与按钮的描边、斜面光、顶部高光、按下叠层都是它：
/// 轮廓取自与着色器同一个超椭圆模型（见 <see cref="Squircle"/>），所以每一层都贴着机身走。
///
/// Offset 是这一层相对机身边缘往外（或往里）的距离，ReferenceInset 是机身边缘相对本元素盒子的内缩；
/// 两者一减就是这一层自己的内缩。机身的角占位按本元素的实际尺寸算，
/// 轮廓变了尺寸会自动重画。
/// </summary>
public sealed class SquirclePath : Microsoft.UI.Xaml.Shapes.Path
{
    private bool _dirty = true;
    private double _lastWidth = -1;
    private double _lastHeight = -1;
    private double _lastInset = -1;
    private double _lastFootprint = -1;
    private double _lastBand = -1;

    public SquirclePath()
    {
        StrokeLineJoin = PenLineJoin.Round;
        SizeChanged += (_, _) => Rebuild();
        RegisterPropertyChangedCallback(VisibilityProperty, (_, _) =>
        {
            if (Visibility == Visibility.Visible && _dirty)
                Rebuild();
        });
    }

    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
        nameof(CornerRadius), typeof(CornerRadius), typeof(SquirclePath),
        new PropertyMetadata(default(CornerRadius), OnShapeChanged));

    public CornerRadius CornerRadius
    {
        get => (CornerRadius)GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    /// <summary>这一层相对机身边缘往外扩的距离。0 = 正贴在机身边缘上。</summary>
    public static readonly DependencyProperty OffsetProperty = DependencyProperty.Register(
        nameof(Offset), typeof(double), typeof(SquirclePath), new PropertyMetadata(0d, OnShapeChanged));

    public double Offset
    {
        get => (double)GetValue(OffsetProperty);
        set => SetValue(OffsetProperty, value);
    }

    /// <summary>机身边缘相对本元素盒子的内缩。</summary>
    public static readonly DependencyProperty ReferenceInsetProperty = DependencyProperty.Register(
        nameof(ReferenceInset), typeof(double), typeof(SquirclePath), new PropertyMetadata(1d, OnShapeChanged));

    public double ReferenceInset
    {
        get => (double)GetValue(ReferenceInsetProperty);
        set => SetValue(ReferenceInsetProperty, value);
    }

    /// <summary>只保留贴着上边的这一条带（0 = 整块轮廓）。</summary>
    public static readonly DependencyProperty BandHeightProperty = DependencyProperty.Register(
        nameof(BandHeight), typeof(double), typeof(SquirclePath), new PropertyMetadata(0d, OnShapeChanged));

    public double BandHeight
    {
        get => (double)GetValue(BandHeightProperty);
        set => SetValue(BandHeightProperty, value);
    }

    private static void OnShapeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var path = (SquirclePath)d;
        path._dirty = true;
        path.Rebuild();
    }

    /// <summary>
    /// 装饰层不参与测量：期望尺寸恒为 0，轮廓按排版给的尺寸重画。
    /// 否则面板的期望尺寸会变成「上一轮自己的大小」，内容一变就一轮轮缩下去，陷入布局循环。
    /// </summary>
    protected override Size MeasureOverride(Size availableSize) => new(0, 0);

    private void Rebuild()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0 || Visibility == Visibility.Collapsed)
        {
            _dirty = true;
            return;
        }

        var reference = Math.Max(0, ReferenceInset);
        var half = (Math.Min(ActualWidth, ActualHeight) - 2 * reference) / 2;
        var body = Squircle.Footprint(CornerRadius.TopLeft, half);
        var inset = Math.Max(0, reference - Offset);
        var footprint = body + Offset;
        var band = BandHeight;

        if (!_dirty
            && Math.Abs(ActualWidth - _lastWidth) < 0.01
            && Math.Abs(ActualHeight - _lastHeight) < 0.01
            && Math.Abs(inset - _lastInset) < 0.01
            && Math.Abs(footprint - _lastFootprint) < 0.01
            && Math.Abs(band - _lastBand) < 0.01)
        {
            return;
        }

        _dirty = false;
        _lastWidth = ActualWidth;
        _lastHeight = ActualHeight;
        _lastInset = inset;
        _lastFootprint = footprint;
        _lastBand = band;

        Data = Squircle.CreateGeometry(ActualWidth, ActualHeight, inset, footprint, band);
    }
}
