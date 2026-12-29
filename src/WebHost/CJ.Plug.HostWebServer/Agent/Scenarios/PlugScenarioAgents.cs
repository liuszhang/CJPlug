using CJCore.Agent.Abstractions;
using CJCore.AgentTool.MCPTools;
using CJCore.LLM.Abstractions;
using CJ.Plug.HostWebServer.Agent.Config;
using Microsoft.Extensions.DependencyInjection;

namespace CJ.Plug.HostWebServer.Agent.Scenarios;

/// <summary>
/// 场景 Agent 薄基类：多轮循环、工具裁剪、危险工具中断全在 <see cref="LLMAgentBase{TConfig}"/>；
/// 本类只负责装 <see cref="AgentRequest"/>、带操作者身份、校验启停态。
/// </summary>
public abstract class PlugScenarioAgentBase : LLMAgentBase<DbPlugAgentConfig>
{
    private readonly ILogger _ownLogger;
    private readonly IPlugAgentProfileStore _store;
    private readonly IServiceScopeFactory _scopes;

    protected PlugScenarioAgentBase(
        string agentKey,
        IPlugAgentProfileStore store,
        IToolRegistry toolRegistry,
        IServiceScopeFactory scopeFactory,
        IAgentToolConfigProvider toolConfig,
        IConfirmationGateway confirmation,
        IPendingApprovalStore pendingStore,
        ILogger logger)
        : base(
            new DbPlugAgentConfig(agentKey, store),
            toolRegistry,
            scopeFactory,
            logger,
            toolConfigProvider: toolConfig,
            confirmationGateway: confirmation,
            pendingStore: pendingStore)
    {
        _store = store;
        _scopes = scopeFactory;
        _ownLogger = logger;
    }

    public Task<AgentResponse> RunAsync(string question, string operatorId, CancellationToken ct = default)
        => RunCoreAsync(question, null, null, operatorId, ct);

    /// <summary>
    /// 直通道工具调用（跳过 NL 路由）：与 LLM 编排路径一样受 <see cref="IConfirmationGateway"/> 危险工具门控，
    /// 供配置中心发起受控工具调用与 D3=B 审批闭环回归。
    /// </summary>
    public Task<AgentResponse> RunDirectToolAsync(
        string toolName, Dictionary<string, object>? parameters, string operatorId, CancellationToken ct = default)
        => RunCoreAsync(null, toolName, parameters, operatorId, ct);

    private Task<AgentResponse> RunCoreAsync(
        string? question, string? directTool, Dictionary<string, object>? parameters,
        string operatorId, CancellationToken ct)
    {
        var profile = _store.GetProfile(Name);
        if (profile is not null && profile.Status != PlugAgentStatuses.Active)
            return Task.FromResult(AgentResponse.Fail($"Agent '{Name}' 已停用"));

        var correlationId = Guid.NewGuid().ToString("N")[..12];
        _ownLogger.LogInformation("[PlugAgent] 场景={Scenario} id={CorrelationId}, 操作者={Operator}, 直调工具={DirectTool}",
            Name, correlationId, operatorId, directTool ?? "-");

        return ExecuteAsync(
            new AgentRequest
            {
                Text = question,
                DirectTool = directTool,
                Parameters = parameters ?? new Dictionary<string, object>(),
                TargetAgent = Name,
                CorrelationId = correlationId,
                SessionId = correlationId,
                OperatorId = operatorId,
                // 审批网关需要 UserContext.UserId；配置中心与场景入口均限 system_admin。
                User = new UserContext { UserId = operatorId, UserName = operatorId, IsAdmin = true }
            },
            new DefaultAgentContext(correlationId, _ownLogger, _scopes, ct));
    }

    public IReadOnlyList<ToolDefinition> GetVisibleTools() => _toolRegistry.AllEnabledDefinitions;
}

/// <summary>智能命令 / AI 对话专属 Agent（2026-12-29《CJPlug 智能命令接入 Agent 工具链方案》D3=C）。</summary>
public sealed class AskAiAgent(
    IPlugAgentProfileStore store, IToolRegistry tools, IServiceScopeFactory scopes,
    IAgentToolConfigProvider toolConfig, IConfirmationGateway confirmation,
    IPendingApprovalStore pendingStore, ILogger<AskAiAgent> logger)
    : PlugScenarioAgentBase("ask-ai-agent", store, tools, scopes, toolConfig, confirmation, pendingStore, logger);

/// <summary>六个业务场景 Agent（各自 AgentKey 对应 PlugAgentCatalog / PlugAgentProfiles）。</summary>
public sealed class LogDiagnosisAgent(
    IPlugAgentProfileStore store, IToolRegistry tools, IServiceScopeFactory scopes,
    IAgentToolConfigProvider toolConfig, IConfirmationGateway confirmation,
    IPendingApprovalStore pendingStore, ILogger<LogDiagnosisAgent> logger)
    : PlugScenarioAgentBase("log-diagnosis", store, tools, scopes, toolConfig, confirmation, pendingStore, logger);

public sealed class WorkflowBuilderAgent(
    IPlugAgentProfileStore store, IToolRegistry tools, IServiceScopeFactory scopes,
    IAgentToolConfigProvider toolConfig, IConfirmationGateway confirmation,
    IPendingApprovalStore pendingStore, ILogger<WorkflowBuilderAgent> logger)
    : PlugScenarioAgentBase("workflow-builder", store, tools, scopes, toolConfig, confirmation, pendingStore, logger);

public sealed class WorkflowLlmAgent(
    IPlugAgentProfileStore store, IToolRegistry tools, IServiceScopeFactory scopes,
    IAgentToolConfigProvider toolConfig, IConfirmationGateway confirmation,
    IPendingApprovalStore pendingStore, ILogger<WorkflowLlmAgent> logger)
    : PlugScenarioAgentBase("workflow-llm", store, tools, scopes, toolConfig, confirmation, pendingStore, logger);

public sealed class KnowledgeChatAgent(
    IPlugAgentProfileStore store, IToolRegistry tools, IServiceScopeFactory scopes,
    IAgentToolConfigProvider toolConfig, IConfirmationGateway confirmation,
    IPendingApprovalStore pendingStore, ILogger<KnowledgeChatAgent> logger)
    : PlugScenarioAgentBase("knowledge-chat", store, tools, scopes, toolConfig, confirmation, pendingStore, logger);

public sealed class StationOpsAgent(
    IPlugAgentProfileStore store, IToolRegistry tools, IServiceScopeFactory scopes,
    IAgentToolConfigProvider toolConfig, IConfirmationGateway confirmation,
    IPendingApprovalStore pendingStore, ILogger<StationOpsAgent> logger)
    : PlugScenarioAgentBase("station-ops", store, tools, scopes, toolConfig, confirmation, pendingStore, logger);

/// <summary>按 AgentKey 派发场景 Agent 的注册表（含既有 plug-workflow-agent）。</summary>
public sealed class PlugScenarioAgentRegistry
{
    private readonly Dictionary<string, Func<PlugScenarioAgentBase>> _factories;

    public PlugScenarioAgentRegistry(IServiceProvider sp)
    {
        _factories = new(StringComparer.OrdinalIgnoreCase)
        {
            ["ask-ai-agent"] = () => sp.GetRequiredService<AskAiAgent>(),
            ["plug-workflow-agent"] = () => sp.GetRequiredService<PlugWorkflowAgent>(),
            ["log-diagnosis"] = () => sp.GetRequiredService<LogDiagnosisAgent>(),
            ["workflow-builder"] = () => sp.GetRequiredService<WorkflowBuilderAgent>(),
            ["workflow-llm"] = () => sp.GetRequiredService<WorkflowLlmAgent>(),
            ["knowledge-chat"] = () => sp.GetRequiredService<KnowledgeChatAgent>(),
            ["station-ops"] = () => sp.GetRequiredService<StationOpsAgent>(),
        };
    }

    public PlugScenarioAgentBase? Resolve(string agentKey)
        => _factories.TryGetValue(agentKey, out var f) ? f() : null;

    public IReadOnlyCollection<string> Keys => _factories.Keys;
}
