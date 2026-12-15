using System.Runtime.InteropServices;

namespace Ebbinghaus.App.Helpers;

/// <summary>运行环境探测：远程会话、省电模式、系统版本。用于材质与动画的降级决策。</summary>
public static class SystemProbe
{
    private const int SM_REMOTESESSION = 0x1000;

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

    /// <summary>远程桌面（RDP）会话中，模糊与透明会明显掉帧。</summary>
    public static bool IsRemoteSession()
    {
        try
        {
            return GetSystemMetrics(SM_REMOTESESSION) != 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Windows 10/11 的「节电模式」。</summary>
    public static bool IsBatterySaver()
    {
        try
        {
            return GetSystemPowerStatus(out var status) && status.SystemStatusFlag == 1;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>形如 "10.0.22631" 的系统版本，用于设置页展示与降级说明。</summary>
    public static string WindowsVersionText()
    {
        var version = System.Environment.OSVersion.Version;
        return $"{version.Major}.{version.Minor}.{version.Build}";
    }


    private const int SPI_GETUIEFFECTS = 0x103E;
    private const int SPI_GETCLIENTAREAANIMATION = 0x1042;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(int action, int param, out bool value, int winIni);

    /// <summary>「透明效果」辅助功能开关（设置 → 个性化 → 颜色 → 透明效果）。关闭后所有材质必须退化为不透明。</summary>
    public static bool IsTransparencyEnabled()
    {
        try
        {
            var ui = new Windows.UI.ViewManagement.UISettings();
            if (!ui.AdvancedEffectsEnabled)
                return false;
        }
        catch
        {
            // 老系统没有 AdvancedEffectsEnabled 时继续用 SPI 判断。
        }

        try
        {
            return SystemParametersInfo(SPI_GETUIEFFECTS, 0, out var enabled, 0) && enabled;
        }
        catch
        {
            return true;
        }
    }

    /// <summary>系统「动画效果」开关。关闭时不做装饰性动画。</summary>
    public static bool IsAnimationEnabled()
    {
        try
        {
            return SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, out var enabled, 0) && enabled;
        }
        catch
        {
            return true;
        }
    }

    /// <summary>高对比度模式下玻璃一律退化为纯色。</summary>
    public static bool IsHighContrast()
    {
        try
        {
            return new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsWindows11OrGreater => System.Environment.OSVersion.Version.Build >= 22000;
}