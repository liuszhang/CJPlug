using System.Collections.Generic;

namespace CJ.Plug.Models.AppPublish
{
    /// <summary>
    /// 独立应用发布包型（《（进行中）CJPlug流程发布独立应用方案-20261231》D1/D2/D5）。
    /// </summary>
    public static class AppPackageModes
    {
        /// <summary>完整包：自带引擎，脱机单机运行，只有这一个流程。</summary>
        public const string Full = "full";

        /// <summary>轻量包：纯瘦客户端，连服务端引擎运行。</summary>
        public const string Lite = "lite";
    }

    /// <summary>
    /// 应用清单 app.manifest.json（方案 §3.2）。
    /// ⚠ 字段名/语义由 壳 / 宿主 / 发布 API 三方共用；壳 CJ.Plug.ExecuteApp 只读
    ///   <c>mode</c> / <c>serviceUrl</c> / <c>processDefinitionId</c> / <c>appName</c>，不引用本类型（壳体量约束）。
    /// </summary>
    public class AppManifest
    {
        public int ManifestVersion { get; set; } = 1;

        /// <summary>full | lite</summary>
        public string Mode { get; set; } = AppPackageModes.Lite;

        public string AppId { get; set; } = string.Empty;

        public string AppName { get; set; } = string.Empty;

        /// <summary>应用包版本（发布人填写，不自动递增）；轻量包记 null（D9=I1 轻量包跟随服务端）。</summary>
        public string? Version { get; set; }

        public string? Icon { get; set; }

        public string ProcessDefinitionId { get; set; } = string.Empty;

        /// <summary>完整包：发布时流程快照内容哈希（钉死判据）；轻量包为 null。</summary>
        public string? ProcessSnapshotHash { get; set; }

        /// <summary>轻量包：服务端地址（不含尾斜杠）。</summary>
        public string? ServiceUrl { get; set; }

        /// <summary>完整包：本机宿主端口（固定 5066）。</summary>
        public int? Port { get; set; }

        /// <summary>完整包：数据根（相对包目录）。</summary>
        public string? DataRoot { get; set; }

        public string? PublishedAt { get; set; }

        public string? PublishedBy { get; set; }

        /// <summary>完整包：应用模式模块白名单（C1 只留执行面）。</summary>
        public string[]? Modules { get; set; }

        /// <summary>完整包：依赖闭包摘要（B2）。</summary>
        public AppClosureSummary? Closure { get; set; }
    }

    /// <summary>依赖闭包摘要（仅完整包使用，M2 起填充）。</summary>
    public class AppClosureSummary
    {
        public int PlugCount { get; set; }

        public int ToolCount { get; set; }

        public int FileCount { get; set; }

        /// <summary>闭包是否含图站类插件（CMD/NX/Catia 等）—— 决定包内是否带同机工位。</summary>
        public bool NeedsStation { get; set; }

        public string[]? PlugTypes { get; set; }
    }

    /// <summary>发布请求（H1：流程管理列表「发布为独立应用」弹窗提交）。</summary>
    public class AppPublishRequest
    {
        /// <summary>流程表主键（ProcessManageList 行 Id）。</summary>
        public int ProcessId { get; set; }

        /// <summary>full | lite。</summary>
        public string Mode { get; set; } = AppPackageModes.Lite;

        public string? AppName { get; set; }

        public string? Version { get; set; }

        /// <summary>输出目录；空 = 配置 AppPublish:OutputDir → 数据根/AppPublish。</summary>
        public string? OutputDir { get; set; }

        /// <summary>轻量包服务端地址；空 = 配置 ApiBaseUrl → GlobalData.MainApiServer。</summary>
        public string? ServiceUrl { get; set; }

        /// <summary>完整包：初始管理员密码（必填；写入包内 appsettings 的 ThreeRoleAdmin:AdminPassword/DefaultPassword）。</summary>
        public string? InitialAdminPassword { get; set; }

        /// <summary>发布人（端点按当前登录身份填）。</summary>
        public string? PublishedBy { get; set; }
    }

    /// <summary>发布结果（HTTP 200 返回，Success=false 时 Message 为可读原因）。</summary>
    public class AppPublishResult
    {
        public bool Success { get; set; }

        public string? Message { get; set; }

        public string? ZipPath { get; set; }

        public long SizeBytes { get; set; }

        public string? Sha256 { get; set; }

        public List<string> Warnings { get; set; } = new();
    }

    /// <summary>
    /// 闭包校验预览（M2-A，`POST /api/app-publish/preview`）：只收集与校验，不写包。
    /// 口径按 PDZ：流程节点配置在 Design PDZ（`PlugDataZones.Type=Desi`）的 `PlugDatas` / `PDZVariable` 里，
    /// 不在 `Plugs` 表（见方案 §11「M2 前置勘察」）。
    /// </summary>
    public class AppClosurePreview
    {
        public bool Success { get; set; }

        public string? Message { get; set; }

        public string? ProcessDefinitionId { get; set; }

        public string? ProcessName { get; set; }

        /// <summary>命中的设计 PDZ（`PlugDataZones.PDZId`，形如 admin&lt;DefId&gt;Desi）。</summary>
        public string? DesignPdzId { get; set; }

        public int NodeCount { get; set; }

        public int PlugDataCount { get; set; }

        public int PdzVariableCount { get; set; }

        public int ProcessVariableCount { get; set; }

        /// <summary>流程图节点引用的插件类型（activities[].type 去重）。</summary>
        public List<string> PlugTypes { get; set; } = new();

        /// <summary>流程图节点在 Design PDZ 的 PlugDatas 里找不到的 PlugDefinitionId。</summary>
        public List<string> MissingNodePlugDatas { get; set; } = new();

        /// <summary>Plugs 表（系统插头模板）里查不到对应 PlugTypeKey 的节点类型。</summary>
        public List<string> UnknownPlugTypes { get; set; } = new();

        /// <summary>闭包是否含图站类插件（StationPlugExecuteService）—— 决定完整包是否带同机工位。</summary>
        public bool NeedsStation { get; set; }

        /// <summary>命中的 Tools 工具名（ToolName@ToolVersion）。</summary>
        public List<string> ToolNames { get; set; } = new();

        public List<string> Errors { get; set; } = new();

        public List<string> Warnings { get; set; } = new();
    }

    /// <summary>
    /// 完整包种子（`Data/_seed/seed.json`，M2-B 产出 / M3 首次启动导入）。
    /// 载荷是 CJPlug 库行（Process / 设计 PDZ / PlugDatas / PDZVariable / Tools）的 JSON 快照；
    /// 导入方（M3）逐表反序列化写回独立库。Elsa 定义不需要种子（执行前由 Plug.ToActivityJson() 重建，见方案 §10 Q3）。
    /// </summary>
    public class AppSeed
    {
        public int SeedVersion { get; set; } = 1;

        public string AppId { get; set; } = string.Empty;

        public string AppName { get; set; } = string.Empty;

        public string Version { get; set; } = string.Empty;

        public string ProcessDefinitionId { get; set; } = string.Empty;

        public string? DesignPdzId { get; set; }

        public string? SnapshotHash { get; set; }

        public string? CreatedAt { get; set; }

        /// <summary>Process 行（含 PlugVariables）。</summary>
        public object? Process { get; set; }

        /// <summary>设计 PDZ 行（PlugDataZones）。</summary>
        public object? DesignZone { get; set; }

        /// <summary>设计 PDZ 下的 PlugDatas（节点配置）。</summary>
        public List<object> PlugDatas { get; set; } = new();

        /// <summary>设计 PDZ 下的 PDZVariable（参数模板）。</summary>
        public List<object> PdzVariables { get; set; } = new();

        /// <summary>相关 Tools（M3 补齐；当前为空）。</summary>
        public List<object> Tools { get; set; } = new();

        /// <summary>同机工位行（Stations，M3-3：needsStation=true 时写入 <c>http://127.0.0.1:7660</c> 一行）。</summary>
        public List<object> Stations { get; set; } = new();

        /// <summary>文件资产登记行（FileInformations，M3-4：按 FileUploadPath 前缀=设计 PDZ 的 WorkPath 收）。</summary>
        public List<object> Files { get; set; } = new();

        public List<string> PlugTypes { get; set; } = new();
    }
}
