using System;
using System.Runtime.InteropServices;

namespace Ebbinghaus.App.Helpers;

/// <summary>
/// 真折射玻璃（LiquidGlassWinUI）的可用性闸门。
///
/// 该画刷的原生运行时是 IAT Hook 实现的，一旦 hook 装不上或着色器链接失败，
/// 画刷会退化成一块纯红矩形而不是透明 —— 所以必须先探测，探测通过才允许任何面板使用它。
/// </summary>
public static class GlassSupport
{
    private static bool _probed;

    /// <summary>环境是否有可能跑真折射：x64 进程、透明效果开启、非高对比度、非远程会话。</summary>
    public static bool IsCandidate =>
        RuntimeInformation.ProcessArchitecture == Architecture.X64 &&
        MaterialHelper.TransparencyEnabled &&
        !MaterialHelper.HighContrast &&
        !SystemProbe.IsRemoteSession();

    /// <summary>探测已通过，可以安全使用真折射画刷。</summary>
    public static bool Available { get; private set; }

    public static string? FailureReason { get; private set; }

    /// <summary>设置页展示用的一行状态。</summary>
    public static string StatusText
    {
        get
        {
            if (Available)
                return "真折射    已启用";
            if (FailureReason is null)
                return "真折射    探测中";
            return $"真折射    未启用 — {FailureReason}";
        }
    }

    /// <summary>探测结论变化时触发，已存在的面板据此换上或撤下折射画刷。</summary>
    public static event EventHandler? Changed;

    /// <summary>由启动流程在探测画刷连上合成器之后调用一次。</summary>
    public static void Report(string? error)
    {
        if (PerfSwitches.NoGlass)
            error = "临时强制降级";

        if (_probed)
            return;

        _probed = true;

        if (!IsCandidate)
            FailureReason = "当前环境不支持（需要 x64 进程，且开启透明效果、非高对比度、非远程会话）。";
        else if (!string.IsNullOrWhiteSpace(error))
            FailureReason = error.Split('\n')[0].Trim();
        else
            Available = true;

        Changed?.Invoke(null, EventArgs.Empty);
    }
}
