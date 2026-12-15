using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Ebbinghaus.App.Controls;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.App.Splash;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Ebbinghaus.App;

public partial class App : Microsoft.UI.Xaml.Application
{
    private MainWindow? _window;
    private MainShell? _shell;
    private SplashConfig _splashConfig = SplashConfig.Default;
    private Stopwatch? _startupWatch;
    private Task? _dataInitialization;
    private bool _starting;

    public App()
    {
        InitializeComponent();

        UnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogError("AppDomain", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => LogError("UnobservedTask", e.Exception);
    }

    /// <summary>当前主窗口，供文件选择器取窗口句柄、主题切换取根元素、页面切页与打开编辑器。</summary>
    public static Ebbinghaus.App.MainWindow? MainWindow { get; private set; }

    public static FrameworkElement? RootElement => MainWindow?.RootElement;

    public static IntPtr MainWindowHandle
    {
        get
        {
            try
            {
                return MainWindow is null ? IntPtr.Zero : WinRT.Interop.WindowNative.GetWindowHandle(MainWindow);
            }
            catch
            {
                return IntPtr.Zero;
            }
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            _startupWatch = Stopwatch.StartNew();

            FrameProbe.Start();
            // 探针启用时 Start 里有一段 30ms 自旋标定，这一段不该算进启动成本。
            FrameProbe.Note($"启动 · 探针标定 {_startupWatch.ElapsedMilliseconds} ms");

            // 轻量窗口的视觉树里只有启动画面；主界面控件在启动画面上屏之后才创建。
            _splashConfig = SplashConfigLoader.Load();
            var window = new MainWindow(_splashConfig);
            _window = window;
            MainWindow = window;
            window.Splash.RetryRequested += (_, _) => _ = RunStartupAsync();
            window.Activate();
            NoteStartup("轻量窗口激活");

            _ = StartAfterSplashFrameAsync();
        }
        catch (Exception ex)
        {
            LogError("OnLaunched", ex);
            throw;
        }
    }

    private async Task StartAfterSplashFrameAsync()
    {
        // 60ms 让静止标识完成窗口淡入；随后立即在后台启动数据服务与模型预热，
        // 让它与加载弧线首帧、主界面 XAML 创建并行，而不是排成一条串行关键路径。
        await Task.Delay(60);
        _dataInitialization = Task.Run(() => AppServices.InitializeAsync());
        _window?.Splash.ShowLoading(_splashConfig);
        await Task.Delay(30);
        await RunStartupAsync();
    }

    private async Task RunStartupAsync()
    {
        var window = _window;
        if (_starting || window is null)
            return;

        _starting = true;
        try
        {
            if (_dataInitialization is null || _dataInitialization.IsFaulted || _dataInitialization.IsCanceled)
                _dataInitialization = Task.Run(() => AppServices.InitializeAsync());

            if (_shell is null)
            {
                _shell = new MainShell(window);
                NoteStartup("主界面已创建");
            }

            if (!await _shell.InitializeAsync(window.Splash, _dataInitialization))
                return;
            NoteStartup("主界面初始化完成");

            // 主界面此时才进入视觉树。1% 不透明度让它在启动画面后方完成真实布局与合成，
            // 随后恢复不透明，再淡出启动画面；整个过程不会露出白屏或黑屏。
            window.AttachShell(_shell);
            NoteStartup("主界面已挂载");
            await _shell.WaitForShellReadyAsync();
            NoteStartup("主界面已绘制");

            window.RevealShell();
            NoteStartup("主界面已恢复不透明");
            await window.Splash.HideAsync();
            window.RemoveSplash();
            NoteStartup("启动画面已移除");
            _shell.ScheduleIdlePrewarm();
        }
        catch (Exception ex)
        {
            LogError("RunStartupAsync", ex);

            // 主界面创建失败时数据任务可能还在跑；观察它的异常，避免留下 UnobservedTaskException。
            if (_dataInitialization is { IsFaulted: true })
            {
                try
                {
                    await _dataInitialization;
                }
                catch
                {
                    // 原始异常已经记录在启动日志里。
                }
            }

            try
            {
                window.Splash.ShowFailure(_splashConfig);
            }
            catch
            {
                // 启动画面已经被移除时不再二次处理。
            }
        }
        finally
        {
            _starting = false;
        }
    }

    private void NoteStartup(string phase)
    {
        if (_startupWatch is not null)
            FrameProbe.Note($"启动 · {phase} {_startupWatch.ElapsedMilliseconds} ms");
    }

    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        LogError("XamlUnhandled", e.Exception);
        e.Handled = true;

        if (MainWindow is not null)
            _ = ShowFatalAsync(MainWindow, "出现未处理的错误", e.Message);
    }

    private static async Task ShowFatalAsync(Window window, string title, string message)
    {
        try
        {
            if (window.Content is not FrameworkElement root || root.XamlRoot is null)
                return;

            var dialog = new ContentDialog
            {
                Title = title,
                Content = string.IsNullOrWhiteSpace(message) ? "请重新启动应用后重试。" : message,
                CloseButtonText = "关闭",
                XamlRoot = root.XamlRoot
            };

            await dialog.ShowAsync();
        }
        catch
        {
            // 连对话框都弹不出来时保持静默，至少不要二次崩溃。
        }
    }

    /// <summary>启动期异常落盘：%LOCALAPPDATA%\Ebbinghaus\startup-error.log，便于无控制台时定位。</summary>
    internal static void LogError(string stage, Exception? ex)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ebbinghaus");
            Directory.CreateDirectory(dir);
            var line = $"[{DateTimeOffset.Now:O}] {stage}: {ex}{Environment.NewLine}{Environment.NewLine}";
            File.AppendAllText(Path.Combine(dir, "startup-error.log"), line);
        }
        catch
        {
            // 记录失败不影响主流程。
        }
    }
}
