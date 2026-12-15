namespace Ebbinghaus.App.Views;

/// <summary>
/// 常驻在主壳层视觉树中的主页面生命周期契约：
/// 页面隐藏时通过折叠可见性留在树上，避免脱离视觉树导致全部折射画刷拆毁重建，
/// 由主壳层在激活与失活时显式触发数据刷新、焦点恢复或事件订阅管理。
/// </summary>
internal interface IShellPage
{
    void OnPageActivated();

    void OnPageDeactivated();
}
