using System;
using System.Threading.Tasks;
using Ebbinghaus.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Ebbinghaus.App.Views;

/// <summary>今日复习：空 / 答题中 / 完成 三态，支持键盘 1-4 评分与空格显示答案。</summary>
public sealed partial class ReviewPage : Page
{
    private bool _loaded;

    public ReviewViewModel ViewModel { get; } = new();

    public ReviewPage()
    {
        InitializeComponent();
        DataContext = ViewModel;
        Loaded += OnPageLoaded;
    }

    private async void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        if (!_loaded)
        {
            _loaded = true;

            if (ViewModel.LoadCommand.CanExecute(null))
                await ViewModel.LoadCommand.ExecuteAsync(null);
        }

        // 页面根 Grid 拿到焦点后 KeyDown 才会生效。
        RootGrid.Focus(FocusState.Programmatic);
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

    private async Task RateAsync(string parameter)
    {
        if (!ViewModel.CanRate)
            return;

        await ViewModel.RateByParameterCommand.ExecuteAsync(parameter);
    }

    private void OnShowAnswer(object sender, RoutedEventArgs e) => ViewModel.ShowAnswerCommand.Execute(null);

    private async void OnReload(object sender, RoutedEventArgs e)
        => await ViewModel.LoadCommand.ExecuteAsync(null);

    private void OnCreateCard(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(CardEditorPage), null);

    private void OnOpenLibrary(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(LibraryPage), null);

    private void OnOpenStatistics(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(StatisticsPage), null);

    private void OnOpenDashboard(object sender, RoutedEventArgs e) => Frame?.Navigate(typeof(DashboardPage), null);
}