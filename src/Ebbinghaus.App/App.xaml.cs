using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Ebbinghaus.App;

public partial class App : Microsoft.UI.Xaml.Application
{
    private Window? _window;

    public App()
    {
        InitializeComponent();

        UnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogError("AppDomain", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => LogError("UnobservedTask", e.Exception);
    }

    /// <summary>当前主窗口，供文件选择器取窗口句柄、主题切换取根元素。</summary>
    public static Window? MainWindow { get; private set; }

    public static FrameworkElement? RootElement => MainWindow?.Content as FrameworkElement;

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
            var window = new MainWindow();
            MainWindow = window;
            _window = window;

            // 先显示窗口（带加载遮罩），再异步初始化数据服务，避免启动期白屏。
            window.Activate();
            _ = StartAsync(window);
        }
        catch (Exception ex)
        {
            LogError("OnLaunched", ex);
            throw;
        }
    }
    private static async Task StartAsync(MainWindow window)
    {
        try
        {
            await window.InitializeAsync();
        }
        catch (Exception ex)
        {
            LogError("StartAsync", ex);
            await ShowFatalAsync(window, "应用初始化失败", ex.Message);
        }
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