using CJCore.AgentTool.MCPTools;
using CJCore.Modules.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Concurrent;
using System.Text.Json;

namespace CJ.Plug.HostWebServer.Agent.Config;

/// <summary>
/// Agent 配置中心仓储：以 PlugAgentProfiles / PlugAgentToolConfigs 为唯一真相，
/// 额外维护 Singleton 内存快照供 <see cref="IAgentConfig"/>（同步属性）无阻塞读取。
/// </summary>
public interface IPlugAgentProfileStore
{
    PlugAgentProfileEntity? GetProfile(string agentKey);
    IReadOnlyList<PlugAgentProfileEntity> GetAllProfiles();
    IReadOnlyList<ToolConfigOverride> GetOverrides(string agentKey);
    Task ReloadAsync(CancellationToken ct = default);
    Task<List<PlugAgentProfileEntity>> ListAsync(CancellationToken ct = default);
    Task SaveProfileAsync(PlugAgentProfileEntity profile, string operatorName, CancellationToken ct = default);
    Task SetStatusAsync(string agentKey, string status, string operatorName, CancellationToken ct = default);
    Task SaveOverridesAsync(string agentKey, List<ToolConfigOverride> overrides, string operatorName, CancellationToken ct = default);
    Task<List<PlugAgentAuditLogEntity>> GetAuditAsync(string agentKey, int take = 50, CancellationToken ct = default);
}

public sealed class PlugAgentProfileStore : IPlugAgentProfileStore
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ConcurrentDictionary<string, PlugAgentProfileEntity> _profiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, List<ToolConfigOverride>> _overrides = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _gate = new(1, 1);

    public PlugAgentProfileStore(IServiceScopeFactory scopes) => _scopes = scopes;

    public PlugAgentProfileEntity? GetProfile(string agentKey)
        => _profiles.TryGetValue(agentKey, out var p) ? p : null;

    public IReadOnlyList<PlugAgentProfileEntity> GetAllProfiles()
        => _profiles.Values.OrderBy(p => p.SortOrder).ThenBy(p => p.AgentKey, StringComparer.OrdinalIgnoreCase).ToList();

    public IReadOnlyList<ToolConfigOverride> GetOverrides(string agentKey)
        => _overrides.TryGetValue(agentKey, out var list) ? list.ToList() : [];

    public async Task ReloadAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<DataDbContext>();
            var rows = await db.Set<PlugAgentProfileEntity>().AsNoTracking().ToListAsync(ct);
            var toolRows = await db.Set<PlugAgentToolConfigEntity>().AsNoTracking().ToListAsync(ct);

            _profiles.Clear();
            foreach (var r in rows)
                _profiles[r.AgentKey] = r;

            _overrides.Clear();
            foreach (var group in toolRows.GroupBy(t => t.AgentKey, StringComparer.OrdinalIgnoreCase))
                _overrides[group.Key] = group.Select(t => new ToolConfigOverride
                {
                    ToolName = t.ToolName, IsEnabled = t.IsEnabled, SortOrder = t.SortOrder,
                    DisplayName = t.DisplayName, Description = t.Description
                }).OrderBy(o => o.SortOrder).ToList();
        }
        finally { _gate.Release(); }
    }

    public async Task<List<PlugAgentProfileEntity>> ListAsync(CancellationToken ct = default)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DataDbContext>();
        return await db.Set<PlugAgentProfileEntity>().AsNoTracking()
            .OrderBy(p => p.SortOrder).ThenBy(p => p.AgentKey).ToListAsync(ct);
    }

    public async Task SaveProfileAsync(PlugAgentProfileEntity profile, string operatorName, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<DataDbContext>();
            var existing = await db.Set<PlugAgentProfileEntity>().FirstOrDefaultAsync(p => p.AgentKey == profile.AgentKey, ct);
            string? before = existing is null ? null : JsonSerializer.Serialize(existing);
            if (existing is null)
            {
                profile.Id = Guid.NewGuid();
                profile.CreatedAt = DateTime.UtcNow;
                profile.Version = 1;
                db.Add(profile);
            }
            else
            {
                existing.Name = profile.Name;
                existing.Description = profile.Description;
                existing.Icon = profile.Icon;
                existing.SystemPrompt = profile.SystemPrompt;
                existing.Provider = profile.Provider;
                existing.Model = profile.Model;
                existing.Temperature = profile.Temperature;
                existing.MaxToolCallRounds = profile.MaxToolCallRounds;
                existing.SortOrder = profile.SortOrder;
                existing.Status = profile.Status;
                existing.UpdatedAt = DateTime.UtcNow;
                existing.Version++;
                profile = existing;
            }
            db.Add(new PlugAgentAuditLogEntity
            {
                AgentKey = profile.AgentKey, Action = "save-profile", Operator = operatorName,
                BeforeJson = before, AfterJson = JsonSerializer.Serialize(profile)
            });
            await db.SaveChangesAsync(ct);
            _profiles[profile.AgentKey] = profile;
        }
        finally { _gate.Release(); }
    }

    public async Task SetStatusAsync(string agentKey, string status, string operatorName, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<DataDbContext>();
            var existing = await db.Set<PlugAgentProfileEntity>().FirstOrDefaultAsync(p => p.AgentKey == agentKey, ct)
                ?? throw new KeyNotFoundException($"Agent 不存在：{agentKey}");
            string before = JsonSerializer.Serialize(existing);
            existing.Status = status;
            existing.UpdatedAt = DateTime.UtcNow;
            existing.Version++;
            db.Add(new PlugAgentAuditLogEntity
            {
                AgentKey = agentKey, Action = "set-status", Operator = operatorName,
                BeforeJson = before, AfterJson = JsonSerializer.Serialize(existing)
            });
            await db.SaveChangesAsync(ct);
            _profiles[agentKey] = existing;
        }
        finally { _gate.Release(); }
    }

    public async Task SaveOverridesAsync(string agentKey, List<ToolConfigOverride> overrides, string operatorName, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<DataDbContext>();
            var rows = await db.Set<PlugAgentToolConfigEntity>().Where(t => t.AgentKey == agentKey).ToListAsync(ct);
            string before = JsonSerializer.Serialize(rows);

            db.Set<PlugAgentToolConfigEntity>().RemoveRange(rows);
            foreach (var o in overrides)
            {
                if (string.IsNullOrWhiteSpace(o.ToolName)) continue;
                db.Add(new PlugAgentToolConfigEntity
                {
                    AgentKey = agentKey, ToolName = o.ToolName, IsEnabled = o.IsEnabled,
                    SortOrder = o.SortOrder, DisplayName = o.DisplayName, Description = o.Description
                });
            }
            db.Add(new PlugAgentAuditLogEntity
            {
                AgentKey = agentKey, Action = "save-tool-overrides", Operator = operatorName,
                BeforeJson = before, AfterJson = JsonSerializer.Serialize(overrides)
            });
            await db.SaveChangesAsync(ct);
            _overrides[agentKey] = overrides.ToList();
        }
        finally { _gate.Release(); }
    }

    public async Task<List<PlugAgentAuditLogEntity>> GetAuditAsync(string agentKey, int take = 50, CancellationToken ct = default)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DataDbContext>();
        return await db.Set<PlugAgentAuditLogEntity>().AsNoTracking()
            .Where(a => a.AgentKey == agentKey)
            .OrderByDescending(a => a.CreatedAt).Take(take).ToListAsync(ct);
    }
}
