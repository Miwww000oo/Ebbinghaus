using System;
using System.ComponentModel;
using System.Threading.Tasks;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Ebbinghaus.App.Views;

/// <summary>今日复习：空 / 答题中 / 完成 三态，支持键盘 1-4 评分与空格显示答案。</summary>
public sealed partial class ReviewPage : Page, IShellPage
{
    private bool _loaded;
    private bool _transitioning;
    private bool _awaitingCard;

    public ReviewViewModel ViewModel { get; } = new();

    public ReviewPage()
    {
        InitializeComponent();
        DataContext = ViewModel;
        ViewModel.CardPresented += OnCardPresented;
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        Loaded += OnPageLoaded;
        Unloaded += (_, _) => _loaded = false;
    }

    public void OnPageActivated()
    {
        if (IsLoaded)
            _ = ActivateAsync();
    }

    public void OnPageDeactivated() => _loaded = false;

    private void OnPageLoaded(object sender, RoutedEventArgs e) => _ = ActivateAsync();

    private async Task ActivateAsync()
    {
        if (!_loaded)
        {
            _loaded = true;

            if (ViewModel.LoadCommand.CanExecute(null))
                await ViewModel.LoadCommand.ExecuteAsync(null);
        }

        // 页面根 Grid 拿到焦点后 KeyDown 才会生效。
        DispatcherQueue.TryEnqueue(() => RootGrid.Focus(FocusState.Programmatic));
    }

    private void OnCardPresented(object? sender, EventArgs e)
    {
        _awaitingCard = false;
        Motion.EnterFromRight(ReviewCard);
    }

    /// <summary>卡片与答案的进出场都跟着 ViewModel 的状态走，键盘和按钮走同一套动效。</summary>
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ReviewViewModel.IsAnswerVisible):
                if (ViewModel.IsAnswerVisible)
                {
                    Motion.Enter(AnswerBlock, 14, 300);
                    Motion.Enter(RatingBar, 22, 340, 60);
                }

                break;
            case nameof(ReviewViewModel.IsCompleted):
                if (ViewModel.IsCompleted)
                    Motion.Pop(CompletedPanel);

                break;
            case nameof(ReviewViewModel.IsEmpty):
                if (ViewModel.IsEmpty)
                    Motion.Pop(EmptyCard);

                break;
        }
    }

    private async void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (!ViewModel.IsReviewing)
            return;

        switch (e.Key)
        {
            case VirtualKey.Number1:
            case VirtualKey.NumberPad1:
                e.Handled = true;
                await RateAsync("0");
                break;
            case VirtualKey.Number2:
            case VirtualKey.NumberPad2:
                e.Handled = true;
                await RateAsync("1");
                break;
            case VirtualKey.Number3:
            case VirtualKey.NumberPad3:
                e.Handled = true;
                await RateAsync("2");
                break;
            case VirtualKey.Number4:
            case VirtualKey.NumberPad4:
                e.Handled = true;
                await RateAsync("3");
                break;
            case VirtualKey.Space:
            case VirtualKey.Enter:
                e.Handled = true;
                if (!ViewModel.IsAnswerVisible)
                    ViewModel.ShowAnswerCommand.Execute(null);

                break;
        }
    }

    private async void OnRateClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string parameter)
            await RateAsync(parameter);
    }

    /// <summary>先让卡片退场，再提交评分：新卡片进场时不会和旧卡片叠在一起。</summary>
    private async Task RateAsync(string parameter)
    {
        if (_transitioning || !ViewModel.CanRate)
            return;

        _transitioning = true;
        _awaitingCard = true;

        try
        {
            var exit = Motion.ExitLeftAsync(ReviewCard);
            _ = Motion.ExitAsync(RatingBar, 0, 18, 140);
            await exit;

            await ViewModel.RateByParameterCommand.ExecuteAsync(parameter);
        }
        finally
        {
            _transitioning = false;
        }

        // 提交失败时卡片还停在原地，没有新卡片进来：把卡片放回来。
        if (_awaitingCard && ViewModel.IsReviewing)
            Motion.EnterFromRight(ReviewCard);
    }

    private void OnShowAnswer(object sender, RoutedEventArgs e) => ViewModel.ShowAnswerCommand.Execute(null);

    private async void OnReload(object sender, RoutedEventArgs e)
        => await ViewModel.LoadCommand.ExecuteAsync(null);

    private void OnCreateCard(object sender, RoutedEventArgs e) => App.MainWindow?.ShowEditor(null);

    private void OnOpenLibrary(object sender, RoutedEventArgs e) => App.MainWindow?.NavigateToTag("library");

    private void OnOpenStatistics(object sender, RoutedEventArgs e) => App.MainWindow?.NavigateToTag("statistics");

    private void OnOpenDashboard(object sender, RoutedEventArgs e) => App.MainWindow?.NavigateToTag("home");
}
