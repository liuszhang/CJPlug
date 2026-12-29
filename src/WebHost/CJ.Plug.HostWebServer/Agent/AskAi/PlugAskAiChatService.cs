using CJ.Plug.AI.Services;
using CJ.Plug.HostWebServer.Agent.Config;
using CJ.Plug.HostWebServer.Agent.Scenarios;
using CJCore.Agent.Abstractions;

namespace CJ.Plug.HostWebServer.Agent.AskAi;

/// <summary>
/// <see cref="IPlugAgentChatService"/> 宿主侧适配器：把智能命令 / AI 对话接到 <c>ask-ai-agent</c> 的执行链。
/// <para>
/// 2026-12-29《CJPlug 智能命令接入 Agent 工具链方案》D1=A / D2=C / D3=C / D4=A / D6=A：
/// 用 <see cref="PlugScenarioAgentRegistry"/> 解析专属 Agent，沿用 <c>PlugAgentConfigChatRunner</c> 的
/// <c>system_admin</c> 操作者口径；只输出「工具名 + 成功/失败 + 耗时」摘要，不暴露入参/出参 JSON。
/// </para>
/// </summary>
public sealed class PlugAskAiChatService : IPlugAgentChatService
{
    private const string Operator = "system_admin";

    private readonly PlugScenarioAgentRegistry _registry;
    private readonly IPlugAgentProfileStore _profiles;
    private readonly ILogger<PlugAskAiChatService> _logger;

    public PlugAskAiChatService(
        PlugScenarioAgentRegistry registry,
        IPlugAgentProfileStore profiles,
        ILogger<PlugAskAiChatService> logger)
    {
        _registry = registry;
        _profiles = profiles;
        _logger = logger;
    }

    public string AgentKey => "ask-ai-agent";

    public string? EffectiveModelName
    {
        get
        {
            var model = _profiles.GetProfile(AgentKey)?.Model;
            return string.IsNullOrWhiteSpace(model) ? null : model.Trim();
        }
    }

    public async Task<PlugAgentChatResult> SendAsync(string question, CancellationToken ct = default)
    {
        var profile = _profiles.GetProfile(AgentKey);
        if (profile is not null && profile.Status != PlugAgentStatuses.Active)
        {
            return PlugAgentChatResult.Fail(
                "智能命令 Agent 已停用，请到「Agent 配置中心」重新启用。",
                PlugAgentChatErrorKinds.AgentDisabled);
        }

        var agent = _registry.Resolve(AgentKey);
        if (agent is null)
        {
            return PlugAgentChatResult.Fail(
                "智能命令 Agent 尚未注册，请联系管理员检查配置。",
                PlugAgentChatErrorKinds.AgentDisabled);
        }

        try
        {
            var response = await agent.RunAsync(question, Operator, ct);
            var summaries = BuildToolSummaries(response);
            // AgentResponse.Ok 的 Message 固定是 "Success"；真正的模型正文在 AgentResultDTO.Text
            // （与 PlugAgentConfigChatRunner.RunAsync 同口径），失败/PendingApproval 才用 Message。
            var dto = response.Data as AgentResultDTO;
            var text = response.Success && !string.IsNullOrWhiteSpace(dto?.Text)
                ? dto.Text
                : (response.Message ?? string.Empty);
            var kind = Classify(response.Success, text);
            return new PlugAgentChatResult(
                response.Success,
                text,
                summaries,
                response.RequiresApproval,
                response.ApprovalId?.ToString(),
                response.ElapsedMs,
                kind);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("未配置默认模型"))
        {
            return PlugAgentChatResult.Fail(
                "平台尚未配置默认模型：请先到「LLM 配置」中设置默认模型与 API 地址，再回来执行。",
                PlugAgentChatErrorKinds.NoDefaultModel);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return PlugAgentChatResult.Fail("已取消本次请求。", PlugAgentChatErrorKinds.ExecutionFailed);
        }
        catch (Exception ex)
        {
            // 原始异常只落日志；气泡里按 ErrorKind 给人话提示，不把异常原文抛给用户（D6=A）。
            _logger.LogError(ex, "[AskAI] 智能命令 Agent 执行失败 AgentKey={AgentKey}", AgentKey);
            return PlugAgentChatResult.Fail(
                "执行失败，请稍后重试；若持续失败请查看系统日志。",
                PlugAgentChatErrorKinds.ExecutionFailed);
        }
    }

    /// <summary>
    /// 只取工具名、成功/失败与耗时（D4=A、D6=A）；优先从 <see cref="AgentResultDTO.ToolCalls"/> 逐条取，
    /// 无快照时回落到 <see cref="AgentResponse.ToolNames"/>。
    /// </summary>
    private static IReadOnlyList<string> BuildToolSummaries(AgentResponse response)
    {
        if (response.Data is AgentResultDTO dto && dto.ToolCalls.Count > 0)
        {
            return dto.ToolCalls
                .Where(t => !string.IsNullOrWhiteSpace(t.Name))
                .Select(t => $"{t.Name}（{(t.IsSuccess ? "成功" : "失败")}，{t.Duration.TotalMilliseconds:0} ms）")
                .ToList();
        }

        return (response.ToolNames ?? [])
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(n => $"{n}（{(response.Success ? "成功" : "失败")}，{response.ElapsedMs} ms）")
            .ToList();
    }

    private static string? Classify(bool success, string? message)
    {
        if (success) return null;

        var text = message ?? string.Empty;
        if (text.Contains("未配置默认模型", StringComparison.Ordinal))
            return PlugAgentChatErrorKinds.NoDefaultModel;
        if (text.Contains("已停用", StringComparison.Ordinal) || text.Contains("未注册场景 Agent", StringComparison.Ordinal))
            return PlugAgentChatErrorKinds.AgentDisabled;
        if (text.Contains("确认闸门拒绝", StringComparison.Ordinal)
            || text.Contains("审批被拒", StringComparison.Ordinal)
            || text.Contains("超时", StringComparison.Ordinal))
            return PlugAgentChatErrorKinds.ApprovalRejected;
        if (text.Contains("没有可用工具", StringComparison.Ordinal) || text.Contains("无可用工具", StringComparison.Ordinal))
            return PlugAgentChatErrorKinds.NoAvailableTools;

        return PlugAgentChatErrorKinds.ExecutionFailed;
    }
}
