namespace Ebbinghaus.Domain.Entities;

/// <summary>键值型设置，避免每加一个选项就改表结构。</summary>
public sealed class SettingEntry
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}