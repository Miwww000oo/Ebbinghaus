using System;
using Ebbinghaus.App.Helpers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Foundation;

namespace Ebbinghaus.App.Controls;

/// <summary>
/// 按下才变玻璃：开关与滑杆平时是普通控件，按住 / 拖动的那一刻亮起一块玻璃，松手恢复原样。
///
/// 玻璃是交互层的信号 —— 平时不亮，所以它一亮你就知道「现在是我在操作它」。
/// 做法是在控件自己的轨道 / 滑块上叠一层 <see cref="LiquidGlassPanel"/>（不参与命中测试），
/// 位置与尺寸抄自被盖住的那一层，所以控件的期望尺寸不变。
/// </summary>
public static class PressGlass
{
    /// <summary>盖在开关轨道上的模板部件名（WinUI 3 ToggleSwitch）。</summary>
    private const string SwitchTrackPart = "SwitchKnobBounds";

    /// <summary>盖在滑杆滑块上的模板部件名（WinUI 3 Slider）。</summary>
    private static readonly string[] SliderThumbParts = ["HorizontalThumb", "VerticalThumb"];

    private static readonly TimeSpan FadeIn = TimeSpan.FromSeconds(0.12);
    private static readonly TimeSpan FadeOut = TimeSpan.FromSeconds(0.26);

    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(PressGlass), new PropertyMetadata(false, OnIsEnabledChanged));

    private static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached(
        "State", typeof(PressState), typeof(PressGlass), new PropertyMetadata(null));

    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
            return;

        element.Loaded -= OnLoaded;
        if ((bool)e.NewValue)
            element.Loaded += OnLoaded;
    }

    private static void OnLoaded(object sender, RoutedEventArgs e)
    {
        var element = (FrameworkElement)sender;
        if (element.GetValue(StateProperty) is not null)
            return;

        // 模板部件要等控件套上模板之后才在视觉树里，所以放在 Loaded 之后低优先级再找一次。
        element.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (element.GetValue(StateProperty) is not null)
                return;

            var target = FindTarget(element);
            if (target is null || VisualTreeHelper.GetParent(target) is not Panel host)
                return;

            element.SetValue(StateProperty, new PressState(element, host, target));
        });
    }

    /// <summary>找到要盖住的那一层：开关的轨道、滑杆的滑块。</summary>
    private static FrameworkElement? FindTarget(FrameworkElement element)
    {
        if (element is ToggleSwitch)
            return FindByName(element, SwitchTrackPart);

        if (element is Slider)
        {
            foreach (var part in SliderThumbParts)
            {
                if (FindByName(element, part) is { } thumb)
                    return thumb;
            }
        }

        return null;
    }

    private static FrameworkElement? FindByName(DependencyObject root, string name)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement { Name: var n } fe && n == name)
                return fe;

            if (FindByName(child, name) is { } found)
                return found;
        }

        return null;
    }

    private sealed class PressState
    {
        private readonly FrameworkElement _owner;
        private readonly FrameworkElement _target;
        private readonly Panel _host;
        private readonly Panel _root;
        private Canvas? _layer;
        private LiquidGlassPanel? _glass;
        private Storyboard? _fadeIn;
        private Storyboard? _fadeOut;
        private bool _pressed;

        public PressState(FrameworkElement owner, Panel host, FrameworkElement target)
        {
            _owner = owner;
            _host = host;
            _target = target;

            // 优先把玻璃挂在控件模板根上的一层 Canvas 里：位置按目标**实际渲染出来的矩形**算，
            // 不依赖目标在父容器里是怎么摆的（Grid.Row / Canvas.Left / RenderTransform 都算得对）。
            // 早先只抄对齐、外边距与尺寸，没抄 Grid.Row/Column、Canvas.Left/Top，
            // 玻璃就落到了默认格子里 —— 在开关上表现为轨道上方漂着一条玻璃碎片。
            _root = VisualTreeHelper.GetChild(owner, 0) as Panel ?? host;

            // 控件内部会把指针事件标成已处理，所以要 handledEventsToo。
            owner.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(OnPressed), true);
            owner.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(OnReleased), true);
            owner.AddHandler(UIElement.PointerCanceledEvent, new PointerEventHandler(OnReleased), true);
            owner.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler(OnReleased), true);
            owner.Unloaded += (_, _) => Release(animate: false);
        }

        private void OnPressed(object sender, PointerRoutedEventArgs e) => Press();

        private void OnReleased(object sender, PointerRoutedEventArgs e) => Release(animate: true);

        private void Press()
        {
            if (_pressed)
                return;

            _pressed = true;
            EnsureGlass();

            if (_glass is null)
                return;

            SyncGeometry();

            // 上一次松手的淡出可能还没跑完：先停掉，否则它的回调会把刚亮起的玻璃收起来。
            _fadeOut?.Stop();
            _glass.Visibility = Visibility.Visible;

            if (!MaterialHelper.AnimationsEnabled)
            {
                _glass.Opacity = 1;
                return;
            }

            _fadeIn ??= BuildFade(1, FadeIn);
            _fadeIn.Begin();
        }

        private void Release(bool animate)
        {
            if (!_pressed)
                return;

            _pressed = false;

            if (_glass is null)
                return;

            _fadeIn?.Stop();

            if (!animate || !MaterialHelper.AnimationsEnabled)
            {
                _glass.Opacity = 0;
                _glass.Visibility = Visibility.Collapsed;
                return;
            }

            _fadeOut ??= BuildFade(0, FadeOut);
            _fadeOut.Begin();
        }

        private void EnsureGlass()
        {
            if (_glass is not null)
                return;

            if (Microsoft.UI.Xaml.Application.Current.Resources["LiquidGlassPanelTemplate"] is not ControlTemplate template)
                return;

            // 和按钮机身同一套参数：矮控件的折射带要按比例收窄，否则整块会被弯成一团。
            _glass = new LiquidGlassPanel
            {
                Template = template,
                CornerRadius = new CornerRadius(999),
                Background = Microsoft.UI.Xaml.Application.Current.Resources["GlassFillBrush"] as Brush,
                IsHitTestVisible = false,
                ShadowDepth = 0,
                BodyBrightness = 0,
                RefThickness = 10,
                RefFresnelRange = 14,
                GlareRange = 16,
                Opacity = 0,
                Visibility = Visibility.Collapsed
            };

            if (_root is Grid grid)
            {
                // 一层铺满整个模板根的 Canvas：Canvas 的期望尺寸恒为 0，不会撑大控件，
                // 跨满所有行列后它的原点就是控件原点，玻璃按目标矩形直接定位。
                _layer = new Canvas
                {
                    IsHitTestVisible = false,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch
                };

                Grid.SetRow(_layer, 0);
                Grid.SetColumn(_layer, 0);
                Grid.SetRowSpan(_layer, Math.Max(1, grid.RowDefinitions.Count));
                Grid.SetColumnSpan(_layer, Math.Max(1, grid.ColumnDefinitions.Count));
                _layer.Children.Add(_glass);
                grid.Children.Add(_layer);
                Canvas.SetZIndex(_layer, 1);
                return;
            }

            // 退路：目标自己的父面板不是 Grid 时，仍然挂在它旁边并抄它的布局方式。
            _host.Children.Add(_glass);
            Canvas.SetZIndex(_glass, 1);
        }

        /// <summary>把玻璃摆到被盖住那一层的正上方。</summary>
        private void SyncGeometry()
        {
            if (_glass is null)
                return;

            if (_layer is not null)
            {
                var bounds = _target
                    .TransformToVisual(_layer)
                    .TransformBounds(new Rect(0, 0, _target.ActualWidth, _target.ActualHeight));

                _glass.HorizontalAlignment = HorizontalAlignment.Left;
                _glass.VerticalAlignment = VerticalAlignment.Top;
                _glass.Width = bounds.Width;
                _glass.Height = bounds.Height;
                Canvas.SetLeft(_glass, bounds.X);
                Canvas.SetTop(_glass, bounds.Y);
                return;
            }

            // 退路：抄目标的对齐、外边距、尺寸，以及它在父容器里的位置（Grid 行列 / Canvas 坐标）。
            _glass.HorizontalAlignment = _target.HorizontalAlignment;
            _glass.VerticalAlignment = _target.VerticalAlignment;
            _glass.Margin = _target.Margin;
            _glass.Width = _target.ActualWidth;
            _glass.Height = _target.ActualHeight;

            if (_host is Grid)
            {
                Grid.SetRow(_glass, Grid.GetRow(_target));
                Grid.SetColumn(_glass, Grid.GetColumn(_target));
                Grid.SetRowSpan(_glass, Grid.GetRowSpan(_target));
                Grid.SetColumnSpan(_glass, Grid.GetColumnSpan(_target));
            }
            else if (_host is Canvas)
            {
                Canvas.SetLeft(_glass, Canvas.GetLeft(_target));
                Canvas.SetTop(_glass, Canvas.GetTop(_target));
            }
        }

        private Storyboard BuildFade(double to, TimeSpan duration)
        {
            if (_glass is null)
                return new Storyboard();

            var animation = new DoubleAnimation
            {
                To = to,
                Duration = new Duration(duration),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };

            Storyboard.SetTarget(animation, _glass);
            Storyboard.SetTargetProperty(animation, "Opacity");

            var storyboard = new Storyboard();
            storyboard.Children.Add(animation);

            if (to <= 0)
            {
                storyboard.Completed += (_, _) =>
                {
                    // 淡出期间又被按下了的话，玻璃该留着。
                    if (!_pressed && _glass is not null)
                        _glass.Visibility = Visibility.Collapsed;
                };
            }

            return storyboard;
        }
    }
}
