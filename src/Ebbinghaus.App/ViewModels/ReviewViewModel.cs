using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Ebbinghaus.App.Helpers;
using Ebbinghaus.Application.Models;
using Ebbinghaus.Domain.Algorithms;

namespace Ebbinghaus.App.ViewModels;

public sealed partial class ReviewViewModel : ViewModelBase
{
    private readonly List<ReviewCard> _queue = new();
    private readonly Stopwatch _stopwatch = new();
    private int _index;
    private int _completed;
    private long _totalElapsedMs;

    [ObservableProperty]
    private bool isEmpty = true;

    [ObservableProperty]
    private bool isReviewing;

    [ObservableProperty]
    private bool isCompleted;

    [ObservableProperty]
    private bool isAnswerVisible;

    [ObservableProperty]
    private string positionText = string.Empty;

    [ObservableProperty]
    private double progressValue;

    [ObservableProperty]
    private double progressMaximum = 1;

    [ObservableProperty]
    private string frontText = string.Empty;

    [ObservableProperty]
    private string backText = string.Empty;

    [ObservableProperty]
    private string notesText = string.Empty;

    [ObservableProperty]
    private bool hasNotes;

    [ObservableProperty]
    private string tagsText = string.Empty;

    [ObservableProperty]
    private bool hasTags;

    [ObservableProperty]
    private string statusText = string.Empty;

    [ObservableProperty]
    private string imageFullPath = string.Empty;

    [ObservableProperty]
    private bool hasImage;

    [ObservableProperty]
    private string againInterval = "—";

    [ObservableProperty]
    private string hardInterval = "—";

    [ObservableProperty]
    private string goodInterval = "—";

    [ObservableProperty]
    private string easyInterval = "—";

    [ObservableProperty]
    private string completedCountText = "0 张";

    [ObservableProperty]
    private string averageTimeText = "—";

    [ObservableProperty]
    private string completedHint = "今天的复习都完成了。";

    [ObservableProperty]
    private bool canRate;

    [RelayCommand]
    private async Task LoadAsync()
    {
        if (!BeginBusy())
            return;

        ClearError();
        try
        {
            _queue.Clear();
            _index = 0;
            _completed = 0;
            _totalElapsedMs = 0;

            var cards = await AppServices.Reviews.GetQueueAsync();
            _queue.AddRange(cards);

            if (_queue.Count == 0)
            {
                IsEmpty = true;
                IsReviewing = false;
                IsCompleted = false;
                ProgressValue = 0;
                ProgressMaximum = 1;
                return;
            }

            IsEmpty = false;
            IsCompleted = false;
            IsReviewing = true;
            await ShowCurrentAsync();
        }
        catch (Exception ex)
        {
            Report(ex, "加载复习队列失败：");
        }
        finally
        {
            EndBusy();
        }
    }

    [RelayCommand]
    private void ShowAnswer()
    {
        if (!IsReviewing)
            return;

        IsAnswerVisible = true;
        CanRate = true;
    }

    [RelayCommand]
    private Task RateByParameterAsync(string? parameter)
    {
        var rating = parameter switch
        {
            "0" => ReviewRating.Again,
            "1" => ReviewRating.Hard,
            "2" => ReviewRating.Good,
            "3" => ReviewRating.Easy,
            _ => ReviewRating.Good
        };

        return RateAsync(rating);
    }

    public async Task RateAsync(ReviewRating rating)
    {
        if (!IsReviewing || IsBusy || _index >= _queue.Count)
            return;

        var card = _queue[_index];
        _stopwatch.Stop();
        var elapsed = (int)Math.Clamp(_stopwatch.ElapsedMilliseconds, 0, int.MaxValue);

        IsBusy = true;
        try
        {
            await AppServices.Reviews.SubmitAsync(card.Id, rating, elapsed);
            SessionRatingTally.Record(rating);

            _completed++;
            _totalElapsedMs += elapsed;
            _index++;

            if (_index >= _queue.Count)
                ShowCompleted();
            else
                await ShowCurrentAsync();
        }
        catch (Exception ex)
        {
            Report(ex, "提交评分失败：");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ShowCurrentAsync()
    {
        var card = _queue[_index];

        FrontText = string.IsNullOrWhiteSpace(card.Front) ? "（这张卡片没有正面内容）" : card.Front;
        BackText = string.IsNullOrWhiteSpace(card.Back) ? "（这张卡片没有背面内容）" : card.Back;
        NotesText = card.Notes;
        HasNotes = !string.IsNullOrWhiteSpace(card.Notes);
        TagsText = TextFormat.FormatTags(card.Tags);
        HasTags = card.Tags.Count > 0;
        StatusText = card.IsNew ? "新卡" : "复习中";
        PositionText = $"第 {_index + 1} / {_queue.Count} 张";

        var fullPath = string.IsNullOrWhiteSpace(card.ImagePath) ? string.Empty : AppServices.Files.ResolvePath(card.ImagePath);
        ImageFullPath = fullPath;
        HasImage = !string.IsNullOrWhiteSpace(fullPath);

        IsAnswerVisible = false;
        CanRate = false;
        ProgressMaximum = _queue.Count;
        ProgressValue = _index + 1;

        await LoadForecastAsync(card.Id);

        _stopwatch.Restart();
    }

    private async Task LoadForecastAsync(Guid id)
    {
        AgainInterval = "—";
        HardInterval = "—";
        GoodInterval = "—";
        EasyInterval = "—";

        try
        {
            var forecasts = await AppServices.Reviews.GetForecastAsync(id);
            foreach (var forecast in forecasts)
            {
                var text = forecast.ToHumanText();
                switch (forecast.Rating)
                {
                    case ReviewRating.Again:
                        AgainInterval = text;
                        break;
                    case ReviewRating.Hard:
                        HardInterval = text;
                        break;
                    case ReviewRating.Good:
                        GoodInterval = text;
                        break;
                    case ReviewRating.Easy:
                        EasyInterval = text;
                        break;
                }
            }
        }
        catch
        {
            // 预测只是按钮上的提示文案，失败不影响复习主流程。
        }
    }

    private void ShowCompleted()
    {
        IsReviewing = false;
        IsAnswerVisible = false;
        IsCompleted = true;
        CanRate = false;

        CompletedCountText = $"{_completed} 张";
        var averageMs = _completed == 0 ? 0 : (double)_totalElapsedMs / _completed;
        AverageTimeText = TextFormat.FormatDuration(averageMs / 1000.0);
        CompletedHint = _completed == 0 ? "这次没有提交任何评分。" : "做得不错，让记忆按时生长。";
        ProgressValue = ProgressMaximum;
    }
}