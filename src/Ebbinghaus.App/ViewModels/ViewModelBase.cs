using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Ebbinghaus.App.ViewModels;

/// <summary>
/// 页面 ViewModel 公共部分：忙碌状态 + 就地显示的错误信息（InfoBar 绑定，不向 UI 线程抛异常）。
/// </summary>
public abstract partial class ViewModelBase : ObservableObject
{
    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private bool isErrorOpen;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    public bool IsNotBusy => !IsBusy;

    partial void OnIsBusyChanged(bool value) => OnPropertyChanged(nameof(IsNotBusy));

    protected bool BeginBusy()
    {
        if (IsBusy)
            return false;

        IsBusy = true;
        return true;
    }

    protected void EndBusy() => IsBusy = false;

    protected void Report(Exception exception, string prefix)
    {
        var message = exception is null ? string.Empty : exception.Message;
        ErrorMessage = string.IsNullOrWhiteSpace(message) ? prefix.TrimEnd('：', ':') : prefix + message;
        IsErrorOpen = true;
    }

    protected void ReportMessage(string message)
    {
        ErrorMessage = message;
        IsErrorOpen = true;
    }

    protected void ClearError() => IsErrorOpen = false;
}