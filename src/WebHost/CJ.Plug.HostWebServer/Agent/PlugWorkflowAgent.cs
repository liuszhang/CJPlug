using CJCore.Agent.Abstractions;
using CJCore.AgentTool.MCPTools;
using CJ.Plug.HostWebServer.Agent.Config;
using CJ.Plug.HostWebServer.Agent.Scenarios;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CJ.Plug.HostWebServer.Agent;

/// <summary>
/// CJPlug 的 <b>工作流 Agent</b>（P8.3.4，Phase 1 迁入配置中心）—— 第一个消费 <see cref="IToolRegistry"/> 的场景 Agent。
/// 多轮循环、工具裁剪、危险工具中断与同步确认全在 <see cref="LLMAgentBase{TConfig}"/> 与
/// <see cref="PlugScenarioAgentBase"/>；配置（提示词/模型/轮次）来自 <see cref="IPlugAgentProfileStore"/> 单一真相。
/// </summary>
public sealed class PlugWorkflowAgent : PlugScenarioAgentBase
{
    public PlugWorkflowAgent(
        IPlugAgentProfileStore store,
        IToolRegistry toolRegistry,
        IServiceScopeFactory scopeFactory,
        IAgentToolConfigProvider toolConfig,
        IConfirmationGateway confirmation,
        IPendingApprovalStore pendingStore,
        ILogger<PlugWorkflowAgent> logger)
        : base("plug-workflow-agent", store, toolRegistry, scopeFactory, toolConfig, confirmation, pendingStore, logger)
    {
    }

    /// <summary>兼容原调试页调用（操作者记为 system_admin）。</summary>
    public Task<AgentResponse> RunAsync(string question, CancellationToken ct = default)
        => base.RunAsync(question, "system_admin", ct);
}
