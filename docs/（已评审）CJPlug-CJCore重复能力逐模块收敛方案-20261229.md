# CJPlug ↔ CJCore 重复能力逐模块收敛方案（B：按模块逐站收敛）

> 状态：**已评审**（总方案；**S1 已实施并实测收口**，S2~S6 待逐站立项，故状态前缀保持「已评审」不整体翻「已完成」）
> 决策沿革：2026-12-29 彦祖先拍板第 3 节 **A**，随后追加决策：**删除 CJPlug 单独的授权功能，只保留 CJCore 的许可功能**（§2.7），覆盖本文 §2.2~§2.6 中「码支付独立保留 / 桌面端最小改动」的旧口径；最终落地与验收以 **§2.7 + §5** 为准。
> 日期：2026-12-29　范围：`CJPlug/src`、`CJPlug/docs`、许可中心 `cjplug` 画像
> 前置：《（已完成）CJPlug旧LLM代码彻底清理方案-20261229.md》《（已完成）CJPlug-Agent配置中心与场景Agent化方案-20261229.md》
> 铁律：不 commit / 不 push；不放行 `CJ_MASS_ARCHIVE_ALLOW`；现场动手前停服并备份 `main.db` 三件套（含 WAL）；面向用户的路径一律显式决策

## 1. 结论与总路线

上一轮 LLM/Agent 收口之后，取证确认 **8 项「CJCore 已有、CJPlug 自建」的真重复** + **5 处零调用死重复**。
用户选择 B：按模块逐站收敛。顺序按「运行期风险从高到低、耦合面从小到大」排，一站一评审、一站一验收，**每站只推一个决策点**：

| 站 | 重复能力 | CJCore 接管点 | 核心风险 | 状态 |
|---|---|---|---|---|
| S1 | **许可证** | `AddCJCoreLicense` / `MapCJCoreLicense` / `UseCJCoreLicense` | `/api/license/status` 路由冲突；旧 AES 授权码不兼容；按 §2.7 全删 CJPlug 单独授权与码支付 | **已完成**（§2.7 + §5，V1~V8 实测全绿） |
| S2 | **种子执行** | `SeedEngine` / `ISeedDataProvider`（唯一播种通道） | 双轨播种绕过账本；`ToolSeedDataProvider` 注册旧接口 | 待 S1 验收后立项 |
| S3 | **审计写入** | `AuditDbContext`（`Framework_AuditLogs`） | 旧 `TRA_AuditLogs` 与 CJCore 审计库割裂，261 处 `AuditLog` 上报 | 待 S2 验收后立项 |
| S4 | **文件管理 CRUD** | `IFileManagerService` | 保留工具下载/base64/URL 上传等业务扩展 | 待 S3 验收后立项 |
| S5 | **日志收集与抽屉** | `CoreLog.GlobalLogCollector` / `Modules.Log` | `SignalRLogSink` 兼发 10 类业务事件，须拆分不可整删 | 待 S4 验收后立项 |
| S6 | **SignalR 连接管理 + Skills + FileParser** | `ISignalRConnectionManager` / `SkillRegistry` / `IFileParser` | 需要把业务事件、DB Skill 真源、向量摄入逐一对齐 | 待 S5 验收后立项 |
| S0（随手清） | 5 处零调用死重复 | 已有 CJCore 等价 | 无运行期消费点 | 可并入任一站的摘除清单，需单列变更表 |

> 边界声明：`InternalApiKey*`、`ModuleApiGate`、`EventAggregator`、工位机协议栈为 CJPlug 独有（CJCore 无等价）；`IModule`/`ModuleBase`/`IModuleDbConfig` 已继承 CJCore；`PlugSystemConfigStore` 是 SystemConfig 适配器；Agent 配置中心与审批是基于 CJCore 抽象的宿主实现 —— 均**不列入重复清理**。

---

## 2. S1：许可证收敛详细方案（首轮评审与执行记录）

> 【口径覆盖提示】§2.2~§2.6 记录 S1 首轮 A 方案（许可归一 + 码支付独立保留 + 桌面端最小改动）的评审与执行过程；2026-12-29 追加决策 §2.7 已改为「CJPlug 单独授权功能全量删除，只保留 CJCore 许可」。下文凡与 §2.7 冲突处一律以 §2.7 与 §5 为准，不得按旧口径恢复任何 CJPlug 侧授权代码。

### 2.1 取证台账

| 维度 | CJCore 已有（`CJCore/src/Modules/License`） | CJPlug 自建（`CJPlug/src/modules/LicenseModule`） |
|---|---|---|
| 签发/校验 | `LicenseCrypto` 非对称签名、`LicenseDocumentCodec`、`LicensePublicKeySet.Embedded` | `LicenseSigner.cs`：AES-256-CBC + **硬编码密钥** `AES_KEY_HEX`，解密成功即通过 |
| 状态/门禁 | `ILicenseState`/`LicenseState`、`ILicenseGate`/`LicenseGate`、`LicenseGuardMiddleware`、`LicenseQuotaService`、`LicenseImportService` | `LicenseService.cs`（520 行）：内存缓存 + DB `%APPDATA%\CJ.Plug\license.dat` 双持久化，**无任何门禁** |
| 机器绑定 | `MachineFingerprint`（Abstractions）+ `LicenseRequestCode` + `install.id` | `MachineFingerprint.cs`（82 行，仅自身文件命中，零调用） |
| 端点 | `MapCJCoreLicense`：`/license`、`/api/license/{status,public-status,request-code,import}` | `MapLicenseApi`：`/api/license/{status,activate,revoke,generate,upgrade/*}`，`ModuleConfig.cs:162` 注册 |
| 画像 | `ILicenseProductProfile`（JSON 嵌入资源，单一真源） | 无，许可只有 `Licensee` + `CodeExpiresAt` 两个维度 |
| 接入范例 | `CJOntology.Web/Composition/LicenseComposition.cs` + `HostPipelineComposition.cs:228` | `WebHostStartup.cs` 零 `AddCJCoreLicense` / 零 `UseCJCoreLicense` |

**硬冲突（必须同批改）**：

1. **路由撞车**：CJCore `LicenseEndpoints.cs:28` 与 CJPlug `LicenseApi.cs:18` 都映射 `GET /api/license/status`。启用 CJCore 时旧端点必须同步摘除，否则后注册者覆盖前者，判活会出现「假 200」。
2. **内部密钥闸门**：`Shell/InternalApiKeyGate.cs:179` 的 `IsExcludedFromGate` 不含 `/api/license`。`EnforceWrite` 下 `POST /api/license/import` 会 401 ⇒ 重演 CJOntology「许可无效 → 导不进许可」死锁。必须把 `/api/license` 加入排除表。
3. **白名单顺序**：`LicenseGuardMiddleware` 必须插在 `UseAuthorization()` 之后、端点映射之前（参照 CJOntology `HostPipelineComposition.cs:228`）；默认白名单已含 `/api/license`、`/_blazor`、`/three-role/account/login` 等，CJPlug 需额外核对 `/api/plug/executeMcpTool`、`/mainHub`、`/api/dispatch/*` 的受限语义。
4. **现场旧授权码**：只读查询 `CJPlug/Data/main.db` 的 `Licenses` 表 = **1 条**真实记录（`Licensee='123'`，`IssuedAt=2026-10-31`，永久有效，AES 旧密钥签发）。切到 CJCore 后该码**无法被 `LicenseImportService` 验证**。
5. **许可中心侧**：本机与仓库内 `license-profiles/` 只有 `cjontology.json`，无 `cjplug` 画像；ECS 5089 名册（记忆记载真源 `C:\CJ\LicenseCenter\5089\appsettings.Production.json`）未在本机取证，需远程核实后新增 `cjplug` 产品条目。

### 2.2 消费面（首轮评估；已按 §2.7 全部退役）

> 本节三行原为首轮 A 方案的「保留」判断；§2.7 追加决策后，三处均已物理删除，CJPlug 侧不再有任何许可消费点，唯一入口 = CJCore `/license` 与 `/api/license/*`。

| 消费点 | 依赖（首轮） | 首轮判断 → 最终处置（§2.7） |
|---|---|---|
| `LicenseUI/Pages/LicenseManage.razor`（`/LicenseManage`，菜单键 `plug-license`） | `ILicenseApiClient` 5 个方法 | 可退役 → **已随 `CJ.Plug.LicenseUI` 整项目删除** |
| `LicenseUI/Pages/UnlockDialog.razor` | `ILicenseApiClient.ActivateAsync` | 可退役 → **已随 `CJ.Plug.LicenseUI` 整项目删除**；导入改走 CJCore `/api/license/import` |
| `Desktop/ViewModels/UpgradeViewModel.cs` + `App.xaml.cs:36,59` | `ILicenseApiClient` 状态检查 + 码支付升级订单 | 首轮判「必须保留」→ **已按 §2.7 覆盖并全删**（含 `UpgradeDialog`、`upgrade-qrcode.png`、菜单按钮、启动检查） |

### 2.3 迁移设计（首轮 A：许可校验归一 + 码支付独立保留；已被 §2.7 覆盖）

| 块 | 处置 | 落地要点 |
|---|---|---|
| 许可校验/导入 | **切 CJCore** | `WebHostStartup.cs` 注册 `ILicenseProductProfile` + `AddCJCoreLicense(options => ProductCode="cjplug", DataRoot=Data:Root, Enforcement=Restricted(生产)/WatermarkOnly(开发), GraceDays=15, EnableHotReload=true)`；`MapPlugWebHost` 调 `app.MapCJCoreLicense()`；`UseCJCoreLicense()` 插在授权之后 |
| 产品画像 | **新增 `cjplug.json`（等价迁移全开基线）** | 放 `HostWebServer/Licensing/license-profiles/cjplug.json`，EmbeddedResource 进宿主程序集，并由 `CJSuite.Pack` / `CJCore.LicenseCenter.Web` 链接同一文件（单一真源）。`allModules` 取源码自证的 `ModuleAccess`/菜单业务键；`editions` 仅一个 `full`（全模块、`scenePacks=[]`、`limits={}`），语义 = 全开/不限，**严格等价现场旧永久授权的实测范围**，不编造商务档位与容量数字。商务档位/容量口径由产品侧给真源后追加，不属本方案拍板 |
| 码支付升级 | **首轮：拆为独立业务服务；最终：全删（§2.7）** | 首轮曾抽出 `PlugUpgradeOrderService` 与 `/api/license/upgrade/*`；§2.7 已整目录删除 `CJPlug/src/modules/LicenseModule`，码支付升级端点与订单服务一并退役，不再保留全自动申领闭环 |
| 旧 AES 数据 | **冻结只读（模型位置按 §2.7 更正）** | `Licenses` 表模型**必须保留**以防自动迁移判删表 ⇒ `MASS-ARCHIVE-BLOCKED` fail-fast；首轮放在 `LicenseModuleDbConfig.cs`，最终挪至 `modules/CJ.Plug.ModuleConfig/LegacyLicenseTableDbConfig.cs` 并登记在实际生效的 `ConfigModuleApiServices()`（非从未被调用的 `ConfigModuleDbConfigServices()`）；旧行不删除、不迁移 |
| 桌面端 | **首轮：HTTP 适配；最终：授权/升级逻辑全删（§2.7）** | 首轮曾计划保留 3 方法 `ILicenseApiClient`；§2.7 已删 `UpgradeViewModel`、`UpgradeDialog.xaml(.cs)`、`upgrade-qrcode.png`、菜单升级按钮、`App.xaml.cs`/`MainViewModel.cs` 授权检查，并摘除 4 业务页×4 个 csproj 的 `ILicenseApiClient` 依赖 |

### 2.4 变更清单（S1 首轮 A 口径执行记录；最终删除清单与构建冒烟见 §2.7 / §5）

**新增 / 改写**
| 文件 | 变更 |
|---|---|
| `HostWebServer/Licensing/license-profiles/cjplug.json` | 新增产品画像（等价迁移全开基线，单一真源） |
| `HostWebServer/Licensing/PlugLicenseProfile.cs` | 新增 `ILicenseProductProfile` 嵌入资源加载 |
| `HostWebServer/CJ.Plug.HostWebServer.csproj` | 嵌入画像 JSON + 引用 `CJCore.Modules.License` |
| `Server/CJPlug.Server/Program.cs` | `UseCJCoreLicense()` 插在授权之后；引用 `CJCore.Modules.License` |
| `WebHostStartup.cs` | `AddSingleton<ILicenseProductProfile, PlugLicenseProfile>()` + `AddCJCoreLicense(...)` + `MapCJCoreLicense()` |
| `Shell/InternalApiKeyGate.cs` | `IsExcludedFromGate` 追加 `/api/license` |
| `ModuleConfig.cs` / `CJ.Plug.ModuleConfig.csproj` | 摘 3 条旧注册与 `LicenseUI` 引用；保留 `LicenseModuleDbConfig` 建模；顺手摘上一轮遗留的悬空引用 `CJ.Plug.LlmConfig` |
| `CJ.Plug-Aspire.sln` | 删 `CJ.Plug.LicenseUI` 项目及 14 行配置 |
| `LicenseApi/ServiceCollectionExtensions.cs` | 改 `AddPlugUpgradeOrderServices()` / `AddPlugUpgradeOrderApi()`（`AddHttpClient` Typed client） |
| `LicenseApi/Apis/LicenseApi.cs` | 仅留 `/api/license/upgrade/{create,status,pay-callback}`，注入 `IPlugUpgradeOrderService` |
| `LicenseApi/Services/PlugUpgradeOrderService.cs` | 新增独立订单服务（从旧 `LicenseService.cs` 抽出支付逻辑，不签发许可） |
| `LicenseApi/DbContext/LicenseModuleDbConfig.cs` | 加冻结只读注释，模型与表名不变 |
| `LicenseApiClient/LicenseApiClient.cs` | 缩为 3 方法；`GetStatusAsync` 改读 CJCore `/api/license/status` 并映射 `IsAuthorized → IsActivated` |
| `LicenseModels/Models/LicenseDtos.cs` | 删旧激活/生成 DTO，仅留状态与订单 DTO |
| `CJSuite.Pack.csproj`、`CJCore.LicenseCenter.Web.csproj` | 链接 `cjplug.json` 同一文件（打包工具/签发中心/运行时单一真源） |

**物理删除**
- `LicenseModule/CJ.Plug.LicenseUI/`（整项目：`LicenseManage.razor`、`UnlockDialog.razor`、`LicenseManageMenu.cs` 等）
- `LicenseApi/{LicenseSigner.cs,MachineFingerprint.cs,Contracts/ILicenseService.cs,Services/LicenseService.cs}`
- `LicenseModels/Models/{LicenseInfo.cs,LicenseValidationResult.cs}`
- `LicenseApi.csproj` 的 `System.Management` 包引用

**保留（最终口径，§2.7）**
- `modules/CJ.Plug.ModuleConfig/LegacyLicenseTableDbConfig.cs`（含 `LicenseEntity`）：冻结只读，仅建模登记，防迁移闸门；原 `LicenseApi/DbContext/LicenseModuleDbConfig.cs` 已随 `LicenseModule` 整目录删除。
- 上表中的 `LicenseApi` / `LicenseApiClient` / `LicenseModels`、桌面端升级流程与 4 业务页授权判断，均已按 §2.7 物理删除；唯一许可真源 = CJCore `AddCJCoreLicense` / `MapCJCoreLicense` / `UseCJCoreLicense` + `cjplug.json`。

### 2.5 护栏与禁止项

- 禁止在首次接入时启用 `LicenseEnforcementMode.RefuseStart`（默认）⇒ 无许可直接起不来；生产用 `Restricted` 软着陆，开发用 `WatermarkOnly`。
- 禁止把 `/api/license/import`、`/_blazor/negotiate`、`/three-role/account/login` 放进任何拦截路径。
- 禁止直接删除 `Licenses` 表或改 `DataDbContext` 模型集（触发批量归档闸门）。
- 禁止放行 `CJ_MASS_ARCHIVE_ALLOW`，禁止未经授权重启现场 5066 / 7660 或改动 ECS 5089 名册。

### 2.6 验收口径（`--noproxy '*'`）

| # | 判据 | 通过条件 |
|---|---|---|
| V1 | `GET /api/license/status` | 返回 CJCore `LicenseStatusMapper.ToStatus` 的 `LicenseStatusDto`（含 `product`/`isAuthorized`/`modules`/`scenePacks`/`limits`/`enforcement`，**无** `entitlement` 字段），**不是**旧 `IsActivated` 结构；断言正文，不看 200 |
| V2 | `GET /license` | 返回 CJCore 自包含 HTML（含「许可授权」+ `.lic` 导入表单） |
| V3 | `GET /api/license/request-code` | 返回 `LicenseRequestCode`（含 `product=cjplug` + 机器指纹） |
| V4 | `POST /api/license/import`（无内部密钥） | `EnforceWrite` 下不被 `internal-key-required` 401 拦掉；无效内容返回 `ok=false` |
| V5 | 未授权状态登录链路 | `/three-role/login` 可打开、可登录；`/_framework/blazor.web.js` 返回 JS（不是 text/html 假 200） |
| V6 | 旧 `/LicenseManage` 菜单 | 菜单与页面 404 / catch-all（预期退役）；`/api/license/activate` 不再存在 |
| V7 | 数据库 | `Licenses` 表存在；旧 AES 行完整保存在 `_dropped_Licenses_20261229091038`（1 行，未擅自搬迁）；新许可落 `<DataRoot>/license/license.lic`；`MASS-ARCHIVE-BLOCKED` 日志 0 条。⚠ 2026-12-29 实测首次起服因 `AddPlugUpgradeOrderServices()` 漏登记 `LicenseModuleDbConfig`，迁移引擎曾归档 `Licenses`；补回登记后活表已重建（0 行），无二次归档 |
| V8 | 旧授权与码支付退役（2026-12-29 §2.7 更新） | `/api/license/upgrade/*` 返回 404/catch-all；桌面端无升级按钮与弹窗；`CJ.Plug.License*` 程序集不在宿主产物中；业务页不再调用 `ILicenseApiClient`；`/license` 与 `/api/license/*` 由 CJCore 唯一提供 |

## 3. S1 首轮待决点（已关闭：拍板 A，后由 §2.7 覆盖）

现场原有 1 条旧 AES 永久授权码（`Licensee='123'`）。切换 CJCore 后它所代表的既有授权如何处置：

- **A（首轮推荐，已拍板）**：许可校验与签发全切 CJCore；旧 AES 码作废，由许可中心按 `cjplug` 画像和机器请求码为现有客户重签 `.lic` 并导入；`Licenses` 表模型冻结只读。安全性最高，且与 CJOntology 许可体系一致，代价是需要一次重签动作。其中「码支付升级保留为独立订单服务，支付后自动向许可中心申领并导入新 `.lic`」**已被 §2.7 覆盖为全删**，不再执行。
- **B**：在 CJCore 导入前加一层「旧 AES 码 → 新 `.lic`」兼容桥接（由许可中心侧托管旧密钥）。客户无感，但旧硬编码密钥继续暴露、且与「非对称唯一真源」冲突。
- **C**：S1 暂缓，先做 S2 种子双轨 + S3 审计双库（消除运行期数据分裂），License 留到许可中心 `cjplug` 画像就绪后再切。

## 4. 决策记录与待确认动作

1. ✅ **2026-12-29 彦祖拍板 A**：许可校验与签发全切 CJCore，旧 AES 码作废、`Licenses` 表冻结只读；文档翻转为「（已评审）」进入 S1 本机编码。其中「码支付升级保留为独立订单服务」**已由 §2.7 追加决策覆盖为全删**。
2. ✅ **画像口径（等价迁移基线）**：按源码自证模块键 + 单一 `full` 档（全开/不限）落地，与现场旧永久授权等价；不编造商务档位与容量数字。产品侧若要 standard/pro/enterprise 与容量限制，给真源后追加 `editions` 即可（画像为单一真源，运行时与打包工具同读）。
3. ✅ **2026-12-29 彦祖拍板 A（远程切换）**：已远程投放 `cjplug.json` 到 ECS `C:\CJ\LicenseCenter\5089\license-profiles\`（md5 `ef8b63d4b1de5a0e034b08887d13db4f`，与本机单一真源一致；5089 `/api/health` 的 `profiles` 实时包含 `cjplug`，无需重启 5089）。取证纠正：`appsettings.Production.json` 的 `ServerMonitor.Services` 是 ECS 本机服务监控名册，5066/7660 不在其上；「新增 cjplug 产品条目」的落地真源是 `license-profiles/cjplug.json`，不是 ServerMonitor 名册。
4. ~~原阻塞：5089 签发凭据（Issuer 认证 + k3 私钥口令）~~ → **已由 §2.7 追加决策关闭范围**：CJPlug 单独授权全删，旧 AES 码作废，现场保持 CJCore `restricted` 未授权态；后续授权直接走 CJCore `/license` 导入 `.lic`，无需再补 5089 口令即可完成本次收敛。
5. ✅ **S1 已收口**（§2.7 + §5，V1~V8 实测全绿），CJPlug 单独授权功能零残留。S2~S6 逐站另行出方案，不批量拍板；本总方案因 S2~S6 未实施而保持「（已评审）」前缀；未 commit / 未 push。

## 2.7 追加决策（2026-12-29）：CJPlug 单独授权功能全量删除，只保留 CJCore 许可

彦祖明确要求：「删掉 CJPlug 单独的授权功能，只保留 CJCore 的许可功能即可」。本节覆盖 §2.2~§2.6 中「码支付升级独立保留 / 桌面端最小改动」的旧口径。

**唯一保留的许可真源**：`WebHostStartup.cs` 的 `ILicenseProductProfile` + `AddCJCoreLicense`、`CJPlug.Server/Program.cs` 的 `UseCJCoreLicense()`、`WebHostStartup.cs` 的 `MapCJCoreLicense()`、`HostWebServer/Licensing/license-profiles/cjplug.json`（以及 5089 同名画像）、`InternalApiKeyGate` 对 `/api/license` 的排除。

**本次物理删除**
- `CJPlug/src/modules/LicenseModule` 整个目录（`CJ.Plug.LicenseApi` / `CJ.Plug.LicenseApiClient` / `CJ.Plug.LicenseModels`；`CJ.Plug.LicenseUI` 已于前批删除），含码支付升级订单服务与 `/api/license/upgrade/*` 三个端点。
- 桌面端 `UpgradeViewModel.cs`、`Views/UpgradeDialog.xaml(.cs)`、`Resources/upgrade-qrcode.png`、`MenuBarView.xaml` 升级按钮、`App.xaml.cs` 的 `ILicenseApiClient`/`HttpClient`/`UpgradeViewModel` DI 与启动检查、`MainViewModel.cs` 的 `UpgradeAsync`/`CheckLicenseStatusAsync`/`IsUpgradeVisible`/`IsLicenseActivated`；构造时无条件插入「图站管理」菜单项。
- 4 个业务页/菜单里的独立授权判断：`StationManageMenu.cs`、`PlugExecuteStandalone.razor`、`ProcessEditor.razor`、`ToolActionSettingPage.razor`（含 `ILicenseApiClient` 注入、6 处 `GetStatusAsync` 判断与 4 个项目引用）；`WebHostStartup.cs` 的 `ILicenseApiClient` HttpClient 注册；`ModuleConfig.cs` 的 `AddPlugUpgradeOrderServices`/`AddPlugUpgradeOrderApi`；`CJPlug-Aspire.sln` 4 个项目/文件夹及 44 行配置。

**仅保留的纯建模登记（不是授权功能）**
- `modules/CJ.Plug.ModuleConfig/LegacyLicenseTableDbConfig.cs`：旧 `Licenses` 表 `IModuleBusinessDbConfig` 模型声明，冻结只读、不读写数据、不搬迁数据，纯粹防止自动迁移把历史表判删表触发 `MASS-ARCHIVE-BLOCKED`。旧行仍完整保存在 `_dropped_Licenses_20261229091038`。

**静态校验**：20 个旧授权符号全仓 `ZERO_HIT`；全量 `csproj` 相对引用 `CHECKED=305 BAD=0`；`CJPlug-Aspire.sln` `Project=161 / EndProject=161` 配平。

**构建与现场冒烟（2026-12-29 17:30~17:45，彦祖授权 A）**
- 停 5066/7660 → 备份 `Data` 三件套 `Data/_backup/20261229-license-full-delete/`（md5 `c14d92a1…`）→ `dotnet restore` + Release 构建 **0 错误**（含桌面端 `CJ.Plug.Desktop.csproj` **0 错误**）→ 起服。
- 编译修复：`StationManageMenu.cs` 去掉 `ILicenseApiClient` 后须 `return new ValueTask<IEnumerable<MenuItem>>(menuItems);`（否则 CS0029）；`LegacyLicenseTableDbConfig` 必须登记在**实际生效**的 `ConfigModuleApiServices()` 而非从未被调用的 `ConfigModuleDbConfigServices()`，否则首启二次归档 `Licenses`（归档为 `_dropped_Licenses_20261229093441`，0 行；补登记后活表重建 0 行，旧 1 行仍在 `_dropped_Licenses_20261229091038`，未搬迁数据）。
- V1 `/api/license/status` = CJCore `LicenseStatusDto`（`product=cjplug, isAuthorized=false, enforcement=restricted, graceDays=15`）；V2 `/license` 含许可授权与导入表单；V3 产出 `CJREQ1…` 机器请求码；V4 无效导入 HTTP 400 `ok=false`（未被 internal-key 401 拦）；V5 `/three-role/login`=200、`/_framework/blazor.web.js`=`text/javascript`；V6 `/LicenseManage`、`/api/license/activate`、`/api/license/upgrade/*` 均为 `text/html` catch-all（旧端点确已退役）；V7 `Licenses` 活表存在 0 行、新归档 0 次、`MASS-ARCHIVE-BLOCKED=0`、0 未处理异常；V8 5066/7660 均在线，宿主产物无 `CJ.Plug.License*.dll`。
- ⚠ 现场当前为 CJCore `restricted` 未授权态；旧 AES 码已作废且不迁数据。后续如需授权，走 CJCore `/license` 导入按 `cjplug` 画像签发的 `.lic` 即可，不再涉及 5089 Issuer 口令之外的任何 CJPlug 侧授权流程。**未 commit / 未 push。**

## 5. S1 最终落地与实测汇总（2026-12-29 17:30~17:45，彦祖授权 A）

> 口径：以下为 §2.7 全删口径下的最终验收，覆盖并取代 §2.6 中「码支付独立保留」的旧判据；全部冒烟使用 `--noproxy '*'`。

| # | 项 | 判据 | 实测结果 |
|---|---|---|---|
| 1 | 现场备份 | 停 5066/7660 后备份 `Data` 三件套（含 WAL） | `Data/_backup/20261229-license-full-delete/`，main.db md5 `c14d92a1…` |
| 2 | 构建 | `dotnet restore` + Release `--no-restore` | `CJPlug.Server` 与 `CJ.Plug.Desktop` **0 错误**；新增 `CJCore.Modules.License` 引用必须 `restore` |
| 3 | 静态校验 | 旧符号 / csproj / sln | 20 个旧授权符号 `ZERO_HIT`；全量 csproj 相对引用 `CHECKED=305 BAD=0`；`CJPlug-Aspire.sln` `Project=161 / EndProject=161` |
| 4 | 唯一许可真源 | 宿主装配与产物 | 仅 `AddCJCoreLicense` / `MapCJCoreLicense` / `UseCJCoreLicense` + `cjplug.json`；宿主产物无 `CJ.Plug.License*.dll`；5089 `/api/health` `profiles=["cjontology","cjplug"]` |
| 5 | V1 状态 API | `GET /api/license/status` 断言正文 | 200，CJCore `LicenseStatusDto`：`product=cjplug, isAuthorized=false, enforcement=restricted, graceDays=15` |
| 6 | V2 授权页 | `GET /license` | 含「许可授权」与 `.lic` 导入表单，非旧管理页 |
| 7 | V3 请求码 | `GET /api/license/request-code` | 产出 `CJREQ1…`（含机器指纹） |
| 8 | V4 导入防死锁 | 无内部密钥 `POST /api/license/import` | 未被 `internal-key-required` 401 拦；无效内容 400 `ok=false` |
| 9 | V5 登录链路 | `/three-role/login`、`/_framework/blazor.web.js` | 200；静态资源 `text/javascript`（非 text/html 假 200） |
| 10 | V6 旧端点退役 | `/LicenseManage`、`/api/license/activate`、`/api/license/upgrade/*` | 均 `text/html` catch-all，旧端点确已不存在 |
| 11 | V7 数据库与闸门 | `Licenses` 活表 / 归档 / `MASS-ARCHIVE-BLOCKED` / 未处理异常 | 活表存在 0 行（由 `LegacyLicenseTableDbConfig` 登记防删表）；旧 1 行仍在 `_dropped_Licenses_20261229091038`，未搬迁；闸门日志 0、未处理异常 0 |
| 12 | V8 在线态 | 5066 / 7660 | 均在线，HTTP 200（17:44 复测仍为 200） |
| 13 | 桌面端 | 升级按钮 / 弹窗 / 授权检查 | 全删；构造时无条件插入「图站管理」菜单项 |

**两处编译/起服期修复留痕**：① `StationManageMenu.cs` 去掉 `ILicenseApiClient` 后同步返回须 `new ValueTask<IEnumerable<MenuItem>>(menuItems)`（CS0029）；② `LegacyLicenseTableDbConfig` 必须登记在实际生效的 `ConfigModuleApiServices()`，登记在从未被调用的 `ConfigModuleDbConfigServices()` 会导致首启二次归档 `Licenses` 为 `_dropped_Licenses_20261229093441`（0 行），补登记后活表重建 0 行、未搬迁旧行。

**遗留与其他站**：现场保持 CJCore `restricted` 未授权态，正式授权需按 `cjplug` 画像签发 `.lic` 后在 `/license` 导入；S2 种子执行、S3 审计写入、S4 文件管理 CRUD、S5 日志收集、S6 SignalR/Skills/FileParser 未实施，仍逐站评审；未 commit / 未 push。
