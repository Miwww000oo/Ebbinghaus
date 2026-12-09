namespace Ebbinghaus.Domain.Algorithms;

/// <summary>SM-2 变体的全部可调参数，集中在这里方便调参和写测试。</summary>
public sealed record ReviewSchedulerOptions
{
    public static ReviewSchedulerOptions Default { get; } = new();

    public double InitialEaseFactor { get; init; } = 2.5;
    public double MinEaseFactor { get; init; } = 1.30;
    public double MaxEaseFactor { get; init; } = 2.80;

    public double EasePenaltyAgain { get; init; } = 0.20;
    public double EasePenaltyHard { get; init; } = 0.15;
    public double EaseBonusEasy { get; init; } = 0.15;

    /// <summary>点「忘记」后重新出现的间隔（分钟级，保证同一轮能再见）。</summary>
    public TimeSpan RelearnInterval { get; init; } = TimeSpan.FromMinutes(10);

    public double FirstIntervalDays { get; init; } = 1.0;
    public double SecondIntervalDays { get; init; } = 3.0;
    public double EasyFirstIntervalDays { get; init; } = 2.0;
    public double EasySecondIntervalDays { get; init; } = 6.0;

    public double HardIntervalMultiplier { get; init; } = 1.20;
    public double EasyBonusMultiplier { get; init; } = 1.30;

    public double MaxIntervalDays { get; init; } = 365.0;
}