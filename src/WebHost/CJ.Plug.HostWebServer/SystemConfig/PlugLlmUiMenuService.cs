using CJCore.Framework.Abstractions;
using MudBlazor;

namespace CJ.Plug.HostWebServer.SystemConfig;

/// <summary>
/// 用 CJPlug 自己的菜单项<b>替换</b>框架 <c>LLMUiMenuService</c> 提供的那条。
///
/// <para><b>为什么必须替换</b>：<see cref="CJCore.Modules.LLM.LLMUiMenuService"/> 把 GroupName 写死成 “系统”，
/// 而 D3=A 已定 CJPlug 的菜单归一为「通用 / 管理 / 调试」三组，多一个“系统”组等于多出一个孤立的抽屉分区。</para>
///
/// <para><b>为什么不全盘摘除</b>：S0→S6 旧 LLM 代码清理已物理删除 CJPlug 自己的 <c>/LlmConfig</c> 页面与菜单，
/// 当前唯一配置页 = CJCore <c>LLMConfigPage</c>（<c>/llm-config</c>，<c>[ModuleAccess("llm-config")]</c>）。
/// 只替换菜单登记、保留 <c>AddCJCoreLLM</c> 的页面与 API 装配，不新增菜单组、不造新端点。</para>
///
/// <para>权限键 <c>llm-config</c> 由 <c>CJCoreLLMModuleExtensions.Declare</c> 随
/// <c>AddCJCoreLLM(o => o.AccessRoles = ["system_admin"])</c> 声明，本类只对齐 <c>AccessKey</c>。</para>
/// </summary>
public sealed class PlugLlmUiMenuService : IMenuService
{
    public ValueTask<IEnumerable<MenuItem>> GetMenuItemsAsync(CancellationToken cancellationToken = default)
    {
        MenuItem menu = new()
        {
            Icon = Icons.Material.Filled.Psychology,
            Href = "/llm-config",
            Text = "LLM 配置",
            GroupName = "管理",          // ← D3=A 归一后的分组；框架原为“系统”
            Order = 80,                  // 管理组内位于「模块管理」(40) 之后、「系统配置」(900) 之前
            AccessKey = "llm-config",
        };

        return ValueTask.FromResult<IEnumerable<MenuItem>>([menu]);
    }
}
