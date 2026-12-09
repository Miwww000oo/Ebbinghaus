namespace Ebbinghaus.Domain.Content;

/// <summary>卡片内容形态，与 MemoryItemType 一一对应但更贴近 UI 展示。</summary>
public enum MemoryContentKind
{
    Text = 0,
    Word = 1,
    QuestionAnswer = 2,
    Image = 3,
    Mixed = 4
}