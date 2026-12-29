using CJCore.Framework.Abstractions;
using MudBlazor;

namespace CJ.Plug.HostWebServer.Agent;

/// <summary>Agent 配置中心菜单项 —— AccessKey 与页面 [ModuleAccess] 严格同键。</summary>
public sealed class PlugAgentConfigMenuService : IMenuService
{
    public ValueTask<IEnumerable<MenuItem>> GetMenuItemsAsync(CancellationToken cancellationToken = default)
    {
        MenuItem item = new()
        {
            Icon = Icons.Material.Filled.SmartToy,
            Href = "/admin/agent-config",
            Text = "Agent 配置中心",
            GroupName = "集成",
            Order = 90,
            AccessKey = "plug-agent-config",
        };
        return ValueTask.FromResult<IEnumerable<MenuItem>>([item]);
    }
}
