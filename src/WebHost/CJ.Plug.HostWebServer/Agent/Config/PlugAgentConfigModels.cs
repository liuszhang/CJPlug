using CJ.Plug.Models.Contracts;
using Microsoft.EntityFrameworkCore;

namespace CJ.Plug.HostWebServer.Agent.Config;

/// <summary>Agent 配置中心唯一真相（对齐 CJOntology AgentProfileEntity 核心字段）。</summary>
public class PlugAgentProfileEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string AgentKey { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Icon { get; set; } = "SmartToy";
    public string ScenarioKey { get; set; } = string.Empty;
    public string Status { get; set; } = PlugAgentStatuses.Active;
    public string Source { get; set; } = PlugAgentSources.Builtin;
    public string SystemPrompt { get; set; } = string.Empty;
    public string? Provider { get; set; }
    public string? Model { get; set; }
    public double? Temperature { get; set; }
    public int? MaxToolCallRounds { get; set; }
    public int SortOrder { get; set; }
    public int Version { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>按 Agent 维度的工具覆盖（对应 CJCore ToolConfigOverride）。</summary>
public class PlugAgentToolConfigEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string AgentKey { get; set; } = string.Empty;
    public string ToolName { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
    public int SortOrder { get; set; }
    public string? DisplayName { get; set; }
    public string? Description { get; set; }
}

/// <summary>配置中心写操作审计。</summary>
public class PlugAgentAuditLogEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string AgentKey { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string Operator { get; set; } = string.Empty;
    public string? BeforeJson { get; set; }
    public string? AfterJson { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>D3=B 待审批工具调用 + 精确续跑上下文（落库，重启不丢审计）。</summary>
public class PlugPendingApprovalEntity
{
    public string ApprovalId { get; set; } = string.Empty;
    public string AgentKey { get; set; } = string.Empty;
    public string ToolName { get; set; } = string.Empty;
    public string ArgsJson { get; set; } = "{}";
    public string UserId { get; set; } = "anonymous";
    public string? ResumeContextJson { get; set; }
    public string Status { get; set; } = PlugApprovalStatuses.Pending;
    public string? ResultSummary { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? HandledAt { get; set; }
}

public static class PlugAgentStatuses
{
    public const string Active = "Active";
    public const string Disabled = "Disabled";
}

public static class PlugAgentSources
{
    public const string Builtin = "Builtin";
    public const string User = "User";
}

public static class PlugApprovalStatuses
{
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string Executed = "Executed";
    public const string Failed = "Failed";
}

/// <summary>把四张 Agent 配置表汇入 DataDbContext（P4 数据底座）。</summary>
public sealed class PlugAgentDbConfig : IModuleBusinessDbConfig
{
    public void AddDbSets(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PlugAgentProfileEntity>();
        modelBuilder.Entity<PlugAgentToolConfigEntity>();
        modelBuilder.Entity<PlugAgentAuditLogEntity>();
        modelBuilder.Entity<PlugPendingApprovalEntity>();
    }

    public void ConfigEntities(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PlugAgentProfileEntity>(e =>
        {
            e.ToTable("PlugAgentProfiles");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.AgentKey).IsUnique();
        });
        modelBuilder.Entity<PlugAgentToolConfigEntity>(e =>
        {
            e.ToTable("PlugAgentToolConfigs");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.AgentKey, x.ToolName }).IsUnique();
        });
        modelBuilder.Entity<PlugAgentAuditLogEntity>(e => e.ToTable("PlugAgentAuditLogs"));
        modelBuilder.Entity<PlugPendingApprovalEntity>(e =>
        {
            e.ToTable("PlugPendingApprovals");
            e.HasKey(x => x.ApprovalId);
        });
    }
}

/// <summary>内置场景 Agent 目录（代码目录播种；运行期以 PlugAgentProfiles 表为准）。</summary>
public static class PlugAgentCatalog
{
    public static IReadOnlyList<PlugAgentProfileEntity> Builtins { get; } =
    [
        new()
        {
            AgentKey = "ask-ai-agent", Name = "智能命令 Agent", Icon = "SmartToy",
            ScenarioKey = "AskAI", SortOrder = 5,
            Description = "智能命令抽屉与 /AskAI 页面共用的工具对话 Agent（会触发已发布工作流/插头的真实执行）",
            SystemPrompt = """
                你是 CJPlug 插座平台的智能命令助手。
                你的能力边界 = 配置给本 Agent 的可用工具清单；每个工具对应平台里一条**已发布的工作流 / 插头**。
                1. 只调用工具清单里存在的工具，不要臆造工具名；用户问「有哪些可用工具」时按清单如实列出。
                2. 参数拿不准时先向用户确认，不要凭猜测填参数 —— 工具调用会触发真实执行。
                3. 若用户的需求不在工具能力范围内，直接说明做不到，不要用通用常识冒充执行结果。
                4. 用完工具后，用中文简要说明：调用了哪个工具、结果是什么、下一步建议。
                """,
            Temperature = 0.2, MaxToolCallRounds = 8
        },
        new()
        {
            AgentKey = "plug-workflow-agent", Name = "工作流 Agent", Icon = "SmartToy",
            ScenarioKey = "WorkflowAgent", SortOrder = 10,
            Description = "用 CJPlug 平台已发布的工作流完成用户任务（会触发真实执行）",
            SystemPrompt = """
                你是 CJPlug 插座平台的任务助手。
                你的能力边界 = 可用工具清单；每个工具对应平台里一条**已发布的工作流**。
                1. 只调用工具清单里存在的工具，不要臆造工具名。
                2. 参数拿不准时先向用户确认，不要凭猜测填参数 —— 工具调用会触发真实执行。
                3. 若用户的需求不在工具能力范围内，直接说明做不到。
                4. 用完工具后，用中文简要说明：调用了哪个工具、结果是什么、下一步建议。
                """,
            Temperature = 0.2, MaxToolCallRounds = 8
        },
        new()
        {
            AgentKey = "log-diagnosis", Name = "日志诊断 Agent", Icon = "Article",
            ScenarioKey = "LogDiagnosis", SortOrder = 20,
            Description = "检索平台日志与工位机日志，定位执行失败根因（只读）",
            SystemPrompt = """
                你是 CJPlug 日志诊断助手。只做只读检索与根因分析，不触发任何写操作。
                1. 先按时间、关键字、日志级别缩小范围，再给出证据行与可能根因。
                2. 结论必须附证据（时间 / 来源 / 日志正文），不凭空猜测。
                3. 用户要求执行修复动作时，明确说明超出本 Agent 能力边界。
                """,
            Temperature = 0.1, MaxToolCallRounds = 4
        },
        new()
        {
            AgentKey = "workflow-builder", Name = "工作流生成 Agent", Icon = "AccountTree",
            ScenarioKey = "WorkflowBuilder", SortOrder = 30,
            Description = "根据自然语言需求生成并保存 CJPlug 工作流定义",
            SystemPrompt = """
                你是 CJPlug 工作流构建助手。
                1. 先把用户需求拆成明确的步骤与输入输出，再调用工作流相关工具。
                2. 参数缺失时先向用户确认，不要臆造接口名或节点类型。
                3. 创建后简要回报工作流名称与关键节点。
                """,
            Temperature = 0.2, MaxToolCallRounds = 6
        },
        new()
        {
            AgentKey = "workflow-llm", Name = "工作流 LLM 插件 Agent", Icon = "AutoAwesome",
            ScenarioKey = "WorkflowLLM", SortOrder = 40,
            Description = "为工作流中的 LLM 插件提供统一模型调用与结构化输出",
            SystemPrompt = """
                你是 CJPlug 工作流 LLM 插件助手。
                1. 严格按工作流要求输出结构化结果，不额外发挥。
                2. 模型或端点配置优先使用插件 PDZ 变量覆盖，未覆盖时走平台默认模型。
                3. 遇到配置缺失直接报错说明，不静默降级到外部硬编码地址。
                """,
            Temperature = 0.2, MaxToolCallRounds = 2
        },
        new()
        {
            AgentKey = "knowledge-chat", Name = "知识问答 Agent", Icon = "MenuBook",
            ScenarioKey = "KnowledgeChat", SortOrder = 50,
            Description = "基于已入库知识做检索增强问答，保留引用来源",
            SystemPrompt = """
                你是 CJPlug 知识问答助手。
                1. 优先用检索工具获取依据，再作答，并标注来源。
                2. 检索无命中时如实说明「知识库中未找到」，不要用通用常识冒充企业知识。
                """,
            Temperature = 0.3, MaxToolCallRounds = 6
        },
        new()
        {
            AgentKey = "station-ops", Name = "工位机运维 Agent", Icon = "Computer",
            ScenarioKey = "StationOps", SortOrder = 60,
            Description = "下发工位机工具执行（CMD/Python/REST/CATIA/NX），所有执行均需实时审批",
            SystemPrompt = """
                你是 CJPlug 工位机运维助手。工具会真实操作工位机，审慎第一。
                1. 执行前必须复述目标工位机、工具、关键参数，等待确认闸门裁决。
                2. 审批被拒绝或超时时不得重试、不得换工具绕过。
                3. 执行后用中文简要回报结果与后续建议。
                """,
            Temperature = 0.1, MaxToolCallRounds = 4
        }
    ];

    public static PlugAgentProfileEntity? Find(string agentKey) =>
        Builtins.FirstOrDefault(p => string.Equals(p.AgentKey, agentKey, StringComparison.OrdinalIgnoreCase));
}
