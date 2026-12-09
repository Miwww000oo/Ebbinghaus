using Ebbinghaus.Domain.Content;

namespace Ebbinghaus.Domain.Tests;

/// <summary>MemoryContent 的序列化边界、标题生成与空判定。</summary>
public sealed class MemoryContentTests
{
    [Fact]
    public void Serialize_中文备注字段与图片_往返后内容一致()
    {
        var original = new MemoryContent
        {
            Kind = MemoryContentKind.Word,
            Front = "apple",
            Back = "苹果",
            Notes = "每天一个，保持健康。",
            ImagePath = "images/apple.png",
            Fields = new List<MemoryField>
            {
                new("音标", "/aepl/"),
                new("例句", "An apple a day keeps the doctor away.")
            }
        };

        var json = MemoryContentCodec.Serialize(original);
        var round = MemoryContentCodec.Deserialize(json);

        // 中文不应被转义成 \uXXXX，否则库里会存一堆不可读内容
        Assert.Contains("苹果", json);
        Assert.Equal(MemoryContentKind.Word, round.Kind);
        Assert.Equal("apple", round.Front);
        Assert.Equal("苹果", round.Back);
        Assert.Equal("每天一个，保持健康。", round.Notes);
        Assert.Equal("images/apple.png", round.ImagePath);
        Assert.Equal(2, round.Fields.Count);
        Assert.Equal(new MemoryField("音标", "/aepl/"), round.Fields[0]);
        Assert.Equal(new MemoryField("例句", "An apple a day keeps the doctor away."), round.Fields[1]);
        Assert.False(round.IsEmpty);
    }

    [Fact]
    public void Deserialize_无效JSON_降级为文本并把原文放进背面()
    {
        const string broken = "{ 这不是 JSON";

        var content = MemoryContentCodec.Deserialize(broken);

        // 坏数据不能让整页崩掉：降级成纯文本卡，原文保留在背面
        Assert.Equal(MemoryContentKind.Text, content.Kind);
        Assert.Equal(broken, content.Back);
        Assert.Equal(string.Empty, content.Front);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Deserialize_空JSON_回落为空内容(string? json)
    {
        var content = MemoryContentCodec.Deserialize(json);

        Assert.True(content.IsEmpty);
        Assert.Equal(MemoryContentKind.Text, content.Kind);
        Assert.Equal(string.Empty, content.Front);
        Assert.Equal(string.Empty, content.Back);
        Assert.Empty(content.Fields);
    }

    [Fact]
    public void BuildTitle_正面有内容_优先使用正面()
    {
        var content = new MemoryContent { Front = "apple", Back = "苹果" };
        Assert.Equal("apple", content.BuildTitle());
    }

    [Fact]
    public void BuildTitle_正面只有空白_退回背面()
    {
        var content = new MemoryContent { Front = "   ", Back = "苹果" };
        Assert.Equal("苹果", content.BuildTitle());
    }

    [Fact]
    public void BuildTitle_超长内容_按上限截断并追加省略号()
    {
        var front = new string('长', 100);

        var title = new MemoryContent { Front = front }.BuildTitle();

        Assert.Equal(61, title.Length);
        Assert.EndsWith("…", title);
        Assert.Equal(front[..60], title[..60]);
    }

    [Fact]
    public void BuildTitle_自定义上限_生效()
    {
        var title = new MemoryContent { Front = "abcdef" }.BuildTitle(3);
        Assert.Equal("abc…", title);
    }

    [Fact]
    public void BuildTitle_正背面都为空_返回未命名卡片()
    {
        var content = new MemoryContent { Front = "", Back = "  ", Notes = "只有备注" };
        Assert.Equal("未命名卡片", content.BuildTitle());
    }

    [Fact]
    public void BuildTitle_含换行_压成单行()
    {
        var title = new MemoryContent { Front = "第一行\r\n第二行" }.BuildTitle();
        Assert.Equal("第一行  第二行", title);
    }

    [Fact]
    public void IsEmpty_各种填法判定正确()
    {
        Assert.True(new MemoryContent().IsEmpty);
        Assert.True(new MemoryContent { Front = "   ", Notes = "\n" }.IsEmpty);
        Assert.False(new MemoryContent { Front = "a" }.IsEmpty);
        Assert.False(new MemoryContent { Back = "b" }.IsEmpty);
        Assert.False(new MemoryContent { Notes = "c" }.IsEmpty);
        Assert.False(new MemoryContent { ImagePath = "img/a.png" }.IsEmpty);
        Assert.False(new MemoryContent { Fields = { new MemoryField("k", "v") } }.IsEmpty);
    }
}