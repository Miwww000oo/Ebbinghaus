using System;
using System.Collections.Generic;

namespace Ebbinghaus.App.Helpers;

/// <summary>
/// 性能实测用的诊断开关：默认全部不生效，只有设了环境变量才关掉某一层，
/// 用来把「每帧成本落在哪一层」分开量。发布版不会设这些变量，行为与平时完全一致。
///
/// · <c>EBBINGHAUS_NO_GLASS=1</c>      所有面板退回降级玻璃（不连真折射画刷）
/// · <c>EBBINGHAUS_NO_SHADOW=1</c>     所有面板不投影
/// · <c>EBBINGHAUS_NO_EDGE_BLUR=1</c>  内容上、下两条边的渐进模糊整层关掉
/// · <c>EBBINGHAUS_NO_GLASS_BODY=1</c> 连降级机身也不画：面板只剩描边与内容，没有任何读背景的画刷
///   （降级机身是亚克力，一样要读背景 —— 只关真折射测不出差别的原因就在这）
/// · <c>EBBINGHAUS_WINDOW=宽x高</c>     启动窗口尺寸，默认 1320×880。用来判断成本是按像素算还是固定开销
///
/// 配合 <c>EBBINGHAUS_PERF_LOG=1</c>（<see cref="FrameProbe"/>）使用：跑一次关一层，
/// 看 <c>perf.log</c> 里的平均帧间隔往哪一档掉。
/// </summary>
public static class PerfSwitches
{
    public static readonly bool NoGlass = Environment.GetEnvironmentVariable("EBBINGHAUS_NO_GLASS") == "1";

    public static readonly bool NoShadow = Environment.GetEnvironmentVariable("EBBINGHAUS_NO_SHADOW") == "1";

    public static readonly bool NoEdgeBlur = Environment.GetEnvironmentVariable("EBBINGHAUS_NO_EDGE_BLUR") == "1";

    public static readonly bool NoGlassBody = Environment.GetEnvironmentVariable("EBBINGHAUS_NO_GLASS_BODY") == "1";

    /// <summary>启动窗口尺寸（<c>EBBINGHAUS_WINDOW=640x400</c>），解析不了就返回 null。</summary>
    public static (int Width, int Height)? WindowSize
    {
        get
        {
            var raw = Environment.GetEnvironmentVariable("EBBINGHAUS_WINDOW");
            if (string.IsNullOrWhiteSpace(raw))
                return null;

            var parts = raw.Split('x', 'X');
            return parts.Length == 2 && int.TryParse(parts[0], out var width) && int.TryParse(parts[1], out var height)
                ? (width, height)
                : null;
        }
    }

    /// <summary>
    /// <c>EBBINGHAUS_WINDOW_ON=largest</c>：把窗口挪到工作区最大的那块屏上。
    /// 这台机器挂着好几块虚拟显示器，窗口默认落在主屏（往往是虚拟的那块），帧节奏会被它定死。
    /// </summary>
    public static bool MoveToLargestScreen => Environment.GetEnvironmentVariable("EBBINGHAUS_WINDOW_ON") == "largest";

    /// <summary>写进 perf.log 头部的一句话：这次实测关掉了哪些层。</summary>
    public static string Describe()
    {
        var parts = new List<string>();

        if (NoGlass)
            parts.Add("无真折射");
        if (NoShadow)
            parts.Add("无投影");
        if (NoEdgeBlur)
            parts.Add("无边缘模糊");
        if (NoGlassBody)
            parts.Add("无玻璃机身");
        if (WindowSize is { } size)
            parts.Add($"窗口 {size.Width}×{size.Height}");
        if (MoveToLargestScreen)
            parts.Add("挪到最大屏");

        return parts.Count == 0 ? "全部开启（默认）" : string.Join("、", parts);
    }
}
