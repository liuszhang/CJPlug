namespace CJ.Plug.AI.Services;

/// <summary>
/// 智能命令 / AI 对话的 Agent 工具链契约（2026-12-29《CJPlug 智能命令接入 Agent 工具链方案》D1=A）。
/// <para>
/// AI 模块只依赖本接口，具体执行由宿主侧适配器接入 <c>AskAiAgent</c>（DI 依赖倒置，不走 HTTP 自调用）。
/// </para>
/// </summary>
public interface IPlugAgentChatService
{
    /// <summary>绑定的 AgentKey（<c>ask-ai-agent</c>）。</summary>
    string AgentKey { get; }

    /// <summary>该 Agent 配置生效的模型名；为空时 UI 回落默认模型显示。</summary>
    string? EffectiveModelName { get; }

    /// <summary>单轮提问（每次发送 = 一次独立 Agent 执行，D6=A）。</summary>
    Task<PlugAgentChatResult> SendAsync(string question, CancellationToken ct = default);
}

/// <summary>Agent 对话结果（非流式一次性结果，D4=A）。</summary>
public sealed record PlugAgentChatResult(
    bool Success,
    string Message,
    IReadOnlyList<string> ToolSummaries,
    bool RequiresApproval,
    string? ApprovalId,
    long ElapsedMs,
    string? ErrorKind)
{
    public static PlugAgentChatResult Fail(string message, string? errorKind = null)
        => new(false, message, [], false, null, 0, errorKind);
}

/// <summary>供 UI 翻译人话错误提示的错误分类。</summary>
public static class PlugAgentChatErrorKinds
{
    public const string NoDefaultModel = "NoDefaultModel";
    public const string AgentDisabled = "AgentDisabled";
    public const string ApprovalRejected = "ApprovalRejected";
    public const string NoAvailableTools = "NoAvailableTools";
    public const string ExecutionFailed = "ExecutionFailed";
}
