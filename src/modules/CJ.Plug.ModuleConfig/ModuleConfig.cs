using CJ.Plug.AuditApi;
using CJ.Plug.GuacamoleApi;
using CJ.Plug.GuacamoleUI;
using CJ.Plug.HomePage;
using CJ.Plug.Models.Contracts;
using CJ.Plug.Models.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace CJ.Plug.ModuleConfig
{
    public static class ModuleConfig
    {
        //配置各模块前端页面控件和Apiclient的服务注入
        public static IServiceCollection ConfigModulePageServices(this IServiceCollection services)
        {
            services.AddHomePageModuleServices();
            services.AddProcessManagePageModuleServices();
            services.AddJobManagePageModuleServices();
            services.AddTASPageModuleServices();
            services.AddStationManageModuleServices();
            services.AddToolResourceModuleServices();
            services.AddPlugMarketPageModuleServices();
            services.AddPlugExecutePageModuleServices();
            services.AddProcessEditPageModuleServices();
            services.AddPDZManagePageModuleServices();
            services.AddFileManagePageModuleServices();

            services.AddAIModuleServices();
            services.AddUnitTestPageModuleServices();

            services.AddRelationManagePageModuleServices();

            // ── P5.6 终态：旧身份四模块（Login / UserManage / Auth / Audit UI）已物理删除 ──
            // 删除范围（13 个项目，git 可恢复）：
            //   LoginModule/{CJ.Plug.Login, LoginApis, LoginPages, LoginApiClient}
            //   UserManageModule/{CJ.Plug.UserManage, UserManageApi, UserManageApiClient, UserManageModels}
            //   AuthModule/{AuthApi, AuthUI, AuthApiClient, AuthModels}
            //   AuditModule/CJ.Plug.AuditUI
            // 保留：AuditApi（/api/audit/log 写入端点）+ AuditModels（AuditOperationType/AuditModule 枚举
            //       + CreateAuditLogRequest 契约）—— 业务侧 299 处 AuditLogHelper 调用依赖它，
            //       删掉会让每条业务操作打一条"审计日志记录失败"告警，成为新的日志刷屏源。
            //       审计数据迁移到三员审计库（main_audit.db）单独立项。
            // 接管方：CJCore.Modules.ThreeRoleAdmin（三员分权）+ PersonalCenter。
            services.AddMCPToolsModuleServices();
            services.AddSkillsModuleServices();

            // 独立应用发布（H1：流程 → 独立应用 zip）。《（进行中）CJPlug流程发布独立应用方案-20261231》
            services.AddAppPublishModuleApiServices();

            // Guacamole 远程桌面模块
            services.AddGuacamoleUIPageServices();

            // LLM 配置已归一到 CJCore /llm-config（AddCJCoreLLM），旧 CJ.Plug.LlmConfig UI 退役。

            // ── P7.1a（2026-10-30）：CJPlug 私有系统配置模块已退役 ──
            // 页面写侧早已由 CJCore 通用配置页 /system-config 接管（P7.1）；
            // 本批把剩余的读侧（ToolExecuteService 经 /api/systemconfig/*）也换到
            // IRemoteViewModeProvider（宿主实现见 HostWebServer/SystemConfig/CJCoreRemoteViewModeProvider）。
            // 删掉的是整个 SystemConfigModule 目录（页面 / Api / ApiClient / Model 四个项目）与 SystemConfigItems 表。

            // CJPlug 单独授权功能已全删：/LicenseManage、UnlockDialog、升级弹窗与码支付订单均退役；
            // 设备许可唯一真源 = CJCore AddCJCoreLicense（匿名 /license 页 + /api/license/*）。

            return services;
        }

        //配置各模块Api所需服务注入
        public static IServiceCollection ConfigModuleApiServices(this IServiceCollection services)
        {
            // 注册基础服务（泛型服务）
            services.AddScoped(typeof(IBaseRepositoryService<,>), typeof(BaseRepositoryService<,>));

            services.AddProcessManageModuleApiServices();
            services.AddJobManageModuleApiServices();
            services.AddStationManageApiServices();
            services.AddToolResourceApiServices();
            services.AddTASModuleApiServices();
            services.AddPDZManageModuleApiServices();
            services.AddPlugExecuteModuleApiServices();
            services.AddFileManageModuleApiServices();
            services.AddRelationManageModuleApiServices();
            services.AddPlugMarketModuleApiServices();
            services.AddToExternalModuleApiServices();
            services.AddMCPToolsApiServices();
            services.AddSkillsApiServices();

            // 审计管理模块API（端点保留：业务侧 299 处 AuditLogHelper 调用写 /api/audit/log）
            services.AddAuditModuleApiServices();

            // Guacamole 远程桌面模块API
            services.AddGuacamoleApiServices();

            // 旧 Licenses 表纯建模登记（冻结只读、不读写数据）：
            // ⚠ 5066 宿主实际调用的是本方法 ConfigModuleApiServices()，不是 ConfigModuleDbConfigServices()；
            //   登记必须落在这里，否则自动迁移判删表并归档为 _dropped_Licenses_*。
            services.AddSingleton<IModuleBusinessDbConfig, LegacyLicenseTableDbConfig>();

            // 旧 LLM 配置模块 API / 适配层 / 种子已彻底清理 —— 真源统一为 CJCore AddCJCoreLLM（LLM_* 表）。
            //   ⚠ 但历史四表（LlmProviders/LlmModelConfigs/McpServerConfigs/McpConfigPaths）必须保留
            //   模型登记（与 ConfigModuleDbConfigServices 同集合），否则独立宿主 5066 的 DataDbContext
            //   模型缺表 ⇒ 自动迁移判「模型整体回退」⇒ 批量归档闸门 fail-fast、服务起不来。
            services.AddSingleton<IModuleBusinessDbConfig, CJ.Plug.LlmConfigModel.DbContext.LlmConfigDbConfig>();

            return services;
        }

        /// <summary>
        /// 只注册业务模块的 <c>IModuleBusinessDbConfig</c>（建模用），<b>不</b>注册端点/API 客户端/UI 服务。
        /// </summary>
        /// <remarks>
        /// <b>为什么单独拆一个方法</b>（2026-10-30）：HostWebServer（5066，Elsa 引擎宿主）与 ApiServer（8687）
        /// 共用同一个 <c>main.db</c> 与同一份 <c>__CjModelSnapshot</c>。CJCore 自动迁移按「模型 vs 实际库」diff，
        /// 因此两个宿主的 <c>DataDbContext</c> <b>模型集必须一致</b>，否则后启动的「小模型」宿主会判定
        /// 「模型整体回退」要删表 ⇒ fail-fast ⇒ 5066 起不来。
        /// 但直接调 <see cref="ConfigModuleApiServices"/> 会把各模块的 API 客户端也带进
        /// 5066，页面组件随即通过 HttpClient <b>自调用 localhost:5066</b>，连接不释放而累积（实测 17677 条
        /// ESTABLISHED）⇒ WSAENOBUFS(10055) ⇒ 服务事实上不可用。建模只需要 DbConfig，故只注册这一部分。
        /// </remarks>
        public static IServiceCollection ConfigModuleDbConfigServices(this IServiceCollection services)
        {
            services.AddSingleton<IModuleBusinessDbConfig, CJ.Plug.AuditApi.DbContext.AuditModuleDbConfig>();
            services.AddSingleton<IModuleBusinessDbConfig, CJ.Plug.FileManageApi.DbContext.FileModuleDbConfig>();
            services.AddSingleton<IModuleBusinessDbConfig, CJ.Plug.JobManageApi.DbContext.JobModuleDbConfig>();
            // 旧 Licenses 表冻结只读（纯建模登记防批量归档闸门，运行期不读写旧 AES 码）。
            services.AddSingleton<IModuleBusinessDbConfig, LegacyLicenseTableDbConfig>();
            // 历史表冻结只读（Phase 0 后运行期不再写入）：保留模型登记以免自动迁移把旧 LlmProviders 等表归档。
            services.AddSingleton<IModuleBusinessDbConfig, CJ.Plug.LlmConfigModel.DbContext.LlmConfigDbConfig>();
            services.AddSingleton<IModuleBusinessDbConfig, CJ.Plug.MCPToolsManageApi.DbContext.MCPToolsManageDbConfig>();
            services.AddSingleton<IModuleBusinessDbConfig, CJ.Plug.PDZModels.DbContext.PDZModuleDbConfig>();
            services.AddSingleton<IModuleBusinessDbConfig, PlugMarketModuleDbConfig>();   // 该类型无命名空间（全局）
            services.AddSingleton<IModuleBusinessDbConfig, CJ.Plug.ProcessManageApi.DbContext.ProcessManageModuleDbConfig>();
            services.AddSingleton<IModuleBusinessDbConfig, CJ.Plug.RelationApi.DbContext.RelationModuleDbConfig>();
            services.AddSingleton<IModuleBusinessDbConfig, CJ.Plug.SkillsManageApi.SkillsManageDbConfig>();
            services.AddSingleton<IModuleBusinessDbConfig, CJ.Plug.StationManageApi.DbContext.StationManageDbConfig>();
            services.AddSingleton<IModuleBusinessDbConfig, CJ.Plug.ToolActionSettingApi.DbContext.TASModuleDbConfig>();
            services.AddSingleton<IModuleBusinessDbConfig, CJ.Plug.ToolResourceApi.DbContext.ToolResourceDbConfig>();

            return services;
        }

        //配置各模块Api注入
        public static IApplicationBuilder ConfigModuleApis(this IApplicationBuilder app)
        {
            app.AddProcessManageModuleApi();
            app.AddJobManageModuleApi();
            app.AddStationManageApi();
            app.AddToolResourceApi();
            app.AddTASModuleApi();
            app.AddPDZManageModuleApi();
            app.AddPlugExecuteModuleApi();
            app.AddFileManageModuleApi();
            app.AddRelationManageModuleApi();
            app.AddPlugMarketModuleApi();
            app.AddToExternalModuleApi();
            app.AddMCPToolsApi();
            app.AddSkillsApi();

            // 独立应用发布端点（/api/app-publish）
            app.AddAppPublishModuleApi();

            // 审计管理模块API（端点保留，见 ConfigModuleApiServices 注释）
            app.AddAuditModuleApi();

            // Guacamole 远程桌面模块API
            app.AddGuacamoleApi();

            // 设备许可端点 /license 与 /api/license/* 由 CJCore MapCJCoreLicense() 唯一映射。

            // Phase 0（B2）：旧 /api/llm 端点已退役（与 CJCore LLMConfigApi 同路由同名会冲突），
            //   CJPlug 页面经进程内适配层直读 CJCore LLM_* 表。

            return app;
        }

    }
}
