using CJCore.Framework.Abstractions;
using CJCore.Modules.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CJ.Plug.HostWebServer.Agent.Config;

/// <summary>
/// 把 <see cref="PlugAgentCatalog"/> 播种到 <c>PlugAgentProfiles</c>（按 AgentKey 幂等，不覆盖用户修改），
/// 并刷新 <see cref="IPlugAgentProfileStore"/> 内存快照。
/// </summary>
public sealed class PlugAgentSeedDataProvider : ISeedDataProvider
{
    public string Name => "CJPlug Agent 配置中心种子";
    public int Order => 200;

    public async Task SeedAsync(IServiceProvider serviceProvider, CancellationToken ct = default)
    {
        await using var scope = serviceProvider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DataDbContext>();
        var store = scope.ServiceProvider.GetRequiredService<IPlugAgentProfileStore>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<PlugAgentSeedDataProvider>>();

        var existingKeys = (await db.Set<PlugAgentProfileEntity>().AsNoTracking()
            .Select(p => p.AgentKey).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var added = 0;
        foreach (var builtin in PlugAgentCatalog.Builtins)
        {
            if (existingKeys.Contains(builtin.AgentKey)) continue;
            db.Add(new PlugAgentProfileEntity
            {
                AgentKey = builtin.AgentKey, Name = builtin.Name, Description = builtin.Description,
                Icon = builtin.Icon, ScenarioKey = builtin.ScenarioKey, Status = PlugAgentStatuses.Active,
                Source = PlugAgentSources.Builtin, SystemPrompt = builtin.SystemPrompt,
                Temperature = builtin.Temperature, MaxToolCallRounds = builtin.MaxToolCallRounds,
                SortOrder = builtin.SortOrder, Version = 1
            });
            added++;
        }
        if (added > 0)
        {
            await db.SaveChangesAsync(ct);
            logger.LogInformation("[PlugAgent] 播种内置 Agent {Count} 条", added);
        }
        await store.ReloadAsync(ct);
    }
}
