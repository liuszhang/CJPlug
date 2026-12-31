using CJ.Plug.Models.Plug;
using CJCore.Modules.Data;
using Elsa.Extensions;
using Elsa.Workflows;
using Elsa.Workflows.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

// ⚠ 本文件所在命名空间链上有 CJ.Plug 这个**命名空间**，裸写 `Plug` 会被解析成命名空间（CS0118），
//    所以用别名把实体类型钉死（原来靠 var 推断绕开了这个坑，改成显式声明后就绕不开了）。
using PlugEntity = global::CJ.Plug.Models.Plug.Plug;

namespace CJ.Plug.ElsaIntegration.Services
{
    public class CJActivityProvider : IActivityProvider
    {
        private readonly IServiceScopeFactory _scopeFactory;

        public CJActivityProvider(IServiceScopeFactory scopeFactory)
        {
            _scopeFactory = scopeFactory;
        }

        public async ValueTask<IEnumerable<ActivityDescriptor>> GetDescriptorsAsync(CancellationToken cancellationToken = default)
        {
            // 直读 DataDbContext（2026-12-31 修复，见《CJPlug流程活动描述符改直读库修复方案-20261231》）：
            //   原先走 MainApiClient.GetPlugs() → HTTP 自调用 GET /api/plug/getPlugs，而本方法会被 Elsa 的
            //   启动任务链在 **Kestrel 开始监听之前**调用 ⇒ 自调用必 Connection refused，只能降级为空集，
            //   等 Studio 带 Refresh=true 请求来才补注册。窗口期内（服务刚重启、没人开过流程编辑器）任何
            //   工作流执行都会因引擎缺 CJ 活动描述符而 ActivityNotFoundException → 500。
            //   改直读本地库后，启动期即可取到插头，不再依赖自调用；启动次序已实证：
            //   CJCore 自动迁移 + 种子完成后 Elsa 才填充描述符，故「全新库首启 + 存量库重启」都能读到表。
            List<PlugEntity> AllPlugs;
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetService<DataDbContext>();
                if (db is null)
                {
                    Console.WriteLine("[Elsa] ⚠ CJActivityProvider 未取到 DataDbContext（宿主未注册数据底座），本次不提供 CJ 插头描述符");
                    return Array.Empty<ActivityDescriptor>();
                }

                // 与旧 HTTP 路径等价：原 PlugManageService.GetAllPlugsAsync = Set<Plug>().Include(PlugVariables).ToListAsync()。
                // 描述符只读 Plug 的标量列 + PlugSettingsJson（GetPlugSettings），不需要 PlugVariables ⇒ 不 Include + AsNoTracking。
                AllPlugs = await db.Set<PlugEntity>().AsNoTracking().ToListAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[Elsa] ⚠ CJActivityProvider 直读插头失败，本次不提供 CJ 插头描述符（不影响引擎内置活动；" +
                                  $"Studio 下次带 Refresh=true 请求时会自然重取）：{ex.Message}");
                return Array.Empty<ActivityDescriptor>();
            }

            if (AllPlugs == null)
            {
                Console.WriteLine("[Elsa] ⚠ CJActivityProvider 取到的插头列表为 null，本次不提供 CJ 插头描述符");
                return Array.Empty<ActivityDescriptor>();
            }
            //获取用户创建的源插头
            //var RootPlugs = AllPlugs.Where(t => t.IsRootPlug || t.IsSystemInitPlug || t.IsProcessToPlug).ToList();
            var RootPlugs = AllPlugs.Where(
                t => t.CreateType == PlugCreateTypeEnum.RootPlug.ToString() ||
                t.CreateType == PlugCreateTypeEnum.RootAdminPlug.ToString() ||
                t.CreateType == PlugCreateTypeEnum.SystemInitPlug.ToString() ||
                t.CreateType == PlugCreateTypeEnum.ProcessToPlug.ToString() ||
                t.CreateType == PlugCreateTypeEnum.新建流程.ToString() 
            ).ToList();

            var activities = RootPlugs.Select(x =>
            {
                Console.WriteLine($"{x.Name}(category:{x.Category})(type:{x.PlugTypeKey})(group:{x.GroupName})(show:{x.ShowInPlugLibrary})");
                var fullTypeName = $"{x.Name}";
                var outcomes = x.GetPlugSettings()?.GetSetting(PlugSettingKey.Outcomes.ToString());
                var ports = new List<Port>();
                if (!string.IsNullOrEmpty(outcomes))
                {
                    var outcomeList = outcomes.Split("|");
                    foreach (var o in outcomeList)
                    {
                        ports.Add(new Port() {Name=o, DisplayName = o, Type = PortType.Flow, IsBrowsable = true });
                    }
                }
                
                return new ActivityDescriptor
                {
                    TypeName =  x.PlugTypeKey ?? x.Name ?? string.Empty,
                    Name = $"{x.Name}",
                    Namespace = "CJ",
                    DisplayName = $"{x.Name}",
                    Category = x.GroupName??"",
                    Description = $"[DefinitionId:{x.DefinitionId}]插头描述："+x.Description,
                    Ports = ports,
                    IsBrowsable = x.ShowInPlugLibrary,
                    IsContainer=x.IsContainerPlug,
                    Constructor = context =>
                    {
                        //var activity = activityFactory.CreateActivity<CommonCorePlugActivity>(context);
                        var activity = context.CreateActivity<CommonCorePlugActivity>();
                        return activity;
                    }
                };
            }).ToList();

            return activities;
        }

    }
}
