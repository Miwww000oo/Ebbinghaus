using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using Windows.Foundation;

namespace Ebbinghaus.App.Helpers;

/// <summary>
/// 动效基元。位移与缩放走 XAML 的 <see cref="UIElement.RenderTransform"/>（引擎自己建的
/// <see cref="TranslateTransform"/> / <see cref="ScaleTransform"/>），不透明度走 <see cref="UIElement.Opacity"/>，
/// 统一受 <see cref="MaterialHelper.AnimationsEnabled"/> 控制：系统关动画或远程会话时直接落到终点，不播过渡。
///
/// ## 为什么不用 composition 的弹簧动画
///
/// composition 的自然运动动画（<c>Compositor.CreateSpringScalarAnimation</c>，Windows 10 1709 起可用）确实存在，
/// 但接不到 XAML 元素的位移上。实测（WindowsAppSDK 2.2）能确定的只有两条：
///
/// · <c>ElementCompositionPreview.GetElementVisual</c> 返回的是 ContainerVisual，它上面**没有</c> <c>"Translation"</c>
///   这个可动画属性（抛 <c>ArgumentException: The specified property was not found</c>）——
///   UWP 时代要先 <c>SetIsTranslationEnabled</c> 打开的那个属性，在 WindowsAppSDK 2.2 里开关已被移除、属性也不再可用。
///   位移没有「叠加在布局之上」的入口，而 <c>Offset</c> 是 XAML 布局写的那份。
/// · 变换入口互斥：对同一个元素调用过 <c>GetElementVisual</c> 之后，再写 <c>UIElement.Scale</c> / <c>CenterPoint</c>
///   会抛 <c>UnauthorizedAccessException</c>；先设 <c>RenderTransform</c> 之后写 <c>UIElement.Scale</c> 同样互斥。
///
/// **别拿「读回值不变」当证据**：UI 线程的 getter 本来就不反映合成器正在动画的值，
/// 动画期间读 <c>Offset</c> / <c>Scale</c> / <c>Opacity</c> 得到的都是 XAML 写的那份。
/// 交接视觉上的这三个属性由 XAML 拥有、composition 动画会被覆写，但这条是文档结论，不是实测结论 ——
/// 要验证得用 A/B 截图比对（<c>Controls/TrendLineChart</c> 的揭示动画就是这么验证的，它证明合成裁剪确实生效）。
///
/// 所以弹簧在这里是**曲线**，不是 composition 动画对象：引擎把阻尼振荡的解析解按 8ms 采样成
/// <see cref="DoubleAnimationUsingKeyFrames"/>，驱动对象仍是上面那三个 XAML 入口 —— 驱动对象唯一、不引入任何互操作。
/// 采样用到的接口最低版本 10240（<c>DoubleAnimationUsingKeyFrames</c> / <c>LinearDoubleKeyFrame</c> / <c>KeyTime</c>）。
/// </summary>
public static class Motion
{
    private static readonly DependencyProperty RigProperty =
        DependencyProperty.RegisterAttached("Rig", typeof(MotionRig), typeof(Motion), new PropertyMetadata(null));

    public static bool Enabled => MaterialHelper.AnimationsEnabled;

    /// <summary>进场：淡入 + 位移，offsetX / offsetY 决定从哪个方向进来。</summary>
    public static void EnterFrom(UIElement element, double offsetX, double offsetY, double duration = 340, double delay = 0)
    {
        FrameProbe.Tag("enter");

        Play(element,
            FromTo("Opacity", 0, 1, duration * 0.75, delay),
            Spring("X", offsetX, 0, duration, delay, Critical),
            Spring("Y", offsetY, 0, duration, delay, Critical));
    }

    /// <summary>进场：淡入 + 上浮，页面内容与卡片的默认进场。</summary>
    public static void Enter(UIElement element, double offsetY = 16, double duration = 340, double delay = 0)
        => EnterFrom(element, 0, offsetY, duration, delay);

    /// <summary>进度条填充：从左向右铺开。铺开不该回弹，所以仍是缓动。</summary>
    public static void Fill(UIElement element, int index = 0, double duration = 620)
    {
        if (!Enabled)
            return;

        FrameProbe.Tag("fill");
        var rig = EnsureRig(element);
        element.RenderTransformOrigin = new Point(0, 0.5);
        rig.Scale.ScaleX = 0;

        var delay = Math.Min(index * 70, 360);
        Play(element, FromTo("ScaleX", 0, 1, duration, delay, Decelerate(3)));
    }

    /// <summary>进场：从右侧推入（iOS push 的克制版，只走一小段位移）。</summary>
    public static void EnterFromRight(UIElement element, double offsetX = 36, double duration = 380, double delay = 0)
        => Play(element,
            FromTo("Opacity", 0, 1, duration * 0.7, delay),
            Spring("X", offsetX, 0, duration, delay, Critical),
            Spring("ScaleX", 0.985, 1, duration, delay, Critical),
            Spring("ScaleY", 0.985, 1, duration, delay, Critical));

    /// <summary>进场：带一点回弹的弹出，用在「本轮完成」「队列为空」这类结果态上。</summary>
    public static void Pop(UIElement element, double fromScale = 0.94, double duration = 460, double delay = 0)
        => Play(element,
            FromTo("Opacity", 0, 1, duration * 0.55, delay),
            Spring("Y", 18, 0, duration, delay, Bouncy),
            Spring("ScaleX", fromScale, 1, duration, delay, Bouncy),
            Spring("ScaleY", fromScale, 1, duration, delay, Bouncy));

    /// <summary>退场：向左滑出并淡出，返回的 Task 在退场结束后完成。</summary>
    public static Task ExitLeftAsync(UIElement element, double offsetX = -36, double duration = 170)
        => ExitAsync(element, offsetX, 0, duration);

    /// <summary>退场：按给定方向滑出并淡出。离开不该回弹，所以仍是缓动。</summary>
    public static async Task ExitAsync(UIElement element, double offsetX, double offsetY, double duration)
    {
        var ease = Accelerate();
        var storyboard = Play(element,
            To("Opacity", 0, duration, 0, ease),
            To("X", offsetX, duration, 0, ease),
            To("Y", offsetY, duration, 0, ease));

        if (storyboard is null || duration <= 0)
            return;

        var completed = new TaskCompletionSource();
        void OnCompleted(object? s, object e) => completed.TrySetResult();
        storyboard.Completed += OnCompleted;
        try
        {
            await Task.WhenAny(completed.Task, Task.Delay((int)duration + 16));
        }
        finally
        {
            storyboard.Completed -= OnCompleted;
        }
    }

    /// <summary>新页面进场：先写死初始状态避免闪一帧，等页面真正上树再播。</summary>
    public static void EnterPage(FrameworkElement? page, bool sheet)
    {
        if (page is null || !Enabled)
            return;

        FrameProbe.Tag("page-enter");
        var rig = EnsureRig(page);
        rig.Translate.Y = sheet ? 30 : 0;
        rig.Scale.ScaleX = rig.Scale.ScaleY = sheet ? 0.985 : 1;
        page.Opacity = 0;

        void Start()
        {
            page.Loaded -= OnLoaded;

            if (sheet)
            {
                Play(page,
                    FromTo("Opacity", 0, 1, 260),
                    Spring("Y", 30, 0, 460, 0, Critical),
                    Spring("ScaleX", 0.985, 1, 460, 0, Critical),
                    Spring("ScaleY", 0.985, 1, 460, 0, Critical));
            }
            else
            {
                Play(page, FromTo("Opacity", 0, 1, 180));
            }
        }

        void OnLoaded(object sender, RoutedEventArgs e) => Start();

        if (page.IsLoaded)
            page.DispatcherQueue.TryEnqueue(Start);
        else
            page.Loaded += OnLoaded;
    }

    // ── 缓动 ──────────────────────────────────────────────────────────────────

    /// <summary>苹果的减速曲线：起步快、收尾慢，位移类动画的默认选择。</summary>
    public static EasingFunctionBase Decelerate(double exponent = 4)
        => new ExponentialEase { Exponent = exponent, EasingMode = EasingMode.EaseOut };

    public static EasingFunctionBase Accelerate(double exponent = 4)
        => new ExponentialEase { Exponent = exponent, EasingMode = EasingMode.EaseIn };

    // ── 弹簧曲线 ──────────────────────────────────────────────────────────────

    /// <summary>临界阻尼：不过冲，收敛最干脆。进场用它。</summary>
    public const double Critical = 1.0;

    /// <summary>欠阻尼：会过冲再回落，约 9% 过冲。弹出与胶囊滑动用它。</summary>
    public const double Bouncy = 0.6;

    /// <summary>
    /// 阻尼振荡的归一化解：0 起步、1 收敛，阻尼比小于 1 时会过冲。
    /// 周期取动画时长，所以临界阻尼下大约在时长末尾收敛完（收敛时间约 6.6 / ω，ω = 2π / 周期）。
    /// </summary>
    public static double SpringCurve(double seconds, double dampingRatio, double periodSeconds)
    {
        var omega = (2 * Math.PI) / Math.Max(periodSeconds, 0.001);

        if (dampingRatio >= 1)
            return 1 - (Math.Exp(-omega * seconds) * (1 + (omega * seconds)));

        var damped = omega * Math.Sqrt(1 - (dampingRatio * dampingRatio));
        return 1 - (Math.Exp(-dampingRatio * omega * seconds)
                    * (Math.Cos(damped * seconds) + ((dampingRatio * omega / damped) * Math.Sin(damped * seconds))));
    }

    private static readonly ConcurrentDictionary<(int Steps, int DampingKey), double[]> SpringTableCache = new();

    /// <summary>把弹簧曲线采样成关键帧动画（归一化曲线按步数与阻尼比缓存，避免每次重复算超越函数）。</summary>
    public static DoubleAnimationUsingKeyFrames SpringFrames(
        double from, double to, double durationMs, double delayMs, double dampingRatio)
    {
        var animation = new DoubleAnimationUsingKeyFrames
        {
            Duration = new Duration(TimeSpan.FromMilliseconds(durationMs)),
            BeginTime = TimeSpan.FromMilliseconds(delayMs)
        };

        var steps = Math.Max(8, (int)Math.Ceiling(durationMs / 12));
        var samples = GetSpringSamples(steps, dampingRatio);
        var span = to - from;

        for (var i = 0; i <= steps; i++)
        {
            var at = durationMs * i / steps;
            animation.KeyFrames.Add(new LinearDoubleKeyFrame
            {
                KeyTime = KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(at)),
                Value = from + (span * samples[i])
            });
        }

        return animation;
    }

    private static double[] GetSpringSamples(int steps, double dampingRatio)
    {
        var key = (steps, (int)Math.Round(dampingRatio * 1000));
        return SpringTableCache.GetOrAdd(key, static k =>
        {
            var (count, dampingKey) = k;
            var damping = dampingKey / 1000d;
            var table = new double[count + 1];
            for (var i = 0; i <= count; i++)
                table[i] = SpringCurve((double)i / count, damping, 1.0);
            table[count] = 1.0;
            return table;
        });
    }

    // ── 引擎 ──────────────────────────────────────────────────────────────────

    private readonly record struct Track(
        string Property, double To, double? From, double Duration, double Delay,
        EasingFunctionBase? Ease, double Damping);

    private static Track To(string property, double to, double duration = 240, double delay = 0, EasingFunctionBase? ease = null)
        => new(property, to, null, duration, delay, ease, 0);

    private static Track FromTo(string property, double from, double to, double duration = 240, double delay = 0, EasingFunctionBase? ease = null)
        => new(property, to, from, duration, delay, ease, 0);

    /// <summary>弹簧轨道：阻尼比大于 0，引擎据此采样成关键帧。</summary>
    private static Track Spring(string property, double from, double to, double duration, double delay, double dampingRatio)
        => new(property, to, from, duration, delay, null, dampingRatio);

    private static Storyboard? Play(UIElement element, params Track[] tracks)
    {
        var rig = EnsureRig(element);
        Freeze(element, rig);

        if (!Enabled)
        {
            foreach (var track in tracks)
                Apply(element, rig, track);

            return null;
        }

        // 先记下未指定 From 的轨道的当前基准值，再把显式带 From 的轨道写到起点
        // （带延迟的轨道在延迟期间停在基准值，不先写起点会闪一帧完整状态；且必须排在 Freeze 之后）。
        Span<double> starts = tracks.Length <= 8 ? stackalloc double[tracks.Length] : new double[tracks.Length];
        for (var i = 0; i < tracks.Length; i++)
        {
            var track = tracks[i];
            if (track.From is double from)
            {
                starts[i] = from;
                Set(element, rig, track.Property, from);
            }
            else
            {
                starts[i] = Get(element, rig, track.Property);
            }
        }

        var storyboard = new Storyboard();
        for (var i = 0; i < tracks.Length; i++)
        {
            var track = tracks[i];
            var start = starts[i];

            // 起点已经等于终点（例如 Enter 只动 Y 时 X 为 0→0）：跳过整条时间线，省掉几十个无意义的 WinRT 关键帧对象。
            if (Math.Abs(track.To - start) < 0.0001)
            {
                Set(element, rig, track.Property, track.To);
                continue;
            }

            var target = TargetOf(element, rig, track.Property);

            if (track.Damping > 0)
            {
                var spring = SpringFrames(start, track.To, track.Duration, track.Delay, track.Damping);
                Storyboard.SetTarget(spring, target);
                Storyboard.SetTargetProperty(spring, track.Property);
                storyboard.Children.Add(spring);
                continue;
            }

            var eased = new DoubleAnimation
            {
                To = track.To,
                Duration = new Duration(TimeSpan.FromMilliseconds(track.Duration)),
                BeginTime = TimeSpan.FromMilliseconds(track.Delay),
                EasingFunction = track.Ease ?? Decelerate()
            };

            if (track.From is double from)
                eased.From = from;

            Storyboard.SetTarget(eased, target);
            Storyboard.SetTargetProperty(eased, track.Property);
            storyboard.Children.Add(eased);
        }

        if (storyboard.Children.Count == 0)
            return null;

        rig.Storyboard = storyboard;
        storyboard.Completed += (_, _) =>
        {
            if (!ReferenceEquals(rig.Storyboard, storyboard))
                return;

            rig.Storyboard = null;
            foreach (var track in tracks)
                Apply(element, rig, track);

            storyboard.Stop();
        };

        storyboard.Begin();
        return storyboard;
    }

    /// <summary>把正在播的动画定格成基准值：后续动画从当前状态接着走，不会跳。</summary>
    private static void Freeze(UIElement element, MotionRig rig)
    {
        var x = rig.Translate.X;
        var y = rig.Translate.Y;
        var scaleX = rig.Scale.ScaleX;
        var scaleY = rig.Scale.ScaleY;
        var opacity = element.Opacity;

        rig.Storyboard?.Stop();
        rig.Storyboard = null;

        rig.Translate.X = x;
        rig.Translate.Y = y;
        rig.Scale.ScaleX = scaleX;
        rig.Scale.ScaleY = scaleY;
        element.Opacity = opacity;
    }

    private static void Apply(UIElement element, MotionRig rig, Track track)
        => Set(element, rig, track.Property, track.To);

    private static double Get(UIElement element, MotionRig rig, string property) => property switch
    {
        "X" => rig.Translate.X,
        "Y" => rig.Translate.Y,
        "ScaleX" => rig.Scale.ScaleX,
        "ScaleY" => rig.Scale.ScaleY,
        "Opacity" => element.Opacity,
        _ => 0
    };

    private static void Set(UIElement element, MotionRig rig, string property, double value)
    {
        switch (property)
        {
            case "X":
                rig.Translate.X = value;
                break;
            case "Y":
                rig.Translate.Y = value;
                break;
            case "ScaleX":
                rig.Scale.ScaleX = value;
                break;
            case "ScaleY":
                rig.Scale.ScaleY = value;
                break;
            case "Opacity":
                element.Opacity = value;
                break;
        }
    }

    private static DependencyObject TargetOf(UIElement element, MotionRig rig, string property) => property switch
    {
        "X" or "Y" => rig.Translate,
        "ScaleX" or "ScaleY" => rig.Scale,
        _ => element
    };

    private static MotionRig EnsureRig(UIElement element)
    {
        if (element.GetValue(RigProperty) is MotionRig existing)
            return existing;

        var translate = new TranslateTransform();
        var scale = new ScaleTransform();
        var group = new TransformGroup();

        if (element.RenderTransform is Transform current)
            group.Children.Add(current);

        group.Children.Add(translate);
        group.Children.Add(scale);
        element.RenderTransform = group;

        if (element.RenderTransformOrigin == default)
            element.RenderTransformOrigin = new Point(0.5, 0.5);

        var rig = new MotionRig(translate, scale);
        element.SetValue(RigProperty, rig);
        return rig;
    }

    private sealed class MotionRig
    {
        public MotionRig(TranslateTransform translate, ScaleTransform scale)
        {
            Translate = translate;
            Scale = scale;
        }

        public TranslateTransform Translate { get; }

        public ScaleTransform Scale { get; }

        public Storyboard? Storyboard { get; set; }

    }

    // ── 数字滚动 ──────────────────────────────────────────────────────────────

    /// <summary>给绑定了数字的 TextBlock 加上「从旧值滚到新值」。</summary>
    public static readonly DependencyProperty CountUpProperty =
        DependencyProperty.RegisterAttached("CountUp", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnCountUpChanged));

    private static readonly DependencyProperty CounterProperty =
        DependencyProperty.RegisterAttached("Counter", typeof(Counter), typeof(Motion), new PropertyMetadata(null));

    public static bool GetCountUp(UIElement element) => (bool)element.GetValue(CountUpProperty);

    public static void SetCountUp(UIElement element, bool value) => element.SetValue(CountUpProperty, value);

    private static void OnCountUpChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock block)
            return;

        if (e.NewValue is not true)
        {
            if (block.GetValue(CounterProperty) is Counter attached)
            {
                block.UnregisterPropertyChangedCallback(TextBlock.TextProperty, attached.Token);
                attached.Stop();
                block.ClearValue(CounterProperty);
            }

            return;
        }

        var counter = new Counter(block);
        counter.Token = block.RegisterPropertyChangedCallback(TextBlock.TextProperty, counter.OnTextChanged);
        block.SetValue(CounterProperty, counter);
    }

    private sealed class Counter
    {
        private const double DurationMs = 760;

        private static readonly List<Counter> ActiveCounters = new();
        private static bool _renderingSubscribed;

        [ThreadStatic]
        private static TextBlock? _measureProbe;

        private readonly TextBlock _block;
        private Binding? _binding;
        private bool _running;
        private bool _locked;
        private double _current;
        private double _from;
        private double _to;
        private string _prefix = string.Empty;
        private string _suffix = string.Empty;
        private string _format = "0";
        private string _lastRendered = string.Empty;
        private long _startedTimestamp;

        public Counter(TextBlock block)
        {
            _block = block;
            _block.Unloaded += (_, _) => Stop();
        }

        public long Token { get; set; }

        public void OnTextChanged(DependencyObject sender, DependencyProperty dp)
        {
            if (_running || !Enabled)
                return;

            if (!TryParse(_block.Text, out _prefix, out var target, out _format, out _suffix))
                return;

            // 滚动期间要直接写 Text，会顶掉绑定，所以先把绑定存下来，滚完再接回去
            _binding ??= _block.GetBindingExpression(TextBlock.TextProperty)?.ParentBinding;
            if (_binding is null)
                return;

            _from = _current;
            _to = target;
            if (Math.Abs(_to - _from) < 0.005)
            {
                _current = _to;
                return;
            }

            _running = true;
            _startedTimestamp = Stopwatch.GetTimestamp();
            _lastRendered = _block.Text;
            LockWidth(_prefix + _to.ToString(_format, CultureInfo.CurrentCulture) + _suffix);
            RegisterActive(this);
        }

        public void Stop()
        {
            UnregisterActive(this);

            if (_running)
                Restore();

            _running = false;
        }

        private bool Step(long nowTimestamp)
        {
            var elapsedMs = Stopwatch.GetElapsedTime(_startedTimestamp, nowTimestamp).TotalMilliseconds;
            var progress = Math.Clamp(elapsedMs / DurationMs, 0, 1);
            var eased = 1 - Math.Pow(1 - progress, 4);
            var value = _from + (_to - _from) * eased;

            var formatted = _prefix + value.ToString(_format, CultureInfo.CurrentCulture) + _suffix;
            if (!string.Equals(formatted, _lastRendered, StringComparison.Ordinal))
            {
                _lastRendered = formatted;
                _block.Text = formatted;
            }

            return progress >= 1;
        }

        private static void RegisterActive(Counter counter)
        {
            if (!ActiveCounters.Contains(counter))
                ActiveCounters.Add(counter);

            if (_renderingSubscribed)
                return;

            _renderingSubscribed = true;
            CompositionTarget.Rendering += OnRenderingTick;
        }

        private static void UnregisterActive(Counter counter)
        {
            ActiveCounters.Remove(counter);
            if (ActiveCounters.Count == 0 && _renderingSubscribed)
            {
                _renderingSubscribed = false;
                CompositionTarget.Rendering -= OnRenderingTick;
            }
        }

        private static void OnRenderingTick(object? sender, object e)
        {
            if (ActiveCounters.Count == 0)
            {
                if (_renderingSubscribed)
                {
                    _renderingSubscribed = false;
                    CompositionTarget.Rendering -= OnRenderingTick;
                }

                return;
            }

            FrameProbe.Tag("countup");
            var now = Stopwatch.GetTimestamp();

            for (var i = ActiveCounters.Count - 1; i >= 0; i--)
            {
                var counter = ActiveCounters[i];
                if (counter.Step(now))
                    counter.Stop();
            }
        }

        /// <summary>
        /// 滚动期间把宽度锁成「最终数字」的宽度：数字每帧变宽变窄会让父级重新布局，
        /// 整页跟着重画（页面里有玻璃面板时尤其贵）。锁住后只有这一个字块在重绘。
        /// </summary>
        private void LockWidth(string finalText)
        {
            if (_locked)
                return;

            var probe = _measureProbe ??= new TextBlock();
            probe.FontFamily = _block.FontFamily;
            probe.FontSize = _block.FontSize;
            probe.FontWeight = _block.FontWeight;
            probe.FontStyle = _block.FontStyle;
            probe.CharacterSpacing = _block.CharacterSpacing;
            probe.Text = finalText;

            probe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            _block.Width = Math.Max(probe.DesiredSize.Width, _block.ActualWidth);
            _locked = true;
        }

        private void Restore()
        {
            if (_locked)
            {
                _block.ClearValue(TextBlock.WidthProperty);
                _locked = false;
            }

            if (_binding is not null)
                _block.SetBinding(TextBlock.TextProperty, _binding);

            if (TryParse(_block.Text, out _, out var settled, out _, out _))
                _current = settled;
            else
                _current = _to;
        }

        /// <summary>只在整段文本里只有一个数字时才滚动，「1 分 30 秒」这种多段数字直接跳过。</summary>
        private static bool TryParse(string text, out string prefix, out double value, out string format, out string suffix)
        {
            prefix = string.Empty;
            suffix = string.Empty;
            value = 0;
            format = "0";

            if (string.IsNullOrEmpty(text))
                return false;

            var start = -1;
            for (var i = 0; i < text.Length; i++)
            {
                if (char.IsDigit(text[i]))
                {
                    start = i;
                    break;
                }
            }

            if (start < 0)
                return false;

            var end = start;
            var grouped = false;
            var decimals = 0;
            var dot = false;

            while (end < text.Length)
            {
                var c = text[end];

                if (char.IsDigit(c))
                {
                    if (dot)
                        decimals++;

                    end++;
                    continue;
                }

                var next = end + 1 < text.Length && char.IsDigit(text[end + 1]);
                if (next && c == ',' && !dot)
                {
                    grouped = true;
                    end++;
                    continue;
                }

                if (next && c == '.' && !dot)
                {
                    dot = true;
                    end++;
                    continue;
                }

                break;
            }

            for (var i = end; i < text.Length; i++)
            {
                if (char.IsDigit(text[i]))
                    return false;
            }

            if (!double.TryParse(text[start..end], NumberStyles.Float | NumberStyles.AllowThousands,
                    CultureInfo.CurrentCulture, out value))
                return false;

            prefix = text[..start];
            suffix = text[end..];
            format = grouped ? "N" + decimals : (decimals > 0 ? "0." + new string('#', decimals) : "0");
            return true;
        }
    }
}
