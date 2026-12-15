using System;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Ebbinghaus.App.Views;

/// <summary>新建 / 编辑卡片：类型、正反面、备注、标签、配图与复习进度重置。</summary>
public sealed partial class CardEditorPage : Page
{
    public CardEditorViewModel ViewModel { get; } = new();

    public CardEditorPage()
    {
        InitializeComponent();
        DataContext = ViewModel;
        ViewModel.Saved += OnSaved;
    }

    /// <summary>
    /// 载入要编辑的卡片（null = 新建）。由 MainWindow.ShowEditor 调用 ——
    /// 页面是手动换进 Content 的，不走 Frame.Navigate，OnNavigatedTo 不会触发。
    /// </summary>
    public async void LoadAsync(Guid? id)
    {
        await ViewModel.LoadAsync(id);

        // Front/Back/Notes/TagsText/KindIndex 是普通属性（不发通知），重置 DataContext 让 Binding 重新取值。
        DataContext = null;
        DataContext = ViewModel;
    }

    private void OnSaved(object? sender, EventArgs e) => App.MainWindow?.CloseEditor();

    private void OnKindChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ComboBox combo && combo.SelectedIndex >= 0)
            ViewModel.KindIndex = combo.SelectedIndex;
    }

    /// <summary>保存前把控件上的文本同步回 ViewModel，避免绑定尚未失焦写回。</summary>
    private void SyncInputs()
    {
        ViewModel.Front = FrontBox.Text ?? string.Empty;
        ViewModel.Back = BackBox.Text ?? string.Empty;
        ViewModel.Notes = NotesBox.Text ?? string.Empty;
        ViewModel.TagsText = TagsBox.Text ?? string.Empty;
    }

    private async void OnSave(object sender, RoutedEventArgs e)
    {
        SyncInputs();

        if (ViewModel.SaveCommand.CanExecute(null))
            await ViewModel.SaveCommand.ExecuteAsync(null);
    }

    private async void OnResetSchedule(object sender, RoutedEventArgs e)
    {
        if (ViewModel.ResetScheduleCommand.CanExecute(null))
            await ViewModel.ResetScheduleCommand.ExecuteAsync(null);
    }

    private async void OnPickImage(object sender, RoutedEventArgs e)
        => await ViewModel.PickImageAsync();

    private void OnClearImage(object sender, RoutedEventArgs e) => ViewModel.ClearImage();

    private void OnBack(object sender, RoutedEventArgs e) => App.MainWindow?.CloseEditor();
}
