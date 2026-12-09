using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Windows.Storage;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Ebbinghaus.App.Helpers;

/// <summary>桌面应用的文件选择器：必须绑定窗口句柄（WinUI 3 要求 InitializeWithWindow）。</summary>
public static class PickerHelper
{
    private static readonly string[] ImageExtensions =
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".tif", ".tiff"
    };

    public static async Task<string?> PickImageAsync()
    {
        var picker = new FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.PicturesLibrary,
            ViewMode = PickerViewMode.Thumbnail
        };

        foreach (var extension in ImageExtensions)
            picker.FileTypeFilter.Add(extension);

        Initialize(picker);

        var file = await picker.PickSingleFileAsync();
        return file?.Path;
    }

    public static async Task<string?> PickSaveZipAsync(string suggestedFileName)
    {
        var picker = new FileSavePicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = suggestedFileName
        };

        picker.FileTypeChoices.Add("ZIP 压缩包", new List<string> { ".zip" });
        picker.DefaultFileExtension = ".zip";

        Initialize(picker);

        var file = await picker.PickSaveFileAsync();
        return file?.Path;
    }

    public static async Task<string?> PickOpenZipAsync()
    {
        var picker = new FileOpenPicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            ViewMode = PickerViewMode.List
        };

        picker.FileTypeFilter.Add(".zip");

        Initialize(picker);

        var file = await picker.PickSingleFileAsync();
        return file?.Path;
    }

    private static void Initialize(object picker)
    {
        try
        {
            var handle = App.MainWindowHandle;
            if (handle != IntPtr.Zero)
                InitializeWithWindow.Initialize(picker, handle);
        }
        catch
        {
            // 打包运行环境里句柄可能尚未就绪，此时退回默认选择器行为。
        }
    }
}