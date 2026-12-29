namespace CJ.Plug.AI.Services;

/// <summary>
/// 「智能命令」抽屉的开关事件总线（Scoped，每个 Blazor 电路一份）。
/// <para>
/// 为什么需要它：框架硬约束 <c>IAppBarService.AddAppBarDrawer</c> 要求 MudDrawer 必须渲染在
/// MudLayout 直接子级（放 AppBar 内会被裁剪打不开），而入口按钮 RenderFragment 位于 MudAppBar 内，
/// 二者不是父子关系，不能直接传参。与 CJOntology <c>AgentDrawerHub</c> 同构。
/// </para>
/// <para>只广播开关状态，不承载消息——消息历史归 <c>AskAIDrawer</c> 实例，打开沿清空（新会话）。</para>
/// </summary>
public sealed class AskAIDrawerHub
{
    public bool IsOpen { get; private set; }

    public event Action? StateChanged;

    public void Open()
    {
        if (IsOpen) return;
        IsOpen = true;
        StateChanged?.Invoke();
    }

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        StateChanged?.Invoke();
    }

    public void Toggle()
    {
        if (IsOpen) Close();
        else Open();
    }
}
