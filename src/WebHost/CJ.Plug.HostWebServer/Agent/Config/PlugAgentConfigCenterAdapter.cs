using CJCore.Agent.Abstractions;
using CJCore.Agent.Config.Abstractions;
using CJCore.AgentTool.MCPTools;
using CJ.Plug.HostWebServer.Agent.Scenarios;
using MudBlazor;

namespace CJ.Plug.HostWebServer.Agent.Config;

/// <summary>
/// P2 适配：把 CJCore 宿主内 8 方法配置契约映射到 CJPlug 四表真源
/// （PlugAgentProfiles / PlugAgentToolConfigs / PlugAgentAuditLogs + IToolRegistry 目录）。
/// 不改表结构、不重复实现 HTTP 端点；现有 PlugAgentConfigCenterEndpoints 保持原语义。
/// </summary>
public sealed class PlugAgentConfigCenterStoreAdapter : IAgentConfigCenterStore
{
    private const string Operator = "agent-config-ui";
    private readonly IPlugAgentProfileStore _store;
    private readonly IToolRegistry _tools;

    public PlugAgentConfigCenterStoreAdapter(IPlugAgentProfileStore store, IToolRegistry tools)
    {
        _store = store;
        _tools = tools;
    }

    public async Task<IReadOnlyList<AgentConfigItemDto>> ListAsync(CancellationToken ct = default)
    {
        await _store.ReloadAsync(ct);
        var profiles = await _store.ListAsync(ct);
        var defs = _tools.AllEnabledDefinitions;

        return profiles.Select(p =>
        {
            var overrides = _store.GetOverrides(p.AgentKey)
                .ToDictionary(o => o.ToolName, StringComparer.OrdinalIgnoreCase);
            return new AgentConfigItemDto
            {
                AgentKey = p.AgentKey,
                Name = p.Name,
                Description = p.Description,
                Icon = IconOf(p.Icon),
                Status = p.Status,
                SystemPrompt = p.SystemPrompt,
                Provider = p.Provider,
                Model = p.Model,
                Temperature = p.Temperature,
                MaxToolCallRounds = p.MaxToolCallRounds,
                SortOrder = p.SortOrder,
                Version = p.Version.ToString(),
                Tools = defs.Select((d, i) =>
                {
                    overrides.TryGetValue(d.Name, out var ov);
                    return new AgentToolItemDto
                    {
                        ToolName = d.Name,
                        Description = d.Description,
                        Dangerous = _tools.IsDangerous(d.Name),
                        IsEnabled = ov?.IsEnabled ?? true,
                        SortOrder = ov?.SortOrder ?? i,
                    };
                }).OrderBy(t => t.SortOrder).ToList(),
            };
        }).ToList();
    }

    public async Task<AgentConfigItemDto?> GetAsync(string agentKey, CancellationToken ct = default)
    {
        var all = await ListAsync(ct);
        return all.FirstOrDefault(a => string.Equals(a.AgentKey, agentKey, StringComparison.OrdinalIgnoreCase));
    }

    public Task SavePromptAsync(string agentKey, string systemPrompt, CancellationToken ct = default)
    {
        var existing = RequireProfile(agentKey);
        return _store.SaveProfileAsync(CopyOf(existing, prompt: systemPrompt), Operator, ct);
    }

    public Task SaveModelAsync(string agentKey, AgentModelSettingsDto settings, CancellationToken ct = default)
    {
        var existing = RequireProfile(agentKey);
        return _store.SaveProfileAsync(CopyOf(existing, model: settings), Operator, ct);
    }

    public Task SaveToolsAsync(string agentKey, IReadOnlyList<AgentToolItemDto> tools, CancellationToken ct = default)
    {
        var existing = _store.GetProfile(agentKey) ?? PlugAgentCatalog.Find(agentKey);
        if (existing is null) throw new KeyNotFoundException($"Agent 不存在：{agentKey}");
        var overrides = (tools ?? Array.Empty<AgentToolItemDto>()).Select((t, i) => new ToolConfigOverride
        {
            ToolName = t.ToolName,
            IsEnabled = t.IsEnabled,
            SortOrder = t.SortOrder > 0 ? t.SortOrder : i,
        }).ToList();
        return _store.SaveOverridesAsync(agentKey, overrides, Operator, ct);
    }

    public Task SetStatusAsync(string agentKey, string status, CancellationToken ct = default)
        => _store.SetStatusAsync(agentKey, status, Operator, ct);

    public async Task<IReadOnlyList<AgentAuditItemDto>> GetAuditAsync(string agentKey, CancellationToken ct = default)
    {
        var rows = await _store.GetAuditAsync(agentKey, 50, ct);
        return rows.Select(a => new AgentAuditItemDto
        {
            CreatedAt = a.CreatedAt,
            Operator = a.Operator,
            Action = a.Action,
        }).ToList();
    }

    /// <summary>CJPlug 无 Provider/Model 目录表；返回空目录 ⇒ 框架壳自动使用自由文本框，兼容现状。</summary>
    public Task<AgentConfigCatalogDto> GetCatalogAsync(CancellationToken ct = default)
        => Task.FromResult(new AgentConfigCatalogDto());

    private PlugAgentProfileEntity RequireProfile(string agentKey) =>
        _store.GetProfile(agentKey) ?? PlugAgentCatalog.Find(agentKey)
        ?? throw new KeyNotFoundException($"Agent 不存在：{agentKey}");

    /// <summary>保留未改字段：提示词与模型分别独立提交，禁止互相覆盖。</summary>
    private static PlugAgentProfileEntity CopyOf(
        PlugAgentProfileEntity src, string? prompt = null, AgentModelSettingsDto? model = null) => new()
    {
        Id = src.Id,
        AgentKey = src.AgentKey,
        Name = src.Name,
        Description = src.Description,
        Icon = src.Icon,
        ScenarioKey = src.ScenarioKey,
        Status = src.Status,
        Source = src.Source,
        SystemPrompt = prompt ?? src.SystemPrompt,
        Provider = model is null ? src.Provider : model.Provider,
        Model = model is null ? src.Model : model.Model,
        Temperature = model is null ? src.Temperature : model.Temperature,
        MaxToolCallRounds = model is null ? src.MaxToolCallRounds : model.MaxToolCallRounds,
        SortOrder = src.SortOrder,
        Version = src.Version,
    };

    private static string IconOf(string icon) => icon switch
    {
        "Article" => Icons.Material.Filled.Article,
        "AccountTree" => Icons.Material.Filled.AccountTree,
        "AutoAwesome" => Icons.Material.Filled.AutoAwesome,
        "MenuBook" => Icons.Material.Filled.MenuBook,
        "Computer" => Icons.Material.Filled.Computer,
        _ => Icons.Material.Filled.SmartToy,
    };
}

/// <summary>CJPlug 能力声明：仅开启场景对话；配置文件四表为内置 6 场景，不开放创建/复制/删除/排序/归属/技能。</summary>
public sealed class PlugAgentConfigCenterCapabilities : IAgentConfigCenterCapabilities
{
    public bool CanCreate => false;
    public bool CanCopy => false;
    public bool CanDelete => false;
    public bool CanReorder => false;
    public bool CanBindScope => false;
    public bool CanPreviewIntent => false;
    public bool CanManageSkills => false;
    public bool SupportsChat => true;
}

/// <summary>把通用壳的对话入口映射到既有五场景 + PlugWorkflowAgent 注册表，保留 D3=B 审批闭环。</summary>
public sealed class PlugAgentConfigChatRunner : IAgentConfigChatRunner
{
    private const string Operator = "system_admin";
    private readonly PlugScenarioAgentRegistry _registry;

    public PlugAgentConfigChatRunner(PlugScenarioAgentRegistry registry) => _registry = registry;

    public async Task<string> RunAsync(string agentKey, string question, CancellationToken ct = default)
    {
        var agent = _registry.Resolve(agentKey)
            ?? throw new KeyNotFoundException($"未注册场景 Agent：{agentKey}");
        var response = await agent.RunAsync(question, Operator, ct);
        if (response.RequiresApproval)
            return "危险工具已确认，已提交审批并精确续跑（详见变更审计与 PlugPendingApprovals）。";
        return response.Success
            ? (response.Data is AgentResultDTO dto ? dto.Text : response.Message)
            : $"执行失败：{response.Message}";
    }
}
