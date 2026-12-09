using Ebbinghaus.Domain.Content;

namespace Ebbinghaus.Domain.Tests;

/// <summary>标签在 ",a,b," 存储形态与用户输入之间的转换契约。</summary>
public sealed class TagSetTests
{
    [Fact]
    public void Format_普通标签_前后各补一个逗号()
    {
        // 存入数据库的形态必须首尾都带逗号，才方便 LIKE ',tag,' 精确匹配
        Assert.Equal(",a,b,", TagSet.Format(new[] { "a", "b" }));
    }

    [Fact]
    public void Format_null与空集合_返回空串()
    {
        Assert.Equal(string.Empty, TagSet.Format(null));
        Assert.Equal(string.Empty, TagSet.Format(Array.Empty<string>()));
    }

    [Fact]
    public void Format_去空白去重且忽略大小写()
    {
        // " a " 去空白后与前面重复、"B"/"b" 大小写重复，最终只留两个
        Assert.Equal(",a,B,", TagSet.Format(new[] { " a ", "B", "b", "   " }));
    }

    [Fact]
    public void Parse_存储形态_还原成标签列表()
    {
        Assert.Equal(new[] { "a", "b" }, TagSet.Parse(",a,b,"));
    }

    [Fact]
    public void Parse_null与纯空白_返回空列表()
    {
        Assert.Empty(TagSet.Parse(null));
        Assert.Empty(TagSet.Parse(string.Empty));
        Assert.Empty(TagSet.Parse(" , , "));
    }

    [Fact]
    public void Parse_重复标签_保留首次出现并忽略大小写()
    {
        // 去重保留第一次出现的写法，避免展示层标签大小写随机跳变
        Assert.Equal(new[] { "英语", "english" }, TagSet.Parse("英语,english,English"));
    }

    [Fact]
    public void Parse_带空白的标签_逐个去空白()
    {
        Assert.Equal(new[] { "英语", "四级" }, TagSet.Parse(" 英语 , 四级 "));
    }

    [Fact]
    public void FromUserInput_中文逗号与空格混合_拆成多个标签()
    {
        Assert.Equal(",英语,四级,单词,", TagSet.FromUserInput("英语，四级 单词"));
        // 英文逗号 + 连续空格同样可以拆开
        Assert.Equal(",英语,四级,单词,", TagSet.FromUserInput("英语,四级  单词"));
    }

    [Fact]
    public void FromUserInput_null与纯空白_返回空串()
    {
        Assert.Equal(string.Empty, TagSet.FromUserInput(null));
        Assert.Equal(string.Empty, TagSet.FromUserInput("   "));
    }
}