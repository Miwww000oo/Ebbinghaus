using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Ebbinghaus.App.Controls;

/// <summary>
/// 胶囊圆角。XAML 里写 CornerRadius="999" 的意图是「按短边一半收圆」，
/// 但 WinUI 按宽、高分别收圆，扁长的控件会被画成椭圆而不是胶囊。挂上这个属性后，
/// 圆角按实际尺寸收成真正的胶囊。
/// </summary>
public static class PillShape
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled", typeof(bool), typeof(PillShape), new PropertyMetadata(false, OnIsEnabledChanged));

    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
            return;

        if ((bool)e.NewValue)
        {
            element.SizeChanged += OnSizeChanged;
            Clamp(element);
            return;
        }

        element.SizeChanged -= OnSizeChanged;
    }

    private static void OnSizeChanged(object sender, SizeChangedEventArgs e) => Clamp((FrameworkElement)sender);

    private static void Clamp(FrameworkElement element)
    {
        var limit = Math.Min(element.ActualWidth, element.ActualHeight) / 2;
        if (limit <= 0)
            return;

        switch (element)
        {
            case Border border:
                border.CornerRadius = Clamp(border.CornerRadius, limit);
                break;
            case Control control:
                control.CornerRadius = Clamp(control.CornerRadius, limit);
                break;
        }
    }

    private static CornerRadius Clamp(CornerRadius radius, double limit) => new(
        Math.Min(radius.TopLeft, limit),
        Math.Min(radius.TopRight, limit),
        Math.Min(radius.BottomRight, limit),
        Math.Min(radius.BottomLeft, limit));
}
