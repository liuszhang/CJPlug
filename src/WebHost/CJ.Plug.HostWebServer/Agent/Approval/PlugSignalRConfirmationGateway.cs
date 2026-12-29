using CJCore.Agent.Abstractions;
using CJCore.AgentTool.MCPTools;

namespace CJ.Plug.HostWebServer.Agent.Approval;

/// <summary>
/// D3=B 同步确认闸门（<see cref="IConfirmationGateway"/>）：
/// 危险工具触发 → 向在线管理端推实时确认 → 同意返回 true / 拒绝、超时或无在线端返回 false。
/// <para>直通道 <c>true</c> 会立即执行；LLM 编排路径 <c>true</c> 仍入 PendingApproval，
/// 由 <see cref="PlugPendingApprovalStore"/> 落库后精确续跑该条调用（见方案 §6）。</para>
/// </summary>
public sealed class PlugSignalRConfirmationGateway : IConfirmationGateway
{
    private readonly PlugApprovalPromptService _prompts;
    private readonly ILogger<PlugSignalRConfirmationGateway> _logger;

    public PlugSignalRConfirmationGateway(
        PlugApprovalPromptService prompts, ILogger<PlugSignalRConfirmationGateway> logger)
    {
        _prompts = prompts;
        _logger = logger;
    }

    public async Task<bool> ConfirmAsync(
        string toolName, string arguments, UserContext? context, int timeoutSeconds = 30)
    {
        var userId = context?.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            _logger.LogWarning("[PlugApproval] 危险工具 {Tool} 缺少操作者身份，直接拒绝", toolName);
            return false;
        }
        try
        {
            var approved = await _prompts.RequestAsync(toolName, arguments, userId, timeoutSeconds);
            _logger.LogInformation("[PlugApproval] 危险工具 {Tool} 操作者={User} 裁决={Approved}",
                toolName, userId, approved ? "同意" : "拒绝/超时");
            return approved;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[PlugApproval] 确认闸门异常，按 fail-closed 拒绝 {Tool}", toolName);
            return false;
        }
    }
}
