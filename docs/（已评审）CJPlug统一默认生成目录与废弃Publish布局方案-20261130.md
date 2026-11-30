# （已评审）CJPlug 统一默认生成目录与废弃 Publish 布局方案

> **日期**：2026-11-30 17:42 立项 / 17:47 评审通过（D3 = B）
> **触发**：CJPlug(5066) 启动崩溃排查剥到第二层 —— `../../../PlugConfig` 运行期契约与默认 `bin` 输出布局错配；用户指令「统一切换回默认生成目录，去掉所有历史遗留的 Publish 目录」。
> **状态**：**已评审**。**D3 拍板 = B（彻底删除）**、**D4 拍板 = C（显式 `Data:Root`）**、**D6 拍板 = A（数据根 `CJPlug/Data`）**、**D5 拍板 = A（保留并改造 CJSuite 出包链，见 §12）**、**D5.1 拍板 = A（`CJPlug/06.Staging` + `CJPlug/PlugConfig/`）**、**D5.2 拍板 = A（组装期落到 `BaseDirectory/PlugConfig`）**、**D5.3 拍板 = A（清单接线三件套，19:54）**。P1 / P2 编码已落地（见 §8）、数据恢复已验证（见 §11）、**§12.5 第 3/4 步原子批次已落地（见 §15）**、**第 5 步 A 档最小冒烟已实跑通过（20:13，见 §16）**；**P3 物理删除已执行（20:19 用户二次确认「直接删」，见 §17）** —— `02.Publish`/`05.Release` 已删，21 个 git 跟踪文件显示为 `D`（可 `git restore`），唯一副本已归档 `Data/_backup/20261130/removed-p3-assets/`。**方案全链收口完成**；B/C 档全链与 CJSuite 出包冒烟未授权（可选补跑）。
> **边界**：本文覆盖 CJPlug 族（含 CJCore.AppHost.Manager / AspireHost 的跨仓输出约定）；不动 CJOntology / CJWork / Liuvis / CJOEM 的既有输出形态。
> **阅读提示**：§1~§7 为立项时的原计划存档；**§8（实施结果与实际偏差）、§9（P3 前置清单）为评审通过后的执行记录与当前状态，以这两节为准**。
> **文档位置**：2026-11-30 19:50 归位至 CJPlug 子模块 `CJPlug/docs/`（原落盘于仓库根 `.docs/`，已移除，避免两份唯一真理源）。文中所有 `.docs/…` 引用一律指**仓库根（父仓库）** `.docs/`，非本目录；`CJPlug/…` 引用一律指子模块根 `CJPlug/`。

---

## 1 结论（先行）

1. 用户指令等价于两件事，必须**分开决策**：
   - **① 形态切换（已明确）**：以 SDK 默认 `bin/<Configuration>/<tfm>/` 为**唯一**运行与构建形态，不再兼容发布包的上溯三级布局。这是对上一轮 D2 的拍板，等价于「只保留默认目录候选」。
   - **② 物理清理（未定口径）**：「去掉所有历史遗留 Publish 目录」涉及 **4.2 GB / 13975 文件**，其中含**真实业务库**与**CJSuite 离线包产线的唯一插件库来源**，属不可逆动作，必须先定范围再动手。
2. **三条红线**（任何方案都不得越过）：
   - `02.Publish/Services/main.db`(782KB) + `main-elsa.db`(561KB) 是真实业务数据，最后写入 2026-10-30 23:06；删目录即删数据。
   - `05.Build/assemble-release.ps1` 的插件库唯一来源是 `02.Publish/PlugConfig`（17 文件）；已评审方案 D5 明确「两份 PlugConfig 都保留，勿删」。
   - `.docs/（已完成）CJPlug打包按CJOntology口径重设计方案-20261031.md` §1.1 / §33-37 / §181 / §390 把 `../../../PlugConfig`、`../../main.db`、`Services/<Cfg>/net10.0` 列为**运行期硬契约**。本指令与该「唯一真理源」直接冲突，必须由本方案显式覆盖并翻转状态，不能靠改代码悄悄绕开。
3. 因此本轮**只定一个决策点 D3（清理口径）**，见 §7；D4（数据库真源位置）、D5（CJSuite 交付链去留）列为后续，逐个拍板。

---

## 2 现状取证

### 2.1 物理目录（实测）

| 目录 | 文件数 | 体积 | 最后写入 | 内含关键资产 |
|---|---:|---:|---|---|
| `CJPlug/02.Publish` | 8872 | **3210.7 MB** | 2026-10-31 22:31 | `Services/main.db`、`main-elsa.db`、`PlugConfig/`(17 文件完整插件库)、`start-services.cmd`、`Services/{Debug,Release}/net10.0/` 旧宿主副本 |
| `CJPlug/05.Release` | 5103 | **1036.8 MB** | 2026-10-31 22:33 | CJSuite 四组件 staging：`cjplug` / `cjplug-desktop` / `cjplug-orchestrator` / `station-settingui` |
| 仓库根 `02.Publish` / `05.Release` | — | — | — | **不存在**（全部在 `CJPlug/` 下） |

> `02.Publish/Services/Release/net10.0/CJPlug.Server.dll` 停留在 2026-10-30 23:00，而本次修复后的真身在 `src/Server/CJPlug.Server/bin/Release/net10.0`（2026-11-30 17:31）。旧副本仍是**缺 MCP 三件套**的版本。

### 2.2 仍在往 02.Publish 写输出的工程（不改就会重建目录）

| 工程 | 位置 | 配置 |
|---|---|---|
| `CJ.Plug.StationApiServer` | `src/PlugStation/.../csproj:8` | `BaseOutputPath=..\..\..\02.Publish\Services` |
| `CJ.Plug.StationAgent` | `src/PlugStation/.../csproj:8` | 同上 |
| `CJ.Plug.McpServer` | `src/PlugApiServer/.../csproj:7` | 同上（已降级类库，仍写共享目录） |
| `CJ.Plug.ElsaApiServer` | `src/PlugApiServer/.../csproj:8` | 同上 |
| `CJ.Plug.DispatchServer` | `src/PlugApiServer/.../csproj:7` | 同上 |
| `CJ.Plug.ExecuteApp` | `src/modules/PlugExecuteModule/.../csproj:12` | `..\..\..\..\02.Publish\Services` |
| `StationSettingUI` | `src/PlugStation/.../csproj:10` | `..\..\..\02.Publish\$(MSBuildProjectName)` |
| `CJ.Plug.Desktop` | `src/WebHost/.../csproj:12` | 同上 |
| `CJPlug/src/Directory.Build.props` | `:3-5` | `PublishDir = ../02.Publish/Services/` |

> 对照：`CJPlug.Server` / `CJ.Plug.ApiServer` / `CJ.Plug.HostWebServer` / `CJCore.AppHost.Manager` 已在 2026-10-31 提交 `9293846「恢复默认输出目录」` 与后续改造中去掉 `BaseOutputPath`，已回默认 `bin`。

### 2.3 运行期硬编码的上溯路径（统一形态必须全部改）

| 位置 | 代码 | 后果 |
|---|---|---|
| `PlugLibrary/PlugsBundle/ServiceCollectionExtensions.cs:274` | `BaseDirectory + "../../../PlugConfig"` | 默认 bin 形态解析到项目根 ⇒ `FileNotFoundException`，**当前崩溃点** |
| `WebHost/CJ.Plug.HostWebServer/WebHostStartup.cs:454` | `Directory.GetCurrentDirectory() + "../../../PlugConfig/Plugs"`，且 `:461` `Directory.CreateDirectory` | 有**造目录副作用**，会静默在项目根创建空 `PlugConfig/Plugs` |
| `Core/CJ.Plug.Models/DbContexts/DbConnectionString.cs:46/53/56` | 向上找含 `src` + `02.Publish` 的仓库根；回退 `../../main.db` | 去掉 Publish 目录后探测链失效 |
| 两份 `appsettings.json`（CJPlug.Server / HostWebServer）6 处 | `Data Source=../../main.db`、`../../main-elsa.db` | 默认 bin 形态落到 `bin/main.db`，与 `02.Publish/Services/main.db` **不是同一个库** |
| `CJCore/.../AppHostLocator.cs`、`AppHost.cs:112-113` | 上溯三级推导 Services / AppHost 目录 | 涉及 AspireHost 与管理壳的运行期定位 |

### 2.4 服务清单（`services.user.json`，7 条）

| 服务 | 当前 Directory | 是否默认 bin |
|---|---|---|
| CJPlug(5066) | `CJPlug\src\Server\CJPlug.Server\bin\Release\net10.0` | ✅ |
| **StationApi(7660)** | `CJPlug\02.Publish\Services\Release\net10.0` | ❌ |
| **AspireHost(15288)** | `CJPlug\02.Publish\CJCore.AspireHost.AppHost\Release\net10.0` | ❌ |
| CJOntology(5007) / MockDataApi(5000) / BugCenter(5088) / CJOntology-Test(5008) | 各自默认 bin 或 `D:\CJ\Envs` | ✅ |

### 2.5 交付链依赖

| 依赖项 | 证据 | 删 Publish 目录的后果 |
|---|---|---|
| `assemble-release.ps1:95` `$plugConfigSrc` + `:308-309 Copy-Tree` | 脚本 §18 注释「`PlugConfig/` ← `02.Publish\PlugConfig`（源码目录，随包维护）」 | 四组件 7z 缺插件库，`Assert-Paths` 失败 |
| `05.Release/*` 四组件 staging | 脚本产出，`CJSuite.Pack` 的 `sourceDir` 指向它 | 离线 tar.gz / 7z 交付链断供 |
| `02.Publish/start-services.cmd` | 2026-10-30 版本，按 `%Servicedir%\CJPlug.Server.dll` 起单进程 | 长期手工启动手段消失 |
| `-DevSync` 开关 | 脚本 §199：把宿主树同步回 `02.Publish\Services\{Cfg}\{tfm}` | 开发期回写路径失效 |

---

## 3 目标形态

```
D:\Pro\CJ.Plug.Github\
└─ CJPlug\
   ├─ src\Server\CJPlug.Server\
   │   └─ bin\Release\net10.0\            ← 唯一宿主运行目录（cwd / BaseDirectory）
   │       ├─ CJPlug.Server.dll
   │       ├─ appsettings.json
   │       ├─ PlugConfig\                 ← 插件配置真源（构建复制，不再上溯三级）
   │       │   ├─ UserPlugs.xml
   │       │   └─ Plugs\...
   │       └─ <业务库>                    ← 位置由 D4 决定
   ├─ src\PlugStation\...\bin\Release\net10.0\   ← 工位机各回各自默认 bin
   └─ 05.Build\assemble-release.ps1      ← 交付链（去留由 D5 决定）
```

**新契约（替代 2026-10-31 方案的 §33-37）**：所有路径一律相对 `AppDomain.CurrentDomain.BaseDirectory` / `Directory.GetCurrentDirectory()`（= 默认 bin 目录），**禁止任何 `../..` 上溯**；构建输出由 SDK 默认规则决定，工程不再声明 `BaseOutputPath` / `PublishDir` 指向共享目录。

---

## 4 改造清单（分阶段，评审通过后执行）

| 阶段 | 动作 | 涉及文件 | 可回滚 |
|---|---|---|---|
| **P1-1** | `GetConfigInfo()` 改为只读 `BaseDirectory/PlugConfig/UserPlugs.xml`（去掉 `../../../`），失败时抛出消息列出实际探测路径 | `PlugsBundle/ServiceCollectionExtensions.cs` | ✅ 代码 |
| **P1-2** | `basePlugPath` 同步改 `BaseDirectory/PlugConfig/Plugs`，并去掉 `CreateDirectory` 的静默造目录副作用（改为不存在即跳过/告警） | `WebHostStartup.cs:454-462` | ✅ 代码 |
| **P1-3** | 8 个 csproj 删除 `BaseOutputPath`；`src/Directory.Build.props` 删除 `PublishDir`；复核 `Directory.Build.targets` 里 4 个 `CopyShared*` / `*OnPublish` Target 的落点是否仍成立 | 8 csproj + 1 props + 1 targets | ✅ 代码 |
| **P1-4** | `DbConnectionString.FindConfigPath` 去掉「必须存在 02.Publish」的判据，改按默认 bin 布局解析 | `DbConnectionString.cs` | ✅ 代码 |
| **P2** | `services.user.json` 两条（StationApi / AspireHost）改指各自默认 bin；`AppHostLocator` / `AppHost.cs` 上溯公式同步 | 清单 + 2 处代码 | ✅ 配置/代码 |
| **P3** | 物理清理（**按 D3 口径**）：移动归档或删除 `02.Publish` / `05.Release`；`start-services.cmd` 迁出或重写；`assemble-release.ps1` 插件库来源改指新真源（按 D5） | 目录 + 脚本 | ⚠ 移动可回退 / 删除不可逆 |

> **P1 完成后 CJPlug 才能从默认目录正常启动**；P3 与当前崩溃**无因果关系**，不得为了「赶紧起服」而提前删数据。

---

## 5 风险与红线

| 风险 | 证据 | 处置 |
|---|---|---|
| 删 `02.Publish` 连带删真实业务库 | `main.db` 782KB / `main-elsa.db` 561KB，10-30 最后写入 | 清理前**先备份 + md5 校验**；数据库真源位置由 D4 拍板 |
| 交付链断供 | 脚本 §18 / `:95` / `:308`；已评审方案 D5「勿删」 | D5 未决前，插件库必须保留一个可访问真源 |
| 改 `../../main.db` 后「数据看起来没了」 | 默认 bin 落到 `bin/main.db`，与 `Services/main.db` 不同 | 显式迁移或显式配置路径，禁止静默 |
| 工程仍写共享目录 ⇒ 目录被重建 | 8 个 csproj 的 `BaseOutputPath` | P1-3 必须先于 P3 |
| 与已评审方案冲突 | 10-31 方案把上溯路径列为硬契约 | 本文评审通过后，用 PowerShell `Rename-Item` 把该方案状态标注为「已废止/被覆盖」，或在其顶部加「实施结果与实际偏差」表，保持唯一真理源一致 |

---

## 6 验收清单

1. `dotnet msbuild <各 csproj> -getProperty:OutputPath -p:Configuration=Release` 全部返回 `bin\Release\net10.0\`（无 `02.Publish` 字样）。
2. 干净构建后，`CJPlug.Server` 输出目录含 MCP 三件套（asm 2.2.0.0）+ `PlugConfig/UserPlugs.xml` + `appsettings.json`。
3. 管理台启动 CJPlug 5066：`/` 断言正文（非假 200）、`/mcp` 冒烟、日志无 `FileNotFoundException`。
4. 全局搜索 `02.Publish` / `05.Release`（排除 `.docs` 历史归档与 `.workbuddy/memory`）在 `*.csproj/props/targets/cs/json/cmd/ps1` 中 **0 命中**。
5. `services.user.json` 7 条全部指向默认 bin 或显式环境目录。
6. 交付链：按 D5 结论跑一次 `assemble-release.ps1` 或明确记录「已废止」。
7. 数据库：按 D4 结论确认业务库唯一真源，迁移后 `sqlite_master` / 业务表计数与迁移前一致。

---

## 7 决策点 D3（已拍板 = B）

| 选项 | 口径 | 取舍 |
|---|---|---|
| A | **切断引用 + 归档**：完成 P1/P2，把 `02.Publish` / `05.Release` **整体移动到** `CJPlug/_archive/20261130-publish/`（移动不删除，可回退） | 数据 4.2GB 可回退；交付链不中断 |
| **B ✅ 用户选定** | **彻底删除**：在 A 基础上物理删除两目录及全部历史副本，同步废弃/重写 `assemble-release.ps1` 与 CJSuite 清单 | 最彻底，但**不可逆**：需逐项确认删除清单、先备份 `main.db` 两件套、离线包产线同步改造 |
| C | **只切运行形态**：只做 P1/P2，两目录原地保留为交付/历史区 | 改动最小；但「去掉 Publish 目录」只完成一半 |

> 用户 2026-11-30 17:47 回「B」。按「一次只定一个决策点」纪律，本轮只落地该决策的**可逆部分（P1/P2）**；不可逆的 P3 物理删除按 §9 逐项确认后再执行。
>
> **D4 / D5 仍未拍板（后续逐个拍）**：D4 业务库真源位置；D5 `assemble-release.ps1` + CJSuite 离线包产线去留（客户 ARM64 内网隔离环境仍需 tar.gz 交付，不能默认废弃）。

---

## 8 实施结果与实际偏差（2026-11-30 17:47，评审通过后）

### 8.1 已落地（P1 / P2，全部可回滚的代码/配置改动）

| # | 文件 | 改动 | 效果 |
|---|---|---|---|
| P1-1 | `PlugLibrary/PlugsBundle/ServiceCollectionExtensions.cs` | `GetConfigInfo()` 的 `../../../PlugConfig` → `BaseDirectory/PlugConfig`；异常消息追加探测基目录 | **消除当前启动崩溃点**；`bin/Release/net10.0/PlugConfig/UserPlugs.xml` 实测存在（154B） |
| P1-2 | `WebHost/CJ.Plug.HostWebServer/WebHostStartup.cs` | `basePlugPath` → `BaseDirectory/PlugConfig/Plugs`；去掉无条件 `CreateDirectory`，目录缺失时跳过 `/plugconfig` 映射并告警 | 消除「静默在项目根造空目录」副作用 |
| P1-3 | 8 个 csproj + `src/Directory.Build.props` | 删除全部 `BaseOutputPath` 与 `PublishDir` 覆盖，各留一行决策注记；`Directory.Build.targets` 补形态切换注记 | 构建/发布输出回归 SDK 默认 `bin/<Cfg>/<tfm>/` |
| P1-4 | `Core/CJ.Plug.Models/DbContexts/DbConnectionString.cs` | `FindConfigPath()` 去掉「必须存在 02.Publish」判据，优先读 `BaseDirectory/appsettings.json`，保留上溯 `src` 兜底 | 删目录后不会静默回落默认连接串；**未动任何连接串字面量**（D4 留后） |
| P2 | `CJCore/.../services.user.json`（已备份 `.bak-20261130-d3b`）、`AppHost.cs`、`AppHostLocator.cs` | StationApi / AspireHost 两条改指各自默认 bin；两处历史注释更正 | 清单 0 处 `02.Publish`；`AppHostLocator` 代码本就有「标准 bin」候选，无需改逻辑 |

8 个 csproj：`StationApiServer`、`StationAgent`、`McpServer`、`ElsaApiServer`、`DispatchServer`、`ExecuteApp`、`StationSettingUI`、`CJ.Plug.Desktop`。

### 8.2 校验（只做静态校验，未构建 / 未运行 / 未起服 / 未 commit）

| 项 | 结果 |
|---|---|
| XML 合法性 | 8 csproj + props + targets 共 10 个，`[xml]` 解析 **10/10 OK** |
| JSON 合法性 | `services.user.json` `python -m json.tool` **OK** |
| 活引用清零 | 源码树 `BaseOutputPath>` / `PublishDir>` 定义 **0 命中**；运行期 `../../../PlugConfig` 仅剩 2 处**历史注释**（非代码） |
| 插件配置 | `bin/Release/net10.0/PlugConfig/` 下 `UserPlugs.xml`、`Plugs/WhilePlug/WhilePlug.dll` 均存在 |
| 服务清单 | `02.Publish` 0 命中；AspireHost 默认 bin **存在**；**StationApi 默认 bin 尚不存在** |

### 8.3 与验收清单的偏差（如实记录，不掩盖）

| 验收项 | 状态 | 说明 |
|---|---|---|
| §6-1 `OutputPath` 全为默认 bin | ⏸ 待构建自检 | 未授权构建；代码侧已删除全部覆盖 |
| §6-2 输出含 MCP 三件套 + PlugConfig + appsettings | ✅ 已有 | 17:31 构建产物已验证；PlugConfig 本轮再确认 |
| §6-3 管理台启动 5066 冒烟 | ⏸ 未做 | 未授权起服 |
| **§6-4 全局 0 命中 `02.Publish` / `05.Release`** | **⚠ 未达成** | 源码树仍有 **19 个文件**命中，见 §9.3；其中 `CJSetup/packages.json` / `CJSuite.Pack/profiles.json` 的 `sourceDir` 是 **CJSuite 交付链活引用（D5）**，`CJ.Plug.Desktop` / `ElsaIntegration` / `ExecuteApi` 是「优先探测 + 回退」候选路径，删目录后会静默回退，**不阻塞 CJPlug 启动** |
| §6-5 清单 7 条全指默认 bin | ✅ 已达成 | 两条已改，其余 5 条原就是默认 bin |
| §6-6 交付链按 D5 跑一次或记录废止 | ⏸ D5 未拍板 | 见 §9.2 |
| §6-7 业务库唯一真源 + 迁移后计数一致 | ⏸ D4 未拍板 | 见 §9.1；实测全仓仅一份且带 WAL |

> **重要**：`08.3` 的偏差说明「去掉所有历史遗留 Publish 目录」在 B 口径下**尚未完成**——P3 物理删除未执行，且 CJSuite 产线仍指向 `05.Release`。这不是遗漏，是 §9 三条硬前置尚未满足。

---

## 9 P3 前置清单（B 的物理删除，待逐项确认后执行）

### 9.1 🔴 红线一：唯一业务库真源（D4 未拍板）

`02.Publish/Services/` 下数据库家族实测（**全仓仅此一份**）：

| 文件 | 大小 | 说明 |
|---|---:|---|
| `main.db` | 782,336 B | 主业务库，最后写入 2026-10-30 23:06 |
| `main.db-wal` | **1,326,672 B** | **WAL 比主库还大，数据很可能未 checkpoint** |
| `main.db-shm` | 32,768 B | 共享内存索引 |
| `main-elsa.db` | 561,152 B | Elsa 工作流库 |
| `main-elsa.db-wal` | **791,072 B** | 同上，未 checkpoint |
| `main-elsa.db-shm` | 32,768 B | |
| `main_audit.db` | 49,152 B | 审计库 |

> **判据陷阱（历史坑）**：只备份 `main.db` 会丢 WAL 里的全部新数据 ⇒ 必须**三件套一起复制或先 `PRAGMA wal_checkpoint(TRUNCATE)`**。删目录即删数据，**不可逆**。

### 9.2 🔴 红线二：CJSuite 离线交付链（D5 已拍 = A，见 §12）

| 位置 | 引用 | 后果 |
|---|---|---|
| `CJSetup/packages.json` 4 处 + `CJSuite.Pack/profiles.json` 8 处 | `sourceDir: "CJPlug/05.Release/{cjplug,cjplug-orchestrator,cjplug-desktop,station-settingui}"` | 删 `05.Release` ⇒ 四组件离线包断供 |
| `CJSetup/build.ps1:1457-1473`、`BuildOrchestrator.Packaging.cs:203` | 只从 `05.Release` 取件（已明确「不再读 02.Publish」） | 客户 **ARM64 信创 / 内网隔离**环境仍需 tar.gz 交付 |
| `CJPlug/05.Build/assemble-release.ps1:18/95/308` | 插件库唯一真源 `02.Publish/PlugConfig`（17 文件 / 10.2MB） | 删目录 ⇒ 四组件 7z 缺插件库，`Assert-Paths` 失败 |
| `02.Publish/start-services.cmd` | 长期手工启动手段 | 需迁出或重写 |

> 10-07 已评审方案 D5 白纸黑字「两份 PlugConfig 都保留，勿删」。B 要求「同步废弃/重写」＝ **必须先拍 D5**，不能默认废弃。

### 9.3 待删除清单（B 口径，逐项确认用）

| 目标 | 文件数 | 体积 | 内容 |
|---|---:|---:|---|
| `CJPlug/02.Publish` | 8,872 | **3,210.7 MB** | `Services/` 5,659 文件 2,023.4MB（含上述 7 个 db）、`CJ.Plug.Desktop/` 1,630 文件 580.4MB、`CJCore.AspireHost.AppHost/` 1,090 文件 455.4MB、`PlugConfig/` 17 文件 10.2MB、`StationSettingUI/` 377 文件 133.3MB、`CJCore.AppHost.Manager/` 96 文件 8MB、25 个空的 `*_wpftmp` 目录、`start-services.cmd` 等 |
| `CJPlug/05.Release` | 5,103 | **1,036.8 MB** | CJSuite 四组件 staging：`cjplug` 2,236 文件 423.9MB / `cjplug-orchestrator` 576 文件 224MB / `cjplug-desktop` 90 文件 41.9MB / `station-settingui` 2,201 文件 347MB |
| **合计** | **13,975** | **4,247.5 MB** | |

源码树剩余 19 个 `02.Publish / 05.Release` 命中文件（都不阻塞 CJPlug 启动，但 B 口径下应一并清理或改注记）：
- **CJSuite 交付链（D5）**：`CJSetup/packages.json`、`CJSetup/CJSuite.Pack/profiles.json`、`CJSetup/build.ps1`、`CJSetup/CJSuite.Pack/Services/BuildOrchestrator.Packaging.cs`
- **候选探测 / 双写代码（改默认 bin 布局）**：`CJ.Plug.Desktop/ViewModels/DatabaseConfigViewModel.cs`、`CJ.Plug.Desktop/Services/AppHostLauncher.cs`、`CJ.Plug.ElsaIntegration/ElsaExtensions.cs`、`CJ.Plug.ExecuteApi/Apis/PlugExecuteApi.cs`
- **纯历史注释（改注记即可）**：`CJPlug.Server.csproj:29`、`CJ.Plug.DispatchServer.csproj:38`、`ExecuteActions.cs:30/73`、`ServiceSetting.xaml.cs:385`、`CJCore/.../Manager.csproj:26/28`、`ServiceRegistration.cs:99`、`BuildTargetProbe.cs:50`、`register-manager.ps1:11`、`ServiceDefaults/Extensions.cs:27`，以及本轮新写的 2 处注释（`DbConnectionString.cs:43`、`AppHostLocator.cs:16`）

### 9.4 ⚠️ 不可逆操作警告与执行前置（必须逐条确认，缺一不动数据）

> **⚠️ 此操作非常危险，可能导致不可逆的数据丢失！**

删除前 **必须全部满足**：
1. **先停服**：确认 5066 / 7660 / 15288 无进程占用（历史 MSB3027 / DLL 被锁坑）。
2. **D4 拍板**：✅ **已完成（2026-11-30 18:24，D4 = C 显式 `Data:Root`，见 §10）**；业务库真源由用户显式配置指定，代码不做搬迁。P3 执行前仍须按 §9.1 **三件套整体备份 + md5 校验**。
3. **D5 拍板**：✅ **已完成（2026-11-30 19:34，D5 = A 保留并改造，见 §12）**；方向已定，其内 D5.1 路径 / D5.2 PlugConfig 落点 / D5.3 `Data:Root` 安装落点仍待逐枝拍。P3 执行前须按 §12.5 完成出包冒烟。
4. **插件库真源迁出**：17 文件 / 10.2MB（含 `Microsoft.CodeAnalysis*.dll` 约 10MB）先行落新真源。
5. **用户显式二次确认**：逐项核对 §9.3 清单后回执，才执行删除；**优先用回收站 / 归档移动而非 `rm -rf`**。
6. **分批验证**：先移小目录（如 25 个空 `*_wpftmp`）验证流程，再移大目录；每批核对文件数。

> 本轮**未删、未移、未备份落盘（仅产出清单）、未构建、未运行、未起服、未 commit**。P3 与当前崩溃**无因果关系**，不得为了「赶紧起服」提前动数据。

---

## 10 D4 = C 决策落地：显式 `Data:Root` 数据根（2026-11-30 18:24）

> **状态**：已评审、已拍板、本轮编码落地（未构建 / 未运行 / 未 commit）。
> **覆盖关系**：`CJPlug打包按CJOntology口径重设计方案-20261031.md` §77「不改连接串口径（`../../main.db` 保留），**不引入 `Data:Root`**」—— **该决策由本节正式覆盖**；§1.1 路径契约表 / §33-37 运行期硬契约 / §390 服务 cwd 陷阱中涉及 `../../main.db` 的条目同步失效，以本节为准。

### 10.1 决策与动机

用户回 `C` ⇒ 引入显式 `Data:Root` 配置，由配置指定业务库真源，**代码彻底去掉 `../..` 上溯**。动机（实证）：

| 现象 | 证据 |
|---|---|
| 18:19 起服后「数据看起来全没了」 | `appsettings.json` 四处 `Data Source=../../main.db`（及 `../../main-elsa.db`）+ `WebHostStartup.cs:225` 把 `BaseDirectory` 拼进 `Data Source=` ⇒ cwd `bin/Release/net10.0` 上溯两级落到 `CJPlug.Server/bin/`，**新建一整套空库** |
| 旧真源仍在且带未合并 WAL | `02.Publish/Services/`：`main.db-wal` 1,326,672B、`main-elsa.db-wal` 791,072B 均比主库大，时间戳 10-30/10-31 未变 |
| 相对路径还依赖 cwd | 10-31 方案 §390 记：Windows SCM 启服务 cwd = `%SystemRoot%\System32` ⇒ 库会落 `C:\main.db` |

### 10.2 口径（照搬 CJOntology `DataRootRelocator`，三处按 CJPlug 调整）

| 项 | 口径 |
|---|---|
| 配置键 | `Data:Root`（环境变量 `Data__Root`），可含 `%ProgramData%` 等环境变量写法，展开后转绝对路径 |
| 连接串形态 | `Data Source=` 后一律**裸文件名**（`main.db` / `main-elsa.db`）；相对文件名拼到数据根下；**已是绝对路径则原样保留**（兼容 Desktop 手填绝对路径） |
| 未配置 / 空 | **数据根 = `AppContext.BaseDirectory`**（产物目录，绝对路径）。与 CJOntology「SQLite 不兜底、保持相对 cwd」的差异：CJPlug 有 §390 的 cwd 漂移历史坑，用基目录作默认可让路径**确定**，且它不是 ProgramData、不是静默搬迁 |
| 显式决策 | 代码**禁止**自动指向 `02.Publish`、禁止搬库、禁止 checkpoint；要复用现场旧库必须**用户显式**填 `Data:Root`（或注入 `Data__Root`） |
| 两条消费链 | A：`IConfiguration`（Elsa / 三员 / 审计）由宿主 `AddInMemoryCollection` 一次性覆盖四条连接串；B：`DbConnectionString` 静态读文件，由同项目 `PlugDataRoot` 重定位；两链由宿主注入同一个解析值，保证一致 |

### 10.3 改造清单（本轮）

| 文件 | 改动 |
|---|---|
| `Core/CJ.Plug.Models/DbContexts/PlugDataRoot.cs` | **新增**：`Set()` / `Resolve()` / `Relocate()`；解析优先级 = 宿主注入 > `Data__Root` > `AppContext.BaseDirectory`；`Relocate` 照搬 CJOntology 的 `RelocateSqliteConnectionString` |
| `Core/CJ.Plug.Models/DbContexts/DbConnectionString.cs` | 返回值经 `PlugDataRoot.Relocate()`；两处 fallback 硬编码 `../../main.db` → `main.db` |
| `Server/CJPlug.Server/Program.cs` | `AddServiceDefaults()` 之后、任何 DI 注册之前：`PlugDataRoot.Set(configuration["Data:Root"])` + `AddInMemoryCollection` 覆盖 `ConnectionStrings:Sqlite/PlugDb/ElsaDb` 与 `DatabaseConfig:ConnectionString` |
| `Server/CJPlug.Server/appsettings.json` | 新增 `Data: { "Root": "" }` + 口径注释；4 处 `../../main*.db` → 裸文件名 |
| `WebHost/CJ.Plug.HostWebServer/WebHostStartup.cs` | 删除 `plugConnStr.Replace("Data Source=", BaseDirectory)`（上游已返回绝对串，再 Replace 会把绝对路径拼坏）；`o.ConnectionString` 直接用 `plugConnStr` |
| `Integrations/CJ.Plug.ElsaIntegration/ElsaExtensions.cs` | 两处 fallback 硬编码 → 裸文件名；`FindElsaApiServerConfigPath` 去掉 `02.Publish` 判据（D3 遗留清理） |
| 5 份类库 appsettings + `src/SharedAppSettings.json` | `../../main*.db` → 裸文件名（运行期不生效，仅清历史契约残留，避免误导） |
| `WebHost/CJ.Plug.Desktop/ViewModels/DatabaseConfigViewModel.cs` | 4 处 UI 默认值 `../../main-elsa.db` → `main-elsa.db` |

### 10.4 ⚠️ 边界：C 是机制，不等于数据已恢复

`Data:Root` 默认 = `AppContext.BaseDirectory`，**首次起服仍会在产物目录新建空库**。恢复现场旧数据的显式动作（**本轮未执行，需要单独授权**）：

1. 停服（5066）；
2. 备份 `02.Publish/Services/` 的 `main.db` / `main-elsa.db` / `main_audit.db` **三件套**（含 `-wal` / `-shm`）+ md5 校验；
3. 用户显式把 `Data:Root` 填为该目录绝对路径，或注入环境变量 `Data__Root` —— 代码不做任何搬迁；
4. 起服：SQLite 打开 `main.db` 时**自动读取同目录 `-wal`**，无需手工 checkpoint（但备份仍是前置）；
5. 断言业务数据可见后，D5 / P3 才能继续。

> 该动作涉及面向用户的数据路径决策与不可逆数据操作，按既有铁律**不静默执行**。本轮只落地机制。

---

## 11 D6 = A 数据恢复实施结果（2026-11-30 19:25，已完成验证）

> **决策**：用户拍板 D6=A —— 新数据根 `CJPlug/Data`，备份目标同处。本节覆盖 §9.4-2 之后的遗留动作，是当前数据真源状态的唯一真理源。

### 11.1 落盘结构（面向用户路径已显式决策）

```
CJPlug/Data/                      ← 数据根：7 文件直接在此（Data:Root 指向）
├─ main.db / main.db-wal / main.db-shm
├─ main-elsa.db / main-elsa.db-wal / main-elsa.db-shm
├─ main_audit.db
└─ _backup/20261130/             ← 备份：7 副本 + md5-manifest.txt（652B，含回退方法）
```

> 数据根与备份**不能同名混放**：SQLite 要求三件套同目录，备份若摊在根下会与真源撞名。备份放子目录属技术必需，非静默改路径。解析后的 `Data:Root` 值 = `D:\Pro\CJ.Plug.Github\CJPlug\Data`。

### 11.2 执行序列与校验（14/14 md5 通过）

| # | 动作 | 校验 |
|---|---|---|
| 0 | 前置检查：目标目录不存在、源 7 文件 md5 对照 19:18 基准、无服务进程、5066 `HTTP=000` | **0 不一致**，无覆盖风险，免停服 |
| 1 | 备份 7 文件 → `_backup/20261130/` | 逐个 md5 OK |
| 2 | **复制**（非移动）7 文件 → `CJPlug/Data/` | 逐个 md5 OK |
| 3 | 生成 `md5-manifest.txt`（含回退方法） | 652B |
| 4 | 源码 `CJPlug.Server/appsettings.json` 与输出目录副本同步填 `Data:Root` | 两份 JSON 合法、md5 一致 `080a6ca5…` |
| 5 | 起服验证 | 见 11.3 |

源 `02.Publish/Services/` **全程未动**（时间戳 10/30~10/31、事后 md5 复核 0 不一致）；复制非移动 ⇒ C 原位保留到 P3。

### 11.3 运行期验证（全绿）

- `[DataRoot] 数据根=D:\…\CJPlug\Data（D4=C；来源=显式 Data:Root）`；`Now listening on 5066`、`Application started`、插件能力注册完成；日志异常 9 项全 0。
- 冒烟：`/` 200 + 真标题、`/_framework/blazor.web.js` 200 `text/javascript`、`/three-role/login` 200、`POST /mcp initialize` → `text/event-stream` + JSON-RPC result。
- **数据可见性铁证**：`mode=ro` 读 `CJPlug/Data/main.db` ⇒ 75 表 / **31 张非空 / 总行数 1005**（AuditLogs 723、TRA_SysLoginSessions 106、MA_ModuleDefinitions 39、__CjArchiveLog 25、Tools 17、PM_ModuleAccessPolicies 12、TRA_SysConfigs 7、TRA_Departments 6、LlmModelConfigs 5、TRA_Roles 4）。对比 19:18 `immutable=1` 主库快照「多数业务表 0 行」⇒ **未合并 WAL 里的数据已被 SQLite 正常打开并可见**，证明三件套整体复制是必要条件（只拷 `.db` 必丢）。
- 三点对照更新：A（产物目录 `bin/Release/net10.0`）旧空库时间戳停在 19:13/19:16 **不再被写**；B（`bin/`）18:19 未变；C（02.Publish）未变；`C:\main.db` 不存在。
- 服务写的是新数据根：`main.db-wal` 1326672B→1380232B、`main-elsa.db-wal` 791072B→824032B、`-shm`/`main_audit.db` 时间戳 19:25 ⇒ SQLite 自身 WAL 行为（**代码未主动 checkpoint**），备份副本 md5 复核 0 不一致 ⇒ 回退能力完好。

### 11.4 边界与遗留

- 本轮**未删除任何文件**：C 原位保留，P3 仍待 D5 拍板 + 二次确认。
- 配置 `Data:Root` 为**本机绝对路径**；部署到目标机（ARM64 信创）须改为目标机绝对路径或注入 `Data__Root`，随 D5 一并处理。
- 服务当前为后台临时实例，按记忆第 7 条④会被环境回收；长期运行走管理台 / `start-services.cmd`。
- 剩余决策：**D5 已拍 A（§12），其内 D5.1 路径待拍** → **P3 删除**二次确认（届时 C 目录才能删）。

---

## 12 D5 = A 决策落地方案：保留并改造 CJPlug 出包链（2026-11-30 19:34）

> **状态**：用户 19:34 回「A」⇒ **D5 方向已拍板 = 保留并改造**（不废弃 CJPlug 出包链）。本节为 A 的完整落地设计与取证。
> **本轮只收口文档**：未编码、未搬迁、未删除、未构建、未起服、未 commit。
> **为何不直接开改**：A 的核心动作「换 staging 根 + 迁 PlugConfig 到新真源」的目标路径从未定义。按「面向用户的路径必须显式决策」「一次只定一个决策点」，路径未拍前所有改动值都定不下来 ⇒ 先拍 **D5.1（§12.6）** 再进入编码。
> **历史注记**：§7（:152）、§8.3（:189）、§9.2（:214）、§9.4（:245）中「D5 未拍板」为各节写作当时的状态存档，不逐行回改；**当前状态一律以本节与顶部状态行为准**。

### 12.1 决策口径

| 项 | 结论 |
|---|---|
| CJPlug 出包链 | **保留**：继续由 CJSuite CLI（`build.ps1`）+ GUI（`CJSuite.Pack`）两条 Windows 链产出 7z → `CJSuite-Setup-<ver>.exe` |
| `05.Release` / `02.Publish` | **改造后废弃**：staging 换新根、PlugConfig 换新真源，两目录留到 P3 删除 |
| 不废弃理由 | 现场 Windows x64 仍需离线安装包；C 档「废弃出包」会让现场只能人工拷 bin |
| Linux / ARM64 | **不在本次范围**：`packages.linux.json` 无 cjplug 组件，10-07 方案 §8 跟进项 #4 明确「CJPlug Linux 分发本轮不做」 |

> **口径更正**：§7 / §9.2 沿用的「客户 ARM64 内网隔离仍需 tar.gz 交付，不能默认废弃」对 **CJPlug 不成立**（那是 CJOntology 链）。该句曾使 D5 被误判为「不可动」，以本节为准。

### 12.2 取证复核（三条改变改动面判断的事实）

1. **含 CJPlug 的只有 2 条链**：CLI 与 GUI 共用同一份 `05.Release/<4组件>` 载荷；`packages.linux.json`（suite `1.0.0` / `kind=targz`）4 组件全属 CJOntology，与 CJPlug 两条链完全不相交。
2. **删了会被自动重建**：`assemble-release.ps1:80` 硬编码 `$releaseRoot = 05.Release`，`Reset-Staging`（:112-121）每次出包清空重建；`:95` 硬编码 `$plugConfigSrc = 02.Publish/PlugConfig`。P3 若不同步改脚本 + 清单 ⇒ **D3=B 变成假删除**。
3. 🔴 **改动面比 §9.3 预估小**：GUI `PackPathResolver.ResolveAssetDir` 与 CLI `build.ps1:1346` / `:182` 都从清单 `sourceDir` 解析载荷根，且 11-24 方案枝⑨明确排除 `CJPlug/05.Release/**`（不在「资产路径」表内，只能吃清单默认）⇒ **无需改任何 C# / 构建逻辑代码**，改 12 处 `sourceDir` 字符串 + 脚本 2 个变量即可重指向。真正需要设计的是 §12.4 两处契约错配。

### 12.3 精确改动清单（A 落地时执行；「改为」列依赖 D5.1）

| # | 文件 | 行 | 现值 | 改为 |
|---|---|---|---|---|
| 1 | `CJPlug/05.Build/assemble-release.ps1` | 79 | `$publishRoot = ...'02.Publish'` | 删除或仅留 DevSync 用（见 #9） |
| 2 | 同上 | 80 | `$releaseRoot = ...'05.Release'` | `$stagingRoot = {D5.1 新根}` |
| 3 | 同上 | 95 | `$plugConfigSrc = $publishRoot/PlugConfig` | `$repoRoot/{D5.1 真源}` |
| 4 | 同上 | 113-115 | `Reset-Staging` 防误删基准 + 注释均指 `05.Release` | 同步新变量名与注释 |
| 5 | 同上 | 4-42 | 头部注释：`05.Release\` 组件树、`../../main.db`、`../../../PlugConfig`、「只写 05.Release 与 02.Publish」 | 全量重写为 D5.1 形态 + D4=C 契约（`BaseDirectory/PlugConfig`、`Data:Root`） |
| 6 | 同上 | 288 / 376 / 415 / 439 | `Join-Path $releaseRoot '<组件>'`（4 处） | 新变量名（4 处） |
| 7 | 同上 | 309 | `Copy-Tree $plugConfigSrc $staging/PlugConfig`（**组件根**） | 依 **D5.2** 决定落点 |
| 8 | 同上 | 331；`packages.json:960` | 断言 / `init.verify-entry` 含 `PlugConfig\UserPlugs.xml` | 依 **D5.2** 同步 |
| 9 | 同上 | 62-65、362-369 | `-DevSync` 回灌 `02.Publish/Services`（10-31 已断链） | 建议整段移除；若要保留开发期回灌须另定目标 |
| 10 | `CJPlug/.gitignore` | 393 | `/05.Release` | 换新根忽略；375-392 的 `02.Publish` db 行随 P3 清理 |
| 11 | `CJSetup/packages.json` | 970 / 1031 / 1090 / 1149 | `CJPlug/05.Release/<组件>`（4 处 `sourceDir`） | `CJPlug/{D5.1 新根}/<组件>`（4 处） |
| 12 | 同上 | 965 | `install.settings: []` | 依 **D5.3** 补 `Data:Root` 设置项 |
| 13 | 同上 | 976-979 等 | `fingerprintDirs` 含 `CJPlug/05.Build` | 视新根是否纳入指纹基准 |
| 14 | `CJSetup/CJSuite.Pack/profiles.json` | 49/59/69/79 + 138/148/158/168 | 8 处 `CJPlug/05.Release/<组件>` | 同 #11（8 处） |
| 15 | `CJSetup/build.ps1` | 1456-1473 | 组件注释全写 `CJPlug\05.Release\...` | 同步新根；**逻辑不动**（`:1346`/`:182` 吃清单 `sourceDir`） |
| 16 | `.docs/（已完成）CJPlug发布纳入CJSuite与AppHost自带DCP方案-20261007.md` D5 | — | 「两份 PlugConfig 都保留，勿删」 | 标注被 §12 覆盖：权威真源迁至 {D5.1 真源}，P3 后删旧副本 |

> 合计：**12 处 `sourceDir` 字符串**（packages 4 + profiles 8）+ **脚本 2 个根变量 + 6 处引用 + 头部注释** + **ignore 1 行** + **两处契约错配设计**。`BuildOrchestrator.Packaging.cs` / `BuildOrchestrator.Linux.cs` **不需改动**。

### 12.4 两处运行期契约错配（A 的真实成本，D5.2 / D5.3 后续单独拍）

| # | 证据 | 错配 | 候选修法（不在本轮定） |
|---|---|---|---|
| 1 | `assemble-release.ps1:309` 把 17 文件 PlugConfig 放**组件安装根** `cjplug/PlugConfig/`；`packages.json:914-915` 装到 `%ProgramFiles%\CJ\CJPlug`，exe 在 `Services\Release\net10.0\`；P1 已把 `GetConfigInfo()` 改成读 **`BaseDirectory/PlugConfig`** | 安装后 `BaseDirectory/PlugConfig` = `Services\Release\net10.0\PlugConfig`，publish 只带过去 **2 文件** ⇒ 完整插件库读不到 | ①组装时把 17 文件同时落到 `Services/<Cfg>/net10.0/PlugConfig/`（改 #7/#8）；②真源下沉进宿主 csproj `<Content>` 由 publish 自动带走（组件根不再单独拷）；③回退 `GetConfigInfo()` 支持上溯——**推翻 P1/D3 地板，不取** |
| 2 | `packages.json:965` cjplug 的 `install.settings = []`（CJOntology 有 `Data:Root` 设置项）；D4=C 后 `Data:Root` 缺省 = `AppContext.BaseDirectory` | 安装后库落 `%ProgramFiles%\CJ\CJPlug\Services\Release\net10.0\main.db`（程序目录）；引导器不会写 `Data:Root` ⇒ §11.4「部署需改路径或注入 `Data__Root`」在 CJSuite 链上**没有落点** | ①给 `install.settings` 加 `Data:Root` 项，安装时由引导器显式写入目标机数据目录；②注入环境变量 `Data__Root`；③两档组合。**目标路径属面向用户路径，必须显式拍** |

### 12.5 执行顺序（铁律：先机制、后收口、最后删除）

1. ✅ **D5.1 已拍 = A**（19:40，见 §13）；
2. ✅ **D5.2 已拍 = A**（19:46，见 §14）、✅ **D5.3 已拍 = A**（19:54，见 §15）—— 逐枝，不批量；
3. ✅ **已完成（19:54）**：按 §12.3 改脚本 / 清单 / ignore / 文档注记（纯可逆），见 §15.2；
4. ✅ **已完成（19:54）**：复制（非移动）`02.Publish/PlugConfig` 17 文件到 `CJPlug/PlugConfig/`，**17/17 md5 全通过**；`02.Publish` 原位保留，见 §15.3；
5. **[待授权]** 跑 `assemble-release.ps1 -Component cjplug` 产出到 `06.Staging` → 断言 §12.4 两处错配已消；再跑 CJSuite 出包冒烟；
6. **[待二次确认]** 上列全绿 + 用户二次确认 ⇒ **P3** 删 `02.Publish` / `05.Release`。

### 12.6 决策点 D5.1（✅ 已拍板 = A，2026-11-30 19:40）

> **拍板结果**：**A** —— 新 staging 根 `CJPlug/06.Staging/<组件>`、PlugConfig 权威真源 `CJPlug/PlugConfig/`（17 文件进 git）。用户回「拍 A，继续推 D5.2」。以下三档为决策当时材料存档。

约束取证：`packages.json:973` `preBuildWorkingDir = CJPlug`、`assemble-release.ps1:78` `$repoRoot = CJPlug` ⇒ 两根放在 `CJPlug/` 下改动面最小；`CJPlug/.gitignore:393` 已有 `/05.Release` 忽略规则可平移；PlugConfig 17 文件含 `Microsoft.CodeAnalysis*.dll` 与 `Plugs/*` 预编译演示插件，是**源资产必须进 git**（否则 clone 后出包缺件）。

| 档 | staging 根 | PlugConfig 权威真源 | 改动面 | 代价 / 风险 |
|---|---|---|---|---|
| **A（推荐）** | `CJPlug/06.Staging/<组件>`（纯产物，新增 ignore，可随时重建） | `CJPlug/PlugConfig/`（17 文件进 git） | **最小**：12 处 `sourceDir` 只换 `05.Release` → `06.Staging`；脚本 2 个变量仍相对 `$repoRoot`；`preBuildWorkingDir` 不变 | 新增 1 行 ignore；`Reset-Staging` 独占新根；目录名彻底无 `Publish`/`Release` 历史字样 |
| **B** | `CJSetup/staging/cjplug/<组件>`（沿用清单既有 `staging/seeds/*` 惯例） | `CJSetup/assets/cjplug-plugconfig/` | 中：12 处 `sourceDir` + 脚本 2 个变量改跨仓路径 | `Reset-Staging` 防误删基准要重写；脚本 `preBuildWorkingDir=CJPlug` 却写兄弟仓；**CJPlug 单独 clone 出不了包** |
| **C** | 同 A | `CJPlug/src/Server/CJPlug.Server/PlugConfig/` + csproj `<Content>` | 中 | publish 自动带到 `BaseDirectory/PlugConfig` ⇒ **顺带解掉 §12.4 #1**；但把 D5.1 与 D5.2 耦合、且与 `packages.json:960` 的组件根 `verify-entry` 冲突，违反「一次一个决策点」 |

> **推荐 A**：与「去掉所有历史遗留 Publish 目录」直观对齐、改动面最小、把「路径」与「契约修法」解耦，便于 D5.2 / D5.3 继续逐枝拍。C 的解法留作 D5.2 的候选项 ②，不浪费。

### 12.7 本轮边界

- 已做：只读取证（方案文档、`assemble-release.ps1`、`packages.json`、`profiles.json`、`build.ps1`、`.gitignore`）+ 把 D5=A 决策与完整落地设计写入本节。
- 未做：**未编码、未搬迁任何 PlugConfig 文件、未删除任何目录、未构建、未起服、未 commit**。
- P3 仍卡在 **D5.1 → D5.2 → D5.3 → 出包冒烟 → 二次确认**。

---

## 13 D5.1 = A 已拍 + D5.2 调研：PlugConfig 落点（2026-11-30 19:40）

> 用户 19:40 回「拍 A，继续推 D5.2」⇒ **D5.1 = A 已拍板**：新 staging 根 `CJPlug/06.Staging/<组件>`（产物 + ignore）、PlugConfig 权威真源 `CJPlug/PlugConfig/`（17 文件进 git）。
> 本轮**只做只读取证 + 文档收口**：未编码、未搬迁、未删除、未构建、未起服、未 commit；**D5.2 未拍**，本节只出选项材料。
> **为何 D5.1=A 的编码未落地**：§12.3 #7/#8 的改法由 D5.2 决定；若先改 12 处 `sourceDir` 而脚本仍产 `05.Release`，会造成「清单指新根、脚本产旧根」的中间态断链 ⇒ 与 D5.2 / D5.3 一起做**原子批次**（§12.5 第 3 步）。

### 13.1 🔴 代码自证：三套 PlugConfig 并存，运行期读的是错的那套

| # | 位置 | 文件数 | `UserPlugs.xml` | 由谁产生 | 谁读 / 谁验 |
|---|---|---|---|---|---|
| ① 源码开发集 | `src/PlugLibrary/PlugsBundle/PlugConfig/` | 2 | **154B**，声明 `WhilePlug` 一个 | 源码 + `PlugsBundle.csproj:47/50` 的 `None … CopyToOutputDirectory=Always/PreserveNewest` | 构建期复制进 bin |
| ② 运行期实读 | `05.Release/cjplug/Services/Release/net10.0/PlugConfig/`（= `bin/Release/net10.0/PlugConfig/`） | 2 | **154B**，声明 `WhilePlug` 一个 | ① 随 `Invoke-Publish`（:297/:305/:306）落地 | **`GetConfigInfo()`（:272-280）与 `WebHostStartup`（:461）双双硬编码 `BaseDirectory/PlugConfig`** |
| ③ 交付态全集 | `02.Publish/PlugConfig/` = `05.Release/cjplug/PlugConfig/`（**组件根**） | **17 / 10.2MB** | **522B，`UserPlugs` 全部条目被注释 = 零插件** | `assemble-release.ps1:309` `Copy-Tree $plugConfigSrc $staging/PlugConfig` | **仅 `packages.json:960` 的 `init.verify-entry` 校验**；运行期**完全不可见** |

补充证据：

- 真源 522B 的 `UserPlugs` 里 `WhilePlug` / `CalculatorPlug` / `CSharpPlug` / `SignaturePadPlug` / `PatranPlug` / `NastranPlug` **全在注释块内** ⇒ 交付态期望「零插件」，`Plugs/` 下 5 个 dll 是**可选库**供现场后续启用，不是启动即加载。
- 17 文件构成：`CSharpPlug` 6（含 `Microsoft.CodeAnalysis*.dll` 约 9.9MB）、`CalculatorPlug` 2、`PatranPlug` 2、`SignaturePadPlug` 2、`WhilePlug` 4、`UserPlugs.xml` 1。
- `WebHostStartup:470-493` 只把 `BaseDirectory/PlugConfig/Plugs` 映射到 `/plugconfig` ⇒ 安装后前端只能看到 WhilePlug 一个图标。
- `CJCore/src/Apps/**` grep `PlugConfig|UserPlugs|basePlugPath` **0 命中**；`assemble-release.ps1` 仅 `'cjplug'` 分支拷 PlugConfig（:309），另 3 组件不拷 ⇒ **组件根那份对其他组件无运行期用途**。
- 长期记忆里「孤立 `WhilePlug.dll` 告警非阻塞」的来源即 ①：开发期最小集被 publish 带进交付包。

### 13.2 根因定性（不是「少拷文件」，是契约分裂 + 静默降级）

**P1（D3=B）把运行期契约从「组件根上溯三级」改成「`BaseDirectory/PlugConfig`」，但交付链脚本（:309）与安装校验（:960）仍停在旧契约「组件根 PlugConfig」；而 `BaseDirectory` 下恰好已有一套由 `PlugsBundle.csproj` 填充的开发期最小集 ⇒ 契约分裂被「文件恰好存在」掩盖，不报错、不崩溃，只是运行了错的那套。**

安装后实际效果：加载 **WhilePlug（开发期 17408B 版本）**；交付态期望的零插件不生效；5 个交付插件（含 9.9MB Roslyn）一个都没被加载；`/plugconfig` 只暴露 1 个图标；而 `verify-entry` 验组件根 522B **通过** ⇒ **验收通过 ≠ 运行正确**。这是静默降级，比崩溃危险；D5.2 必须消解契约，不能只靠「多拷一份文件」。

### 13.3 决策点 D5.2（✅ 已拍板 = A，2026-11-30 19:46）

> **拍板结果**：**A** —— 组装期把 17 文件 `Copy-Tree` 到 `Services/<Cfg>/net10.0/PlugConfig/`，组件根不再放；零 C# 改动；以 §13.4 的 md5 硬断言验收。以下四档为决策当时材料存档。

| 档 | 做法 | 改动面 | 代价 / 风险 |
|---|---|---|---|
| **A（推荐）** 组装期覆盖到 `BaseDirectory` | :309 改为把 D5.1 真源 17 文件 `Copy-Tree` 到 `Services/<Cfg>/net10.0/PlugConfig/`（**组件根不再放**）；:331 断言改指该路径；`packages.json:960` verify-entry 同步 | **零 C# 改动**：脚本 1 行 + 断言 1 行 + 清单 1 行；与 D5.1=A 同属脚本/清单层，可原子批次 | 需改 `packages.json` 安装形态描述与 verify-entry；覆盖顺序依赖 publish 在前（已证 :297/:305/:306 先于 :309）；**必须加 md5 硬断言**防 robocopy 时间戳漏覆盖 |
| **A′（保守）** 双写 | 组件根 17 文件保留（verify-entry 不动）+ 额外拷一份到 `net10.0/PlugConfig` | 同 A，少改清单 | 17 文件 ×2 = **+10.2MB**（载荷 423.9MB 的 +2.4%）；两套并存易再次分裂，违背单一真源 |
| **B** 显式 `PlugConfig:Root` | 改 `GetConfigInfo()` + `WebHostStartup` 两处读配置键（默认 `BaseDirectory/PlugConfig`），appsettings + `install.settings` 注入指向组件根/新真源；:309 保持拷组件根 | **改 2 处 C#** + 新配置键 + `install.settings` | 单一真源、零冗余、verify-entry 天然对齐、与 D4=C 同构；但与 **D5.3 `Data:Root` 共用同一 `install.settings`**，违反「一次一个决策点」节奏；改的是 P1 刚落地的代码 |
| **C** csproj `<Content>` 下沉 | 17 文件进 `PlugsBundle.csproj` / 宿主 csproj 的 `Content Include`，publish 自动带走 | 改 csproj + 删/条件化 :47/50 现有 `None` | 与开发期最小集双源冲突；`CJPlug.Server.csproj:53-59` 已记「Content 被 IncrementalClean 清掉」历史坑；9.9MB Roslyn 进增量构建 |
| **不取** | 回退 `GetConfigInfo()` 上溯三级 | — | 推翻 P1 / D3=B 地板，默认 bin 形态会 `FileNotFoundException` |

> **推荐 A**：零 C#、单一真源、改动面最小、可立即用「文件清单 + md5」验证；与 D5.1=A 同批原子落地，不与 D5.3 纠缠。B 的「显式路径」架构更干净，留作后续优化，或若你要求与 D4=C 同构时再拍。

### 13.4 若拍 A：精确改动清单 + 成败关键断言

| 文件:行 | 旧值 | 新值 |
|---|---|---|
| `assemble-release.ps1:309` | `Copy-Tree $plugConfigSrc (Join-Path $staging 'PlugConfig')` | `Copy-Tree $plugConfigSrc (Join-Path $services 'PlugConfig')` |
| `assemble-release.ps1:331` | `'PlugConfig\UserPlugs.xml'` | `"Services\$Configuration\net10.0\PlugConfig\UserPlugs.xml"` |
| `packages.json:960` | `"PlugConfig\\UserPlugs.xml"` | `"Services\\Release\\net10.0\\PlugConfig\\UserPlugs.xml"` |
| `packages.json:907` description | 「…+ 插件配置（PlugConfig）」 | 补注落点在 `Services\Release\net10.0\PlugConfig` |
| `assemble-release.ps1:18 / 34-35` 头部注释 | `02.Publish\PlugConfig`、`../../../PlugConfig` 组件根契约 | 同步 D5.1 新真源 + `BaseDirectory/PlugConfig` 新契约 |
| 新增硬断言（:351 `Assert-Clean` 前） | — | `Get-Sha256($services/PlugConfig/UserPlugs.xml)` **必须等于真源 522B 那份**，且 `Plugs/` 文件数 = 16 |

> ⚠ **这条断言是 A 的成败关键**：publish 产出的 154B `UserPlugs.xml` 时间戳是本次构建（新），真源 522B 时间戳 10/30（旧）；robocopy 默认虽会覆盖，但**必须用 md5 自证，不能信日志**。与长期记忆第 4 条「DropTable 预演日志 ≠ 已落库」同款判据陷阱。

### 13.5 本轮边界

- 已做：只读取证（两处运行期代码、`PlugsBundle.csproj`、三套 PlugConfig 文件清单与 `UserPlugs.xml` 内容、`packages.json` verify-entry、`CJCore` 跨仓 0 命中）+ 文档收口（§13 + 顶部状态行 + §12.5/§12.6 状态）。
- 未做：**未编码、未搬迁任何 PlugConfig 文件、未删除任何目录、未构建、未起服、未 commit**。
- **D5.2 待拍**；P3 仍卡在 D5.2 → D5.3 → 原子批次编码 → 出包冒烟 → 二次确认。

---

## 14 D5.2 = A 已拍 + D5.3 调研：`Data:Root` 在 CJSuite 安装链的落点（2026-11-30 19:46）

> 用户 19:46 回「A」⇒ **D5.2 = A 已拍板**：组装期把 17 文件 `Copy-Tree` 到 `Services/<Cfg>/net10.0/PlugConfig/`（组件根不再放），零 C# 改动；成败靠 §13.4 的 md5 硬断言。
> 本轮**只做只读取证 + 文档收口**：未编码、未改任何 JSON、未搬迁、未删除、未构建、未起服、未 commit；**D5.3 未拍**，本节只出选项材料。
> **编码批次仍不启动**：§12.5 第 2 步要求 D5.2 / D5.3 都拍完才进第 3 步原子批次；第 5 步出包冒烟另需显式授权。

### 14.1 🔴 取证：引导器已有完整 `Data:Root` 机制，cjplug 一件都没接上

| 能力 | CJOntology（已成模板） | cjplug（现状） |
|---|---|---|
| `install.settings` 的 `Data:Root` 项 | `packages.json:397-407`（`type=text`、`default=%ProgramData%\CJ\CJOntology`、`required=true`） | **`:965` `settings: []`** |
| `install.init` 写配置动作 | `:338-341` `write-appsettings-values`，`target=appsettings.Production.json` | `:950-964` **只有 `verify-entry`** |
| `install.dataDir` | `:303` `%ProgramData%\CJ\CJOntology`（已装判定 / 卸载数据目录） | **无** |
| 结构校验 | `SettingsValidator.IsDataRootKey` / `TryValidateDataRoot`（`:186-229`）：展开后必须绝对、非盘根、不在 `C:\Windows` 下；`README:202` 拦死安装 | 未触发（无该项） |
| 默认值语义 | `CJSuite.Guide/DataRoot.cs:24` `DefaultPath = %ProgramData%\CJ\CJOntology`（**CJOntology 专属**） | — |

- `README.md:197-201`：`write-appsettings-values` 按「界面/请求值 > 清单 `default`」把 settings **显式写进** appsettings.json，扁平键 `Data:Root` 与嵌套 `Data.Root` 等价；`:201` 白纸黑字「`Data:Root` 同样是显式写入，不靠产品侧代码兜底」；`:195` 目标已存在时合并写入（不整体覆盖）。
- `InstallerComponentHandler.BuildPlaceholderValues:302-305` 只对末尾 `Dir`/`Prefix`/`Path` 的键展开 `{DataRoot}`；`Data:Root` 末尾是 `Root` ⇒ **不走占位展开**，但值里的 `%ProgramData%` 由 `Environment.ExpandEnvironmentVariables` 处理（`README:199`）。
- `InstallerCoordinator.cs:377` 的 `--data-dir` 只覆盖 `DataRoot.Resolve()`（供 `{DataRoot}` 占位），**不联动组件的 `Data:Root` 设置项**（PG 方案 §235 亦明确 `--data-dir` 只管 CJOntology 的数据根）。
- `SettingsValidator.TryValidateDataRoot:192-229` 实测：`%ProgramData%\CJ\CJPlug` → `C:\ProgramData\CJ\CJPlug`，非盘根、不在 `C:\Windows` 下 ⇒ **校验通过**。
- `CJSuite.Pack/profiles.json:45-83` 组件条目只含 `id/selected/packagePath/csprojPath/sourceDir/preBuildCommand/preBuildWorkingDir/preBuildTimeoutSeconds` ⇒ **不含 `settings`/`init`/`dataDir`，D5.3 只改 `packages.json` 一个文件**（D5.1 的 8 处 `sourceDir` 仍按 §12.3 改）。

### 14.2 🔴 根因比 §12.4 #2 更严重：交付包携带开发机绝对路径

`CJPlug.Server/appsettings.json:28` 的 `Data.Root` = **`D:\Pro\CJ.Plug.Github\CJPlug\Data`**（D6 本机验证值），而 `assemble-release.ps1:354-360` 有硬断言「payload 的 `appsettings.json` md5 必须 == 源码那份」⇒ **该开发机绝对路径被原样打进交付包**。叠加 cjplug `settings: []` + 无 `write-appsettings-values` ⇒ 引导器安装时**不会覆盖它** ⇒ 客户机装完 `PlugDataRoot.Resolve()`（`PlugDataRoot.cs:41-57`：注入值 > `Data__Root` > `AppContext.BaseDirectory`）拿到 `D:\Pro\...`，`Path.GetFullPath` 不校验存在性/可写性 ⇒ SQLite 打开 `D:\Pro\...\main.db` 失败或在客户机 D 盘创建陌生目录。**不是「库落 Program Files」，是「装完连库都找不到」。**

### 14.3 决策点 D5.3（✅ 已拍板 = A，2026-11-30 19:54）

| 档 | 做法 | 改动面 | 代价 / 风险 |
|---|---|---|---|
| **A（推荐）** 清单接线，照搬 CJOntology 三件套 | `settings` 加 `Data:Root`（`default=%ProgramData%\CJ\CJPlug`）；`init` 加 `write-appsettings-values`（`target=Services\Release\net10.0\appsettings.json`）；`install.dataDir` 补同值 | **零 C#**：`packages.json` 3 处（纯配置、可逆） | default 路径需拍；`--data-dir` 不联动（已知局限，另立决策点）；界面多一个必填项 |
| **B** 只净化源码 appsettings | 把 `appsettings.json:28` 改成空串 / `%ProgramData%\CJ\CJPlug`，交付包不带开发机路径 | 1 行 | **本机 D6 数据根失效**（回落 `BaseDirectory` 建空库），须靠 `Data__Root` 或 `appsettings.Development.json` 补；引导器仍不写 ⇒ 现场界面不可改；路径由默认值隐式决定，**违反显式决策** |
| **C** A + B 双保险 | A 全部 + 源码 `Data.Root` 改中性默认值 | A + 1 行 | 引导器没跑也不带 D 盘路径；但本机起服要注入 `Data__Root`，等于动 D6 刚验证的配置 |
| **不取** | 用环境变量 `Data__Root` 由服务注册注入 | — | `cjplug` `install.services = []`（`:916`）**无服务注册落点**；机器级/进程级环境变量对现场运维不透明 |

> **推荐 A**：唯一让「目标机数据根」在**安装时显式、界面可见、经 `SettingsValidator` 校验**的方案；`write-appsettings-values` 会覆盖源码里的开发机绝对路径 ⇒ **不必动源码 appsettings，D6 本机成果原样保留**；零 C#，与 D5.1=A / D5.2=A 同属清单/脚本层，可原子批次落地；与 CJOntology 同构，validator / probe / `DataRoot.IsDataAssetPath` 全部现成。
> ⚠ **关于 `%ProgramData%`**：用户底线是「禁止静默搬迁到 ProgramData」。A **不是静默搬迁** —— 它是安装界面上**显式展示、用户可改、`SettingsValidator` 拦非法值**的产品行为；`%ProgramData%\CJ\CJPlug` 只是 `default`，放在 `CJ\` 下与 `%ProgramData%\CJ\CJOntology` 平级、产品隔离不串数据，且命中 `DataRoot.IsDataAssetPath` 判据 2 ⇒ 卸载 / `--install-dir` 重定基按数据资产正确处理。

### 14.4 若拍 A：精确改动清单（仅 `packages.json`）

| 位置 | 旧值 | 新值 |
|---|---|---|
| `:965` | `"settings": []` | 1 项 `Data:Root`：`type=text`、`default="%ProgramData%\CJ\CJPlug"`、`required=true`、`secret=false`、`writeEmpty=false`、`hint` 说明「业务库 main.db / main-elsa.db 落此目录，改动后旧数据不自动迁移；SQLite 连接串为裸文件名由产品侧重定位」 |
| `:913-916` `install` | 无 `dataDir` | `"dataDir": "%ProgramData%\CJ\CJPlug"` |
| `:950-964` `init` | 仅 `verify-entry` | 追加 `write-appsettings-values`，`target="Services\Release\net10.0\appsettings.json"`，排在 `verify-entry` **之后**（`README:195` 顺序纪律） |
| `:907` description | — | 补注「安装期显式写入 `Data:Root`」 |
| `profiles.json` | — | **不用改**（已证组件条目不含 settings/init/dataDir） |

> 验收断言（出包冒烟时）：安装后 `Services\Release\net10.0\appsettings.json` 的 `Data:Root` == 目标机 `%ProgramData%\CJ\CJPlug` 展开值，**且全文不含 `D:\Pro\CJ.Plug.Github` 字样**；`SettingsValidator` 对该值校验通过。

### 14.5 本轮边界

- 已做：只读取证（`packages.json` settings/init/dataDir/services、`CJSuite.Guide/DataRoot.cs`、`InstallerComponentHandler`、`SettingsValidator`、`README`、`profiles.json`、源码 appsettings、`PlugDataRoot.cs`）+ 文档收口（§14 + 顶部状态行 + §12.5 / §13.3 状态）。
- 未做：**未编码、未改任何 JSON、未搬迁、未删除、未构建、未起服、未 commit**。
- **D5.3 待拍**；拍完即进 §12.5 第 3 步**原子批次**（D5.1 + D5.2 + D5.3 的全部可逆改动一次落地），随后第 4 步复制 PlugConfig + md5、第 5 步出包冒烟（**需显式授权**）、第 6 步 P3 二次确认。

---

## 15 D5.3 = A 已拍 + §12.5 第 3/4 步原子批次落地（2026-11-30 19:54）

> 用户 19:54 回「A」⇒ **D5.3 = A 已拍板**：`packages.json` 清单接线三件套（`settings` 加 `Data:Root` / `init` 加 `write-appsettings-values` / `install.dataDir`），零 C#、纯配置可逆。四个决策（D5 / D5.1 / D5.2 / D5.3）全部拍完 ⇒ 本节记录**原子批次编码**与 **PlugConfig 复制**的实际结果。
> **本轮边界**：只编码 + 复制；**未构建、未运行任何脚本/服务、未起服、未删任何目录、未 commit**。第 5 步出包冒烟仍需用户显式授权。

### 15.1 前置自证（决定改法，非照抄清单）

| # | 取证 | 结论 |
|---|---|---|
| 1 | `write-appsettings-values` 实现 `InstallerCoordinator.cs:1220` = `Path.Combine(targetRoot, init.Target)`，:1250 会 `Directory.CreateDirectory(dir)` | `Services\Release\net10.0\appsettings.json` 这类**子路径 target 有效**（targetRoot = 安装根） |
| 2 | `Program.cs:94` 读合并后的 `configuration["Data:Root"]`，`AddInMemoryCollection` 只回写 `PlugDataRoot.Resolve()` 结果 | 引导器写入的扁平键 `Data:Root` **不会被代码冲掉**；与嵌套 `Data.Root` 同键、后写胜出（README:201） |
| 3 | `Copy-Tree`（:184）用 robocopy `/E`，**不删目标多余文件** | 只把拷贝目标改成 `$services/PlugConfig` 会残留 publish 带过来的开发期最小集 ⇒ 必须先清理（§15.4 #1） |
| 4 | `CJPlug/PlugConfig` 目录**已存在但是空壳**（0 文件，仅两个空目录） | 复制 17 文件**不覆盖任何现有文件**，可安全落地 |

### 15.2 原子批次改动清单（全部可逆）

| 文件 | 改动 |
|---|---|
| `CJPlug/05.Build/assemble-release.ps1` | `$releaseRoot`→`$stagingRoot`、根 `05.Release`→`06.Staging`；`$plugConfigSrc` 改指 `$repoRoot/PlugConfig`；头部树形/契约注释全量重写（`BaseDirectory/PlugConfig`、`Data:Root`）；`Reset-Staging` 防误删基准同步；`:309` 拷到 `Services/<Cfg>/net10.0/PlugConfig/`；`:331` 断言同步；新增 `UserPlugs.xml` md5 硬断言 + `Plugs/` 文件数=16 |
| `CJSetup/packages.json` | 4 处 `sourceDir` → `CJPlug/06.Staging/<组件>`；`cjplug` 段：`description` 补注、`install.dataDir=%ProgramData%\CJ\CJPlug`、`verify-entry` 路径改 `Services\Release\net10.0\PlugConfig\UserPlugs.xml`、`init` 追加 `write-appsettings-values`（target 同目录 `appsettings.json`，排 `verify-entry` 后）、`settings: []` → 1 项 `Data:Root`（default 同值、required=true） |
| `CJSetup/CJSuite.Pack/profiles.json` | 8 处 `sourceDir` → `CJPlug/06.Staging/<组件>`（2 profile × 4 组件） |
| `CJSetup/build.ps1` | 3 处组件注释 `CJPlug\05.Release\` → `CJPlug\06.Staging\`（**逻辑未动**，仍吃清单 `sourceDir`） |
| `CJPlug/.gitignore` | 新增 `/06.Staging`（详见 §15.4 #2） |
| `CJPlug/PlugConfig/` | 复制 17 文件（10.2MB，含 9.9MB Roslyn）作为**进 git 的权威真源** |

> 合计 **12 处 `sourceDir` + 脚本 2 个根变量/真源 + 6 处引用与注释 + 清单 5 处 + ignore 1 行 + 2 条硬断言**；**零 C# 改动**（`BuildOrchestrator.Packaging.cs` / `.Linux.cs` 未动）。

### 15.3 复制与静态校验结果

- 复制：`02.Publish/PlugConfig` → `CJPlug/PlugConfig/`，**复制非移动**，源 17 文件原位保留。
- **17/17 md5 全通过**（0 不一致）；目标 `UserPlugs.xml` md5 = `b656aa9d5d9354453ef083243fe970e0`（**522B 交付态零插件**，非 publish 的 154B 开发集）；`Plugs/` = **16 文件**。
- `python -m json.tool`：`packages.json` / `profiles.json` **均合法**。
- PowerShell **纯 AST 语法解析**（`Parser::ParseFile`，不执行脚本）：`assemble-release.ps1`、`build.ps1` **语法错误数 = 0**。
- 残留活引用清零：`05.Release`、`$releaseRoot`、组件根 `'PlugConfig\UserPlugs.xml'` 在 `assemble-release.ps1` **0 命中**；12 处 `sourceDir` 全部为 `06.Staging`。
- `06.Staging` **未预先创建**（符合预期：出包时由 `Reset-Staging` 创建）。

### 15.4 两处实现细节偏离 §12.3 / §13.4 及理由（evidence-driven）

| # | 偏离 | 理由 |
|---|---|---|
| 1 | `:309` 在 `Copy-Tree` **前先 `Remove-Item` 清空 `$services/PlugConfig`** | `Copy-Tree` 是 robocopy `/E`（:184）**不删目标多余文件**；publish 产物带开发期 154B 最小集，只改拷目标会残留 ⇒ 违背 D5.2=A「单一真源」。清理只发生在 staging 产物目录内，每次 `Reset-Staging` 重建，可逆 |
| 2 | `.gitignore` **保留** `/05.Release` 并**新增** `/06.Staging`；`-DevSync` 分支与 `$publishRoot` **保留**（仅标注遗留） | P3 未删 `05.Release`（5103 文件），直接替换会让它们瞬间变未忽略、git status 爆炸；§12.3 #9 的「DevSync 另定目标」从未拍板，不擅自删。两者均在 P3 后清理 |

- 另：md5 断言采用**动态 `Get-Sha256(src)` vs `Get-Sha256(dst)` 比较**，而非硬编码 522B 文件的哈希 —— 真源内容变更时断言自动跟随，等价满足 §13.4「必须按内容自证」。

### 15.5 [第 5 步 A 档已验证] 剩余未实跑项

1. ✅ **`assemble-release.ps1 -Component cjplug` 已于 20:13 实跑通过**（用户显式授权 A 档，见 §16）⇒ 新增 md5 断言、拷前清理、`Reset-Staging` 新根防误删基准**全部实跑生效**；产物 17/17 逐文件自证全绿。
2. ⏳ 安装后 `Services\Release\net10.0\appsettings.json` 的 `Data:Root` 是否 == 目标机 `%ProgramData%\CJ\CJPlug` 展开值、`SettingsValidator` 是否放行、全文是否不含 `D:\Pro\CJ.Plug.Github` ⇒ **未验证**（§14.4 验收断言，需 CJSuite 出包 + 引导器安装冒烟，B/C 档未授权）。
3. ⏳ 新增 `install.dataDir` 后，升级场景「程序目录存在但数据目录缺失」的行为（`InstallerComponentHandler:112` 拒绝自动修复）⇒ **未验证**。
4. ⏳ 另外 3 个组件（orchestrator / desktop / station-settingui）的 `-Component` 组装分支、CLI 全链 `preBuildCommand → sourceDir → dist → Assert-Entry` ⇒ **未实跑**（B/C 档未授权）。
5. ⏳ `--data-dir` 不联动组件 `Data:Root` 设置项（§14.1 已知局限）⇒ 另立决策点，不在本批次。

### 15.6 边界与 git 状态

- **未删任何目录**：`02.Publish` / `05.Release` 原位保留；第 5 步 A 档已实跑（仅构建 + 写 `06.Staging`，见 §16），**未起服、未 commit**。
- CJPlug 子模块：`M .gitignore`、`M 05.Build/assemble-release.ps1`、`?? PlugConfig/`、`?? docs/（已评审）…方案-20261130.md`、`?? 06.Staging/` 被 ignore（产物，不入库）。
- CJSetup 仓库：`M packages.json`、`M build.ps1`、`M CJSuite.Pack/profiles.json`。
- **P3 剩余**：D5 全链已拍完、第 5 步 A 档通过 ⇒ 只剩「（可选 B/C 全链冒烟）→ 用户二次确认 → 第 6 步删除」。

---

## 16 第 5 步 A 档最小冒烟：实跑通过（2026-11-30 20:13）

> 用户显式授权 **A 档**：只跑 `assemble-release.ps1 -Component cjplug`，**不跑** CJSuite 出包（B/C 未授权）。

### 16.1 执行与结果

- 前置：`curl --noproxy '*'` 判 5066 = **HTTP 000 空闲**（满足「构建前必须停服」）；dotnet `10.0.404`。
- 命令：`pwsh -NoProfile -File 05.Build\assemble-release.ps1 -Component cjplug`，wd = `CJPlug`，完整输出 → `%TEMP%\cjplug-assemble-smoke.log`（3625 行）。
- 结果：**`OK=True`**；日志 `:3625` = `组件载荷组装完成：…\06.Staging\cjplug`，载荷 **424.3 MB**。
- 3 次 publish（stationapi → host → executeapp）全成；`[strip]` 剔 163 个 pdb、裁 33 个非 win-x64 runtimes 目录（110.3 MB）。
- 异常扫描 2 命中均为 `ApiResponse.cs` 的 `CS8618` 编译警告（属性名恰为 `Exception`），**非异常、非断言失败** ⇒ 排除。

### 16.2 产物独立自证（不信脚本日志，直接查产物）

| 断言 | 期望 | 实测 | 结论 |
|---|---|---|---|
| 产物 PlugConfig 文件数 | 17 | **17** | ✅ |
| `UserPlugs.xml` | 522B / `b656aa9d…` | **522B / `b656aa9d5d9354453ef083243fe970e0`** | ✅ 交付态零插件 |
| `Plugs/` 文件数 | 16 | **16** | ✅ 拷前清理未被 strip 打脸 |
| 真源 vs 产物 `diff -rq` | 空 | **空（17/17 全一致）** | ✅ D5.2=A 单一真源 |
| 154B 开发期最小集残留 | 0 | **0** | ✅ 拷前 `Remove-Item` 生效 |
| 组件根 `cjplug\PlugConfig\` | 不存在 | **不存在** | ✅ 旧「组件根」契约已消 |
| `wwwroot\_framework` | 7 文件 / `blazor.web.js` 200645B | **7 / 200645B** | ✅ 与历史现场值一致 |
| `appsettings.json` md5 | == 源码 | **双方 `080a6ca570e08e6265fea87996739cf3`** | ✅ 宿主配置胜出 |
| 不碰区文件数 | 8872 / 5103 / 15 | **02.Publish 8872 / 05.Release 5103 / Data 15** | ✅ 零越界 |

### 16.3 边界

- 只跑 A 档；**未跑 B/C**（CLI 全链 / 四组件）、未跑 CJSuite 出包、未起服、未删任何目录、未 commit。
- `06.Staging/cjplug` 为**新建产物**（已 ignore）；`CJPlug/Data` 未动。
- 剩余：B/C 是否补跑（可选）→ **P3 删除二次确认**（20:19 已执行，见 §17）。

---

## 17 P3 物理删除完成（2026-11-30 20:19，用户二次确认「直接删」）

### 17.1 删除前红线核查（全部通过才动手）

| 红线 | 结果 |
|---|---|
| 数据完整性 | 主库 md5 `main.db`=`dd2e6aff…`、`main-elsa.db`=`4119a72d…` 新旧**一致**；WAL 旧源是 new 的**严格前缀**（`main.db-wal` 1326672→1429672、`main-elsa.db-wal` 791072→824032）；旧源 74 表/985 行 ⊂ 新根 74 表/**989 行** ⇒ 新根完整覆盖且更新 |
| PlugConfig 权威真源 | `CJPlug/PlugConfig` 17 文件、与 `02.Publish/PlugConfig` `diff -rq` 全一致 |
| git 跟踪文件 | `02.Publish` **21 个**、`05.Release` 0 个；其中 17 PlugConfig + 1 `main_audit.db`（新根已更新）有副本，剩 3 个唯一副本已归档 |
| 唯一副本归档 | `start-services.cmd`（md5 `01ad937b…`）、`start-services.cmd.bak4proc`（`105bcb72…`）、`寸金 - 快捷方式.lnk`（`61182748…`）→ `Data/_backup/20261130/removed-p3-assets/`（3 文件，逐文件 md5 校验） |
| 服务占用 | 5066 = HTTP 000 空闲；未起服 |

> ⚠ `start-services.cmd` / `.bak4proc` 头部仍写 `../../main.db` + `$~dp0Services`（指向已删目录），D4=C 后**已失效**，不是活资产；归档仅为「不静默丢弃 git 跟踪文件」，未恢复使用。

### 17.2 执行与事后自证

- 执行：回收站 API 需 `Add-Type`（被安全策略拦），按用户「直接删」改用 `Remove-Item -Recurse -Force -Confirm:$false`，逐目录校验。
- 删除量：`02.Publish` **8872 文件 / 3.2 GB**、`05.Release` **5103 文件 / 1.0 GB**；事后存在性均 **False**。
- 保留资产：`Data` 18 文件（7 真源 + 8 备份 + 3 归档）、`PlugConfig` 17、`06.Staging/cjplug` 2247、`bin/Release/net10.0` 992，均完整。
- 数据只读复验：**74 表 / 989 行**，与删除前一致。
- git：21 个 `D`（全可 `git restore`，含归档 3 件）；无其它目录被误删。
- 残余 `02.Publish` 命中仅**注释 + `-DevSync` 死分支**（`assemble-release.ps1:64/79/80/386`、两个 csproj 注释）——默认出包链不触发；§15.4 已定性「DevSync 另定目标从未拍板，不擅自删」，保持不动。
- 5066 仍 HTTP 000（未起服）。

### 17.3 边界

- **未 commit**（用户触发）；未构建、未起服。用户二次确认仅覆盖 P3 删除，B/C 全链与 CJSuite 出包冒烟仍**未授权**。
- 方案 D3 / D4 / D5 / D5.1 / D5.2 / D5.3 / D6 + P1~P3 **全部收口**。

---

## 附录 A 证据索引

- 崩溃链：`.workbuddy/memory/2026-11-30.md`「CJPlug 启动崩溃诊断」「D1 拍板 B」「构建授权与产物验证」「第二次启动仍失败」四节。
- 已评审冲突源：`.docs/（已完成）CJPlug打包按CJOntology口径重设计方案-20261031.md` §1.1（路径契约表）、§33-37（运行期硬契约）、§181（安装形态 cwd）、§228（02.Publish 地位）、§390（服务 cwd 陷阱）。**本方案 §3 新契约已覆盖其 §33-37，待 P3 完成后一并标注「已废止/被覆盖」**。
- 插件库「勿删」：`.docs/（已完成）CJPlug发布纳入CJSuite与AppHost自带DCP方案-20261007.md` D5。
- 服务清单：`CJCore/src/Apps/CJCore.AppHost.Manager/bin/Debug/net10.0-windows/services.user.json`（备份 `.bak-20261130-d3b`）。
