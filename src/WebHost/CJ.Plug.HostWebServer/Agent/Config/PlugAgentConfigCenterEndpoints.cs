using CJCore.AgentTool.MCPTools;
using CJCore.Framework.Api;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CJ.Plug.HostWebServer.Agent.Config;

/// <summary>
/// Agent 配置中心门面端点（内核单轨 D1=A）。
/// 路径统一 <c>/api/plug-agent/config-center/*</c> ⇒ 命中 WebHostStartup.NeedsIdentity ① 分支。
/// </summary>
public static class PlugAgentConfigCenterEndpoints
{
    private static readonly string[] AdminRoles = ["system_admin"];

    public static RouteGroupBuilder MapPlugAgentConfigCenterEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("api/plug-agent/config-center").WithTags("Plug-AgentConfigCenter");

        group.MapGet("list", async (
            IPlugAgentProfileStore store, IToolRegistry registry, CancellationToken ct) =>
        {
            var profiles = await store.ListAsync(ct);
            var tools = registry.AllEnabledDefinitions.Select(t => new
            {
                t.Name, t.Description, t.ParametersJson,
                Dangerous = registry.IsDangerous(t.Name)
            }).ToList();
            var overrides = profiles.ToDictionary(
                p => p.AgentKey,
                p => store.GetOverrides(p.AgentKey),
                StringComparer.OrdinalIgnoreCase);
            return Results.Ok(new { Profiles = profiles, Tools = tools, Overrides = overrides });
        }).RequireModuleAccess("plug-agent-config", roles: AdminRoles,
            moduleName: "Agent 配置中心", displayName: "读取 Agent 配置列表");

        group.MapPut("{agentKey}/prompt", async (
            string agentKey, PlugAgentPromptUpdateDto dto, HttpContext http,
            IPlugAgentProfileStore store, CancellationToken ct) =>
        {
            var existing = store.GetProfile(agentKey) ?? PlugAgentCatalog.Find(agentKey);
            if (existing is null) return Results.NotFound(new { message = $"Agent 不存在：{agentKey}" });
            var profile = new PlugAgentProfileEntity
            {
                Id = existing.Id, AgentKey = existing.AgentKey, Name = dto.Name ?? existing.Name,
                Description = dto.Description ?? existing.Description, Icon = existing.Icon,
                ScenarioKey = existing.ScenarioKey, Status = existing.Status, Source = existing.Source,
                SystemPrompt = dto.SystemPrompt ?? existing.SystemPrompt,
                Provider = dto.Provider, Model = dto.Model,
                Temperature = dto.Temperature, MaxToolCallRounds = dto.MaxToolCallRounds,
                SortOrder = existing.SortOrder, Version = existing.Version
            };
            await store.SaveProfileAsync(profile, Operator(http), ct);
            return Results.Ok(store.GetProfile(agentKey));
        }).RequireModuleAccess("plug-agent-config:prompt-write", roles: AdminRoles,
            moduleName: "Agent 配置中心", displayName: "保存提示词与模型",
            pairedWith: ["plug-agent-config"]);

        group.MapPut("{agentKey}/tools", async (
            string agentKey, List<ToolConfigOverride> overrides, HttpContext http,
            IPlugAgentProfileStore store, CancellationToken ct) =>
        {
            if (store.GetProfile(agentKey) is null && PlugAgentCatalog.Find(agentKey) is null)
                return Results.NotFound(new { message = $"Agent 不存在：{agentKey}" });
            await store.SaveOverridesAsync(agentKey, overrides ?? [], Operator(http), ct);
            return Results.Ok(store.GetOverrides(agentKey));
        }).RequireModuleAccess("plug-agent-config:tool-write", roles: AdminRoles,
            moduleName: "Agent 配置中心", displayName: "保存 Agent 工具白名单",
            pairedWith: ["plug-agent-config"]);

        group.MapPost("{agentKey}/status", async (
            string agentKey, PlugAgentStatusUpdateDto dto, HttpContext http,
            IPlugAgentProfileStore store, CancellationToken ct) =>
        {
            var status = dto.Status == PlugAgentStatuses.Disabled
                ? PlugAgentStatuses.Disabled : PlugAgentStatuses.Active;
            await store.SetStatusAsync(agentKey, status, Operator(http), ct);
            return Results.Ok(store.GetProfile(agentKey));
        }).RequireModuleAccess("plug-agent-config:agent-write", roles: AdminRoles,
            moduleName: "Agent 配置中心", displayName: "启停 Agent",
            pairedWith: ["plug-agent-config"]);

        group.MapGet("{agentKey}/audit", async (
            string agentKey, IPlugAgentProfileStore store, CancellationToken ct) =>
            Results.Ok(await store.GetAuditAsync(agentKey, 50, ct)))
            .RequireModuleAccess("plug-agent-config", roles: AdminRoles,
                moduleName: "Agent 配置中心", displayName: "读取 Agent 变更审计");

        group.MapPost("{agentKey}/chat", async (
            string agentKey, PlugAgentChatDto dto, HttpContext http,
            CJ.Plug.HostWebServer.Agent.Scenarios.PlugScenarioAgentRegistry registry, CancellationToken ct) =>
        {
            var agent = registry.Resolve(agentKey);
            if (agent is null) return Results.NotFound(new { message = $"未注册场景 Agent：{agentKey}" });
            var response = string.IsNullOrWhiteSpace(dto.DirectTool)
                ? await agent.RunAsync(dto.Question ?? string.Empty, Operator(http), ct)
                : await agent.RunDirectToolAsync(dto.DirectTool.Trim(), dto.Parameters, Operator(http), ct);
            return Results.Ok(response);
        }).RequireModuleAccess("plug-agent-config", roles: AdminRoles,
            moduleName: "Agent 配置中心", displayName: "发起场景 Agent 对话");

        group.MapGet("approvals", async (
            CJCore.Agent.Abstractions.IPendingApprovalStore store, CancellationToken ct) =>
            Results.Ok(await store.GetAllAsync()))
            .RequireModuleAccess("plug-agent-config", roles: AdminRoles,
                moduleName: "Agent 配置中心", displayName: "读取审批记录");

        group.MapGet("approvals/pending", (
            CJ.Plug.HostWebServer.Agent.Approval.PlugApprovalPromptService prompts) =>
            Results.Ok(prompts.Pending))
            .RequireModuleAccess("plug-agent-config:approve", roles: AdminRoles,
                moduleName: "Agent 配置中心", displayName: "读取待审批确认");

        group.MapPost("approvals/decide", (
            PlugApprovalDecideDto dto, CJ.Plug.HostWebServer.Agent.Approval.PlugApprovalPromptService prompts) =>
            Results.Ok(new { decided = prompts.Decide(dto.ConfirmationId, dto.Approve) }))
            .RequireModuleAccess("plug-agent-config:approve", roles: AdminRoles,
                moduleName: "Agent 配置中心", displayName: "裁决危险工具执行");

        return group;
    }

    private static string Operator(HttpContext http) =>
        http.User?.Identity?.Name ?? "system";
}

public sealed class PlugAgentPromptUpdateDto
{
    public string? Name { get; set; }
    public string? Description { get; set; }
    public string? SystemPrompt { get; set; }
    public string? Provider { get; set; }
    public string? Model { get; set; }
    public double? Temperature { get; set; }
    public int? MaxToolCallRounds { get; set; }
}

public sealed class PlugAgentStatusUpdateDto
{
    public string Status { get; set; } = PlugAgentStatuses.Active;
}

public sealed class PlugAgentChatDto
{
    public string? Question { get; set; }

    /// <summary>可选：直通道工具名（跳过 NL 路由，仍走危险工具审批门）。</summary>
    public string? DirectTool { get; set; }

    public Dictionary<string, object>? Parameters { get; set; }
}

public sealed class PlugApprovalDecideDto
{
    public string ConfirmationId { get; set; } = string.Empty;
    public bool Approve { get; set; }
}
