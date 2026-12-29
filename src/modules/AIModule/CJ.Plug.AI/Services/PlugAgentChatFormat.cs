namespace CJ.Plug.AI.Services;

/// <summary>
/// 智能命令 / AskAI 的回复与错误文案口径（D4=A + D6=A）：
/// 非流式一次性结果 + 工具调用摘要；错误按场景翻译人话，不把异常原文丢进气泡。
/// </summary>
public static class PlugAgentChatFormat
{
    public const string ThinkingText = "正在思考 / 执行工具…";

    /// <summary>把结果压成一条气泡正文（工具摘要附在末尾，不展开入参/出参 JSON）。</summary>
    public static string ComposeReply(PlugAgentChatResult result)
    {
        var body = result.Success ? (result.Message ?? string.Empty) : HumanizeError(result);

        if (result.ToolSummaries.Count > 0)
        {
            body += (string.IsNullOrWhiteSpace(body) ? "" : "\n\n")
                  + "工具调用：" + string.Join("；", result.ToolSummaries);
        }

        return string.IsNullOrWhiteSpace(body) ? "（Agent 未返回内容）" : body;
    }

    /// <summary>错误分类 → 人话提示。</summary>
    public static string HumanizeError(PlugAgentChatResult result) => result.ErrorKind switch
    {
        PlugAgentChatErrorKinds.NoDefaultModel => result.Message,
        PlugAgentChatErrorKinds.AgentDisabled => result.Message,
        PlugAgentChatErrorKinds.ApprovalRejected =>
            "危险工具已被拒绝或审批超时，本次未执行。如需继续，请重新发起并在弹窗中确认。",
        PlugAgentChatErrorKinds.NoAvailableTools =>
            "当前没有可用的工具/插头：请到「Agent 配置中心」为" + AgentKeyLabel + "开启工具，或先发布工作流插头。",
        _ => "执行失败，请稍后重试；若持续失败请查看系统日志。"
    };

    private const string AgentKeyLabel = "智能命令 Agent";
}
