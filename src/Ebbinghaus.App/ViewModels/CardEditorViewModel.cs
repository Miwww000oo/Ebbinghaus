using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ebbinghaus.Application.Models;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.App.ViewModels.Items;
using Ebbinghaus.Domain.Content;

namespace Ebbinghaus.App.ViewModels;

public sealed partial class CardEditorViewModel : ViewModelBase
{
    /// <summary>保存成功后通知页面返回上一页。</summary>
    public event EventHandler? Saved;

    public ObservableCollection<KindOption> KindOptions { get; } = new()
    {
        new KindOption(MemoryContentKind.Text, "文本", "一段概念、一句话、一条笔记"),
        new KindOption(MemoryContentKind.Word, "单词", "外语单词与释义、音标"),
        new KindOption(MemoryContentKind.QuestionAnswer, "问答", "问题与答案、面试题、公式"),
        new KindOption(MemoryContentKind.Image, "图片", "以图片为主的记忆内容"),
        new KindOption(MemoryContentKind.Mixed, "混合", "文字 + 图片 + 备注")
    };

    [ObservableProperty]
    private bool canResetSchedule;

    [ObservableProperty]
    private bool isEditing;

    [ObservableProperty]
    private string imageFullPath = string.Empty;

    [ObservableProperty]
    private bool hasImage;

    [ObservableProperty]
    private string imageHint = "未选择图片";

    [ObservableProperty]
    private string kindHint = "一段概念、一句话、一条笔记";

    public Guid? ItemId { get; private set; }

    /// <summary>保留编辑前既有的卡组归属与自定义字段，避免当前编辑页保存时静默清空。</summary>
    private Guid? _deckId;
    private List<MemoryField> _fields = new();

    /// <summary>由页面在保存前从控件同步进来。</summary>
    public MemoryContentKind Kind { get; set; } = MemoryContentKind.Text;

    public string Front { get; set; } = string.Empty;

    public string Back { get; set; } = string.Empty;

    public string Notes { get; set; } = string.Empty;

    public string TagsText { get; set; } = string.Empty;

    /// <summary>附件的相对路径（库里存的值）。</summary>
    public string ImagePath { get; set; } = string.Empty;

    public async Task LoadAsync(Guid? id)
    {
        ClearError();
        ItemId = id;

        if (id is null)
        {
            _deckId = null;
            _fields = new List<MemoryField>();
            IsEditing = false;
            CanResetSchedule = false;
            return;
        }

        try
        {
            var detail = await AppServices.MemoryItems.GetAsync(id.Value);
            if (detail is null)
            {
                ReportMessage("这张卡片不存在，可能已经被删除了。");
                return;
            }

            _deckId = detail.DeckId;
            _fields = new List<MemoryField>(detail.Content.Fields);
            IsEditing = true;
            KindIndex = (int)detail.Content.Kind;
            Front = detail.Content.Front;
            Back = detail.Content.Back;
            Notes = detail.Content.Notes;
            TagsText = string.Join(", ", detail.Tags);
            ImagePath = detail.Content.ImagePath ?? string.Empty;

            var fullPath = string.IsNullOrWhiteSpace(ImagePath) ? string.Empty : AppServices.Files.ResolvePath(ImagePath);
            SetImage(fullPath);

            CanResetSchedule = true;
        }
        catch (Exception ex)
        {
            Report(ex, "读取卡片失败：");
        }
    }

    public int KindIndex
    {
        get => (int)Kind;
        set
        {
            Kind = (MemoryContentKind)Math.Clamp(value, 0, KindOptions.Count - 1);
            KindHint = KindOptions[(int)Kind].Hint;
        }
    }

    public void SetImage(string fullPath)
    {
        ImageFullPath = fullPath ?? string.Empty;
        HasImage = !string.IsNullOrWhiteSpace(ImageFullPath);
        ImageHint = HasImage ? "已选择 1 张图片" : "未选择图片";
    }

    public void ClearImage()
    {
        ImagePath = string.Empty;
        SetImage(string.Empty);
    }

    public async Task<bool> PickImageAsync()
    {
        try
        {
            var sourcePath = await PickerHelper.PickImageAsync();
            if (string.IsNullOrWhiteSpace(sourcePath))
                return false;

            var relativePath = await AppServices.MemoryItems.ImportImageAsync(sourcePath);
            ImagePath = relativePath;
            SetImage(AppServices.Files.ResolvePath(relativePath));
            return true;
        }
        catch (Exception ex)
        {
            Report(ex, "导入图片失败：");
            return false;
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(Front)
            && string.IsNullOrWhiteSpace(Back)
            && string.IsNullOrWhiteSpace(Notes)
            && string.IsNullOrWhiteSpace(ImagePath)
            && _fields.Count == 0)
        {
            ReportMessage("正面、背面、备注或图片至少填写一项，才能保存这张卡片。");
            return;
        }

        if (!BeginBusy())
            return;

        ClearError();
        try
        {
            var request = new SaveCardRequest
            {
                Kind = Kind,
                Front = Front.Trim(),
                Back = Back.Trim(),
                Notes = Notes?.Trim() ?? string.Empty,
                ImagePath = string.IsNullOrWhiteSpace(ImagePath) ? null : ImagePath,
                Fields = new List<MemoryField>(_fields),
                Tags = TextFormat.ParseTags(TagsText).ToList(),
                DeckId = _deckId
            };

            if (ItemId is { } id)
            {
                await AppServices.MemoryItems.UpdateAsync(id, request);
            }
            else
            {
                var created = await AppServices.MemoryItems.CreateAsync(request);
                ItemId = created.Id;
            }

            Saved?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            Report(ex, "保存卡片失败：");
        }
        finally
        {
            EndBusy();
        }
    }

    [RelayCommand]
    private async Task ResetScheduleAsync()
    {
        if (ItemId is not { } id)
            return;

        try
        {
            await AppServices.MemoryItems.ResetScheduleAsync(id);
        }
        catch (Exception ex)
        {
            Report(ex, "重置复习进度失败：");
        }
    }
}