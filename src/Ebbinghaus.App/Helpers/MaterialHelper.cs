using System;
using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.UI;

namespace Ebbinghaus.App.Helpers;

/// <summary>
/// 窗口背景与系统开关的探测。
///
/// 窗口**不装**系统材质（Acrylic / Mica）：背景层在两个主题下都是不透明的纯色画布，
/// 装上只会每帧多合成一层整窗模糊，结果被完全盖住 —— 纯浪费。
/// 这里只探测系统开关，供玻璃、动画与边缘模糊决定要不要关掉装饰。
/// </summary>
public static class MaterialHelper
{
    private const int GclpHbrBackground = -10;
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const uint WmPaint = 0x000F;
    private const uint WmEraseBkgnd = 0x0014;
    private const uint WmNcDestroy = 0x0082;
    private const uint RdwInvalidate = 0x0001;
    private const uint RdwErase = 0x0004;
    private const uint RdwFrame = 0x0400;
    private const uint RdwUpdatenow = 0x0100;
    private const nuint SubclassId = 0xEB1A;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private delegate IntPtr SubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, nuint uIdSubclass, nuint dwRefData);

    // 与 Styles/Colors.xaml 的 CanvasFallbackBrush 严格一致（COLORREF 格式为 0x00BBGGRR）：
    // 深色 #1B1C1F -> 0x001F1C1B；浅色 #E6E7EA -> 0x00EAE7E6。
    private static readonly IntPtr DarkCanvasBrush = CreateSolidBrush(0x001F1C1B);
    private static readonly IntPtr LightCanvasBrush = CreateSolidBrush(0x00EAE7E6);
    private static readonly SubclassProc FrameSubclassDelegate = OnWindowFrameSubclass;

    private static IntPtr _currentCanvasBrush = LightCanvasBrush;
    private static IntPtr _subclassedHwnd;

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateSolidBrush(uint crColor);

    [DllImport("user32.dll", EntryPoint = "SetClassLongPtrW")]
    private static extern IntPtr SetClassLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(IntPtr hWnd, out NativeRect lpRect);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("user32.dll")]
    private static extern int FillRect(IntPtr hDC, ref NativeRect lprc, IntPtr hbr);

    [DllImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, nuint uIdSubclass, nuint dwRefData);

    [DllImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, nuint uIdSubclass);

    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
    public static bool TransparencyEnabled { get; private set; } = true;

    public static bool AnimationsEnabled { get; private set; } = true;

    public static bool HighContrast { get; private set; }

    /// <summary>设置页那一行展示用的一句话。</summary>
    public static string BackdropText => "纯色画布 · 系统材质未启用";

    /// <summary>探测系统开关，并确保窗口没有挂系统材质。</summary>
    public static void Apply(Window window)
    {
        TransparencyEnabled = !SystemProbe.IsHighContrast() && SystemProbe.IsTransparencyEnabled();
        HighContrast = SystemProbe.IsHighContrast();
        AnimationsEnabled = SystemProbe.IsAnimationEnabled() && !SystemProbe.IsRemoteSession();

        try
        {
            window.SystemBackdrop = null;
        }
        catch (Exception ex)
        {
            App.LogError("MaterialHelper.Apply", ex);
        }
    }

    public static string BuildDiagnostics()
    {
        var transparency = TransparencyEnabled ? "开启" : "关闭（已禁用玻璃与边缘模糊）";
        var animations = AnimationsEnabled ? "开启" : "关闭";
        return string.Join(Environment.NewLine, new[]
        {
            $"系统版本    Windows {SystemProbe.WindowsVersionText()}（{(SystemProbe.IsWindows11OrGreater ? "11" : "10")}）",
            "窗口背景    纯色画布（不透明），未启用系统材质",
            $"透明效果    {(HighContrast ? "高对比度模式 — 已禁用玻璃" : transparency)}",
            $"系统动画    {animations}",
            GlassSupport.StatusText
        });
    }

    /// <summary>内容延伸进标题栏，胶囊按钮透明化并随主题换前景色。</summary>
    public static bool ApplyTitleBar(Window window, bool isDark)
    {
        try
        {
            window.ExtendsContentIntoTitleBar = true;
            SyncNativeWindowFrame(window, isDark);

            var titleBar = window.AppWindow?.TitleBar;
            if (titleBar is null)
                return false;

            titleBar.ButtonBackgroundColor = Colors.Transparent;
            titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
            titleBar.ButtonForegroundColor = isDark ? Colors.White : Colors.Black;
            titleBar.ButtonInactiveForegroundColor = isDark ? Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x99, 0x00, 0x00, 0x00);
            titleBar.ButtonHoverBackgroundColor = isDark ? Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x14, 0x00, 0x00, 0x00);
            titleBar.ButtonHoverForegroundColor = isDark ? Colors.White : Colors.Black;
            titleBar.ButtonPressedBackgroundColor = isDark ? Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x1F, 0x00, 0x00, 0x00);
            titleBar.ButtonPressedForegroundColor = isDark ? Colors.White : Colors.Black;
            return true;
        }
        catch (Exception ex)
        {
            App.LogError("MaterialHelper.ApplyTitleBar", ex);
            return false;
        }
    }

    /// <summary>
    /// 修复 Windows 10 下 ExtendsContentIntoTitleBar 的顶边 1px 白条：
    /// WinUI 3 在 Windows 10 上会把 XAML 宿主（DesktopChildSiteBridge）从 clientY=1 开始排布，
    /// 露出外层 Win32 窗口（默认 hbrBackground = COLOR_WINDOW 纯白）的顶边第 0 行像素；
    /// 同步 DWM 暗色属性并将外层窗口背景刷及顶边 1px 重绘对齐到当前主题画布色即可彻底消除该白线。
    /// </summary>
    private static void SyncNativeWindowFrame(Window window, bool isDark)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        if (hwnd == IntPtr.Zero)
            return;

        _currentCanvasBrush = isDark ? DarkCanvasBrush : LightCanvasBrush;

        var darkAttr = isDark ? 1 : 0;
        _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref darkAttr, sizeof(int));

        if (IntPtr.Size == 8)
            _ = SetClassLongPtr64(hwnd, GclpHbrBackground, _currentCanvasBrush);

        if (_subclassedHwnd != hwnd)
        {
            if (SetWindowSubclass(hwnd, FrameSubclassDelegate, SubclassId, 0))
                _subclassedHwnd = hwnd;
        }

        _ = RedrawWindow(hwnd, IntPtr.Zero, IntPtr.Zero, RdwInvalidate | RdwErase | RdwFrame | RdwUpdatenow);
        PaintTopStrip(hwnd);
    }

    private static IntPtr OnWindowFrameSubclass(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam, nuint uIdSubclass, nuint dwRefData)
    {
        switch (uMsg)
        {
            case WmEraseBkgnd:
                if (GetClientRect(hWnd, out var eraseRect))
                    _ = FillRect(wParam, ref eraseRect, _currentCanvasBrush);
                return (IntPtr)1;

            case WmPaint:
                var result = DefSubclassProc(hWnd, uMsg, wParam, lParam);
                PaintTopStrip(hWnd);
                return result;

            case WmNcDestroy:
                _ = RemoveWindowSubclass(hWnd, FrameSubclassDelegate, SubclassId);
                if (_subclassedHwnd == hWnd)
                    _subclassedHwnd = IntPtr.Zero;
                break;
        }

        return DefSubclassProc(hWnd, uMsg, wParam, lParam);
    }

    private static void PaintTopStrip(IntPtr hWnd)
    {
        if (!GetClientRect(hWnd, out var client) || client.Right <= 0)
            return;

        var dc = GetDC(hWnd);
        if (dc == IntPtr.Zero)
            return;

        try
        {
            var strip = new NativeRect { Left = 0, Top = 0, Right = client.Right, Bottom = 2 };
            _ = FillRect(dc, ref strip, _currentCanvasBrush);
        }
        finally
        {
            _ = ReleaseDC(hWnd, dc);
        }
    }
}