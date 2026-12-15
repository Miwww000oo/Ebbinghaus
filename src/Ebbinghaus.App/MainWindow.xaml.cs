using System;
using System.Linq;
using System.Threading.Tasks;
using Ebbinghaus.App.Controls;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.App.Splash;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace Ebbinghaus.App;

/// <summary>
/// 轻量主窗口：首帧只创建启动画面。主界面（<see cref="MainShell"/>）在启动画面上屏之后才构建，
/// 再以近乎透明的不透明度挂到启动画面后方完成真实绘制，最后恢复不透明并淡出启动画面。
/// </summary>
public sealed partial class MainWindow : Window
{
    private MainShell? _shell;

    public MainWindow(SplashConfig config)
    {
        InitializeComponent();
        SplashContent.ShowInitial(config);

        try
        {
            var iconPath = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
            if (System.IO.File.Exists(iconPath))
                AppWindow.SetIcon(iconPath);

            MaterialHelper.ApplyTitleBar(this, false);
            MaterialHelper.Apply(this);

            var size = PerfSwitches.WindowSize ?? (1320, 880);
            AppWindow.Resize(new SizeInt32(size.Width, size.Height));

            if (PerfSwitches.MoveToLargestScreen)
            {
                var largest = DisplayArea.FindAll()
                    .OrderByDescending(area => (long)area.WorkArea.Width * area.WorkArea.Height)
                    .FirstOrDefault();

                if (largest is not null)
                    AppWindow.Move(new PointInt32(largest.WorkArea.X + 40, largest.WorkArea.Y + 40));
            }
        }
        catch (Exception ex)
        {
            App.LogError("MainWindow.Configure", ex);
        }

        Closed += (_, _) => FrameProbe.Flush();
    }

    public SplashView Splash => SplashContent;

    public MainShell? Shell => _shell;

    /// <summary>主题切换使用的根元素；主界面挂载前是轻量窗口根。</summary>
    public FrameworkElement RootElement => (FrameworkElement?)_shell ?? Root;

    /// <summary>把主界面插到启动画面后方，并用 1% 不透明度强制合成器实际绘制它。</summary>
    public void AttachShell(MainShell shell)
    {
        if (_shell is not null)
            return;

        _shell = shell;
        shell.Opacity = 0.01;
        Root.Children.Insert(0, shell);

        try
        {
            SetTitleBar(shell.TitleBarDragStrip);
        }
        catch (Exception ex)
        {
            App.LogError("MainWindow.SetTitleBar", ex);
        }
    }

    public void RevealShell()
    {
        if (_shell is not null)
            _shell.Opacity = 1;
    }

    public void RemoveSplash()
    {
        if (Root.Children.Contains(SplashContent))
            Root.Children.Remove(SplashContent);
    }

    public Task<bool> InitializeAsync()
        => _shell?.InitializeAsync(SplashContent) ?? Task.FromResult(false);

    public Task WaitForShellReadyAsync()
        => _shell?.WaitForShellReadyAsync() ?? Task.CompletedTask;

    /// <summary>统一把主题应用到主界面及全部缓存页；主界面未挂载前先作用到轻量根。</summary>
    public void ApplyTheme(ElementTheme theme)
    {
        if (_shell is not null)
            _shell.ApplyTheme(theme);
        else
            Root.RequestedTheme = theme;
    }

    public void NavigateToTag(string tag) => _shell?.NavigateToTag(tag);

    public void ShowEditor(Guid? cardId) => _shell?.ShowEditor(cardId);

    public void CloseEditor() => _shell?.CloseEditor();
}
