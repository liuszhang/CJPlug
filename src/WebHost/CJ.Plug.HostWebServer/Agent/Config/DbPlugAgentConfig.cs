using CJCore.Agent.Abstractions;
using CJCore.AgentTool.MCPTools;

namespace CJ.Plug.HostWebServer.Agent.Config;

/// <summary>
/// 从 <see cref="IPlugAgentProfileStore"/> 内存快照读 <see cref="IAgentConfig"/> 的动态实现。
/// 同步属性读 Singleton 快照（配置中心保存后即时刷新），不阻塞、无 captive dependency。
/// </summary>
public sealed class DbPlugAgentConfig : IAgentConfig
{
    private readonly IPlugAgentProfileStore _store;
    private readonly PlugAgentProfileEntity _fallback;

    public DbPlugAgentConfig(string agentKey, IPlugAgentProfileStore store)
    {
        AgentName = agentKey;
        _store = store;
        _fallback = PlugAgentCatalog.Find(agentKey) ?? new PlugAgentProfileEntity
        {
            AgentKey = agentKey, Name = agentKey, Description = "未登记 Agent", SystemPrompt = string.Empty
        };
    }

    private PlugAgentProfileEntity Current => _store.GetProfile(AgentName) ?? _fallback;

    public string AgentName { get; }
    public string Description => Current.Description;
    public string SystemPrompt => Current.SystemPrompt;
    public string? Model => string.IsNullOrWhiteSpace(Current.Model) ? null : Current.Model;
    public double Temperature => Current.Temperature ?? 0.2;
    public int MaxToolCallRounds => Current.MaxToolCallRounds ?? 8;
}

/// <summary>按 Agent 维度向 <c>LLMAgentBase.ApplyToolConfigAsync</c> 提供工具覆盖。</summary>
public sealed class DbPlugToolConfigProvider : IAgentToolConfigProvider
{
    private readonly IPlugAgentProfileStore _store;

    public DbPlugToolConfigProvider(IPlugAgentProfileStore store) => _store = store;

    public Task<List<ToolConfigOverride>> GetOverridesAsync(string agentName, CancellationToken ct = default)
        => Task.FromResult(_store.GetOverrides(agentName).ToList());
}
