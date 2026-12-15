using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml.Media;

namespace Ebbinghaus.App.Helpers;

/// <summary>
/// 可选的帧时间探针：设 <c>EBBINGHAUS_PERF_LOG=1</c> 启动时启用。
///
/// 它做两件事：
/// · 把慢帧（两帧间隔 &gt; 20 ms）连同「当时在跑什么」逐条写进
///   <c>%LOCALAPPDATA%\Ebbinghaus\perf.log</c>；
/// · 每 5 秒按标签汇总一次**全部帧**的间隔分布 —— 卡顿不只是慢帧，
///   16 ms 与 33 ms 交替出现同样是抖动，只看慢帧会漏掉。
///
/// ## 为什么还要量 UI 线程耗时
///
/// 帧间隔是**显示通路给的节奏**，不是应用的成本：通路给 32Hz 时，每帧花 1ms 还是 30ms 看起来一样
/// （这台机器实测空闲帧恒定 31 ms，把真折射 / 投影 / 边缘模糊逐层关掉都纹丝不动）。
/// 所以间隔只能抓到「明显掉帧」，量不出余量。
///
/// 这里额外量**每帧 UI 线程实际占用的 CPU 时间**（<c>QueryThreadCycleTime</c>，粒度是 CPU 周期，
/// 比 <c>GetThreadTimes</c> 的 15.6ms 时钟粒度细得多）：它不受显示通路限制，
/// 超过 16.7ms 就说明这一帧单靠 UI 线程就已经吃满 60fps 的预算。
/// 换算用的「周期 / 毫秒」在启动时用一次 30ms 自旋标定（只在探针启用时发生）。
///
/// 默认不启用：没有环境变量时 <see cref="Start"/> 什么都不做，<see cref="Tag"/> 是空实现。
/// </summary>
public static class FrameProbe
{
    private const double SlowFrameMs = 20;

    /// <summary>60fps 一帧的预算：UI 线程单帧耗时超过它，就算显示通路再快也掉帧。</summary>
    private const double BudgetMs = 16.7;

#if DEBUG
    private const string Build = "Debug";
#else
    private const string Build = "Release";
#endif

    /// <summary>标签多久之后算过期（毫秒）：超过它还没人重新打标签，就当空闲。</summary>
    private const double TagLifetimeMs = 600;

    private static readonly double[] BucketEdges = [17, 25, 34, 50];

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentThread();

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryThreadCycleTime(IntPtr threadHandle, out ulong cycleTime);

    private static bool _enabled;
    private static DateTime _last;
    private static DateTime _tagAt;
    private static DateTime _summaryAt;
    private static string _tag = "idle";
    private static string? _path;
    private static double _cyclesPerMs;
    private static ulong _lastCycles;
    private static readonly List<string> _slow = new();
    private static readonly Dictionary<string, Stat> _stats = new();

    public static void Start()
    {
        if (Environment.GetEnvironmentVariable("EBBINGHAUS_PERF_LOG") != "1")
            return;

        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ebbinghaus");
        Directory.CreateDirectory(directory);

        _path = Path.Combine(directory, "perf.log");
        _cyclesPerMs = CalibrateCyclesPerMs();
        QueryThreadCycleTime(GetCurrentThread(), out _lastCycles);

        File.WriteAllText(_path, $"# 帧时间探针 {DateTime.Now:yyyy-MM-dd HH:mm:ss}{Environment.NewLine}"
            + $"# 构建 {Build} · {RuntimeInformation.ProcessArchitecture} · Windows {Environment.OSVersion.Version}{Environment.NewLine}"
            + $"# 开关 {PerfSwitches.Describe()}{Environment.NewLine}"
            + $"# 慢帧 = 间隔 > {SlowFrameMs} ms；汇总每 5 秒一行，桶 = ≤17 / 18-25 / 26-34 / 35-50 / >50 ms{Environment.NewLine}"
            + $"# UI 线程耗时 = 每帧 UI 线程实际占用的 CPU 时间（{(_cyclesPerMs > 0 ? $"{_cyclesPerMs:N0} 周期/ms" : "未标定")}），"
            + $"超过 {BudgetMs} ms 记为超预算{Environment.NewLine}");
        _enabled = true;
        _last = DateTime.Now;
        _summaryAt = _last;
        CompositionTarget.Rendering += OnRendering;
    }

    /// <summary>
    /// 往日志里追加一条带时间戳的说明：配置变化（主题、窗口尺寸、真折射是否启用）时调用，
    /// 这样一份日志自己就能说明是在什么条件下量的。探针没启用时什么都不做。
    /// </summary>
    public static void Note(string text)
    {
        if (_path is null)
            return;

        File.AppendAllText(_path, $"# {DateTime.Now:HH:mm:ss}  {text}{Environment.NewLine}");
    }

    /// <summary>标记「现在在跑什么」；随后的帧都记在它名下，直到别人重新打标签或过期。</summary>
    public static void Tag(string tag)
    {
        if (!_enabled)
            return;

        _tag = tag;
        _tagAt = DateTime.Now;
    }

    /// <summary>用一次 30ms 自旋标定「CPU 周期 / 毫秒」；量不到就返回 0（之后只记帧间隔）。</summary>
    private static double CalibrateCyclesPerMs()
    {
        if (!QueryThreadCycleTime(GetCurrentThread(), out var start))
            return 0;

        var watch = Stopwatch.StartNew();
        while (watch.Elapsed.TotalMilliseconds < 30)
        {
            // 自旋：线程得真的占着 CPU，周期计数才会涨。
        }
        watch.Stop();

        return QueryThreadCycleTime(GetCurrentThread(), out var end)
            ? (end - start) / watch.Elapsed.TotalMilliseconds
            : 0;
    }

    private static void OnRendering(object? sender, object e)
    {
        var now = DateTime.Now;
        var delta = (now - _last).TotalMilliseconds;
        _last = now;

        // 上一帧到这一帧之间，UI 线程真正干活的时间（布局 + 动画求值 + 渲染提交）。
        var cpu = 0d;
        if (_cyclesPerMs > 0 && QueryThreadCycleTime(GetCurrentThread(), out var cycles))
        {
            cpu = (cycles - _lastCycles) / _cyclesPerMs;
            _lastCycles = cycles;
        }

        var tag = (now - _tagAt).TotalMilliseconds < TagLifetimeMs ? _tag : "idle";

        if (!_stats.TryGetValue(tag, out var stat))
            _stats[tag] = stat = new Stat();

        stat.Add(delta, cpu);

        if (delta > SlowFrameMs)
            _slow.Add($"{now:HH:mm:ss.fff}  间隔 {delta,6:N1} ms  UI 线程 {cpu,5:N1} ms  {tag}");

        if ((now - _summaryAt).TotalSeconds >= 5)
        {
            _summaryAt = now;
            Flush();
        }
    }

    public static void Flush()
    {
        if (_path is null)
            return;

        var lines = new List<string>(_slow);
        _slow.Clear();

        foreach (var (tag, stat) in _stats)
        {
            if (stat.Frames == 0)
                continue;

            lines.Add($"{DateTime.Now:HH:mm:ss}  汇总 {tag,-12} 帧 {stat.Frames,5}  慢帧 {stat.Slow,4}  "
                + $"平均 {stat.Sum / stat.Frames,5:N1} ms  最大 {stat.Max,5:N1} ms  "
                + $"桶 {string.Join(" / ", stat.Buckets)}  "
                + $"│ UI 线程 平均 {stat.CpuSum / stat.Frames,5:N1} ms  最大 {stat.CpuMax,5:N1} ms  "
                + $"超预算 {stat.OverBudget,4} 帧");

            stat.Reset();
        }

        if (lines.Count > 0)
            File.AppendAllLines(_path, lines);
    }

    private sealed class Stat
    {
        public int Frames { get; private set; }

        public int Slow { get; private set; }

        public double Sum { get; private set; }

        public double Max { get; private set; }

        public double CpuSum { get; private set; }

        public double CpuMax { get; private set; }

        /// <summary>UI 线程单帧耗时超过 60fps 预算的帧数。</summary>
        public int OverBudget { get; private set; }

        public int[] Buckets { get; } = new int[5];

        public void Add(double ms, double cpuMs)
        {
            Frames++;
            Sum += ms;
            CpuSum += cpuMs;

            if (ms > Max)
                Max = ms;

            if (cpuMs > CpuMax)
                CpuMax = cpuMs;

            if (ms > SlowFrameMs)
                Slow++;

            if (cpuMs > BudgetMs)
                OverBudget++;

            var bucket = 0;
            while (bucket < BucketEdges.Length && ms > BucketEdges[bucket])
                bucket++;

            Buckets[bucket]++;
        }

        public void Reset()
        {
            Frames = 0;
            Slow = 0;
            Sum = 0;
            Max = 0;
            CpuSum = 0;
            CpuMax = 0;
            OverBudget = 0;
            Array.Clear(Buckets);
        }
    }
}
