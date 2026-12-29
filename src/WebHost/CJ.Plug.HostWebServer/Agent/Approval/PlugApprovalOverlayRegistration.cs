using CJCore.Framework.Abstractions;

namespace CJ.Plug.HostWebServer.Agent.Approval;

/// <summary>
/// 全局壳覆盖层注册（2026-12-29《CJPlug 智能命令接入 Agent 工具链方案》D5=A）：
/// 把 &lt;PlugApprovalPrompt /&gt; 提升到 <c>FrameworkLayout</c> 的全局槽，全站只渲染一份，
/// 任意页面触发危险工具都可审批；组件在无待审批请求时零渲染。
/// </summary>
public sealed class PlugApprovalOverlayRegistration : IAppShellOverlay
{
    public Type ComponentType => typeof(CJ.Plug.HostWebServer.Pages.PlugApprovalPrompt);
}
