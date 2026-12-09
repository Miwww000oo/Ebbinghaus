using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Ebbinghaus.Infrastructure.Data;

/// <summary>
/// DateTimeOffset 与 Unix 毫秒（INTEGER）互转。
/// SQLite 默认把 DateTimeOffset 存成 TEXT，但 EF Core 的 SQLite provider 拒绝在该类型上翻译 ORDER BY，
/// 到期队列、最近列表都要在 SQL 里排序，所以统一改成整数存储；语义仍是 UTC（README 约定）。
/// </summary>
public sealed class UnixMillisecondsDateTimeOffsetConverter : ValueConverter<DateTimeOffset, long>
{
    public UnixMillisecondsDateTimeOffsetConverter()
        : base(
            value => value.ToUnixTimeMilliseconds(),
            value => DateTimeOffset.FromUnixTimeMilliseconds(value))
    {
    }
}

/// <summary>可空时间字段用的同一套转换，null 保持 null。</summary>
public sealed class NullableUnixMillisecondsDateTimeOffsetConverter : ValueConverter<DateTimeOffset?, long?>
{
    public NullableUnixMillisecondsDateTimeOffsetConverter()
        : base(
            value => value!.Value.ToUnixTimeMilliseconds(),
            value => DateTimeOffset.FromUnixTimeMilliseconds(value!.Value))
    {
    }
}