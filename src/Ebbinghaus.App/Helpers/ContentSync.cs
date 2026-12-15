using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Ebbinghaus.App.Helpers;

/// <summary>
/// 「数据没变就不重排」的比对工具。
///
/// 页面实例被缓存复用之后，每次进入都会重新查一次库。查回来的内容和屏幕上已经有的完全一样时，
/// 就不要再 Clear + 逐条 Add —— 那会让 ItemsControl 与折线图把整棵子树重建一遍
/// （列表每行 5 块玻璃 ≈ 5 条着色器管线，是切页卡顿的主要来源）。
/// </summary>
internal static class ContentSync
{
    /// <summary>两个序列是否等长、且逐项满足 <paramref name="same"/>。</summary>
    public static bool SameSequence<T>(IReadOnlyList<T> current, IReadOnlyList<T> incoming, Func<T, T, bool> same)
    {
        if (current.Count != incoming.Count)
            return false;

        for (var index = 0; index < current.Count; index++)
        {
            if (!same(current[index], incoming[index]))
                return false;
        }

        return true;
    }

    /// <summary>仅在序列确实发生变化时才清空并重填目标集合，返回是否执行了替换。</summary>
    public static bool ReplaceIfChanged<T>(
        ObservableCollection<T> target,
        IReadOnlyList<T> incoming,
        Func<T, T, bool> same)
    {
        if (SameSequence(target, incoming, same))
            return false;

        target.Clear();
        foreach (var item in incoming)
            target.Add(item);

        return true;
    }
}
