# CJPlug StationAgent 定位修复与日志空间筛选方案

> 状态：已完成编码与现场验证（D1=A、D2=A，评审通过） · 日期：2026-12-29 · 适用：CJPlug 5066 / 工位机 StationApiServer 7660

## 1. 问题一：执行工具报「系统找不到指定的文件」

### 1.1 根因与证据

| 环节 | 事实 | 证据 |
|---|---|---|
| 报错点 | `ExecuteActions.InvokeStationAgentAsync` / `InvokeStationAgent` 两处写死同目录查找 | `CJPlug/src/PlugStation/CJ.Plug.StationApiServer/Services/ToolActionExecute/ExecuteActions.cs:31`、`:74`：`Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "CJ.Plug.StationAgent.exe")` |
| 注释失效 | 注释仍假设「共享同一 BaseOutputPath (02.Publish\\Services)」，属旧布局 | 同文件 `:30`、`:73` |
| 现场真实布局 | 安装器将三组件装成兄弟目录 `Agent\\` / `ApiServer\\` / `SettingUI\\` | `CJPlug/src/PlugStation/CJ.Plug.StationSetup/Services/InstallService.cs:40-42` |
| 现场实测 | `D:\\Program Files\\CJ\\CJPlugStation\\Agent\\CJ.Plug.StationAgent.exe` 存在（162816 B，Oct 8 01:01，与 `ApiServer\\CJ.Plug.StationApiServer.exe` 同批）；`ApiServer\\` 下无此 exe | 现场目录枚举 |
| 调用链 | `DefaultStationExecuteService` → `ExecuteActions` → `Process.Start` 失败 → `CLog.Error` 写红日志 | `DefaultStationExecuteService.cs`、`ExecuteActions.cs:52-56,110-113` |

结论：与工具路径下载、图站在线状态无关；是 exe 相对定位假设与安装布局不一致。

### 1.2 D1 决策（已定 A）：三级探测 + fail-fast

在 `ExecuteActions` 内新增私有方法 `ResolveStationAgentExecutable()`，两个调用方法共用，按以下顺序返回**第一个存在的文件**：

1. 环境变量 `CJPLUG_STATIONAGENT_EXE`（显式覆盖，允许任意部署布局）；非空但文件不存在 → 立即抛明确异常，不静默回落；
2. `AppDomain.CurrentDomain.BaseDirectory/CJ.Plug.StationAgent.exe`（SDK 默认输出、同目录平铺）；
3. `Path.GetFullPath(Path.Combine(baseDirectory, "..", "Agent", "CJ.Plug.StationAgent.exe"))`（InstallService 标准安装布局）；
4. `Path.GetFullPath(Path.Combine(baseDirectory, "..", "StationAgent", "CJ.Plug.StationAgent.exe"))`（安装源包/平铺变体）。

全部未命中时抛 `FileNotFoundException`，消息内列出全部已探测路径，避免再次出现「系统找不到指定的文件」这种无上下文报错。

- 不迁移、不复制任何现场文件；`Agent\\` 保持原位。
- 失败路径仍按原语义记 `CLog.Error`（消息含探测清单），返回 `0` / 空 `ExecuteResultData`，不扩大影响面。
- `ProcessStartInfo.WorkingDirectory` 不改动（沿用默认，避免引入新的工作目录契约）。

## 2. 问题二：日志空间增加关键字筛选与换行切换

### 2.1 现状

| 文件 | 现状 |
|---|---|
| `CJPlug/src/Core/CJ.Plug.SharedPages/LogsWrapper.razor` | 工具栏已有信息/警告/错误三开关 + 清空按钮；`:59-61` 预留的「搜索日志内容」`MudTextField` 被注释 |
| `CJPlug/src/Core/CJ.Plug.SharedPages/ExecuteLogs.razor` | 仅按 `ShowInfo/ShowWarning/ShowError` 过滤；`:50-51` 在 `Compact=true`（流程编辑器右栏）强制 `white-space:nowrap;...text-overflow:ellipsis`，无法看全文 |
| 调用点 | `LogsWrapper`：ProcessEditor（Compact=true）、PlugExecuteStandalone（默认）；`ExecuteLogs`：另加 `CommonToolExecutePlugCommonSettingPage` 直接使用 |

### 2.2 D2 决策（待评审）：推荐 A

| 选项 | 关键字匹配范围 | 说明 |
|---|---|---|
| **A（推荐）** | 内容 `Description` + 来源 `Author`，忽略大小写，实时过滤 | 截图里「API / Station」来源名和报错正文都能筛到，最实用 |
| B | 仅内容 `Description` | 更符合「关键字」字面，但无法按来源快速定位 |

交互设计（两选项共用）：

- `LogsWrapper.razor` 工具栏新增：
  - 关键字输入框：取消 `:59-61` 注释并落地，`MudTextField` Dense + `Immediate=true` + `Clearable=true`，`Style="flex:1 1 80px;min-width:0;"` 适配 ~310px 窄栏；Compact 模式省略前置搜索图标省宽；
  - 换行切换：`MudToggleIconButton`（`Icons.Material.Filled.WrapText`，Tooltip「换行显示 / 单行省略」），默认关闭以维持现有紧凑单行。
- `ExecuteLogs.razor` 新增两项参数（均有默认值，3 处既有调用零改动、零破坏）：
  - `[Parameter] public string Keyword { get; set; } = string.Empty;`
  - `[Parameter] public bool? WrapLines { get; set; }`；`private bool EffectiveWrap => WrapLines ?? !Compact;`（null 时完全保持原行为：Compact 省略 / 非 Compact 换行 + `max-width:180px`）。
- 过滤统一走 `Matches(LogModel)`：`OnParametersSetAsync` 重算 `_itemsToShow`；SignalR `CommonLog` 回调新增日志同样经 `Matches` 判断后再插入，避免「筛选中又被新日志穿透」。
- 内容列样式按 `EffectiveWrap` 切换：true → `white-space:normal;word-wrap:break-word;`（非 Compact 保留 `max-width:180px`）；false → `white-space:nowrap;overflow:hidden;text-overflow:ellipsis;` 且 `title=Description` 悬停看全文。

## 3. 变更清单（评审通过后执行）

| 文件 | 变更 |
|---|---|
| `CJPlug/src/PlugStation/CJ.Plug.StationApiServer/Services/ToolActionExecute/ExecuteActions.cs` | 新增 `ResolveStationAgentExecutable()`，替换两处硬编码路径 |
| `CJPlug/src/Core/CJ.Plug.SharedPages/LogsWrapper.razor` | 工具栏加关键字输入框与换行开关，向 `ExecuteLogs` 传参 |
| `CJPlug/src/WebHost/CJ.Plug.HostWebServer/wwwroot/app.css` | 仅当窄栏放不下时补一行 `.pe-compact-toolbar .mud-input-control { min-width:0; flex:1 1 auto; }`（必要时） |

> 非授权不构建、不运行、不 commit / push。

## 4. 验证计划（需授权后执行）

1. 构建 `CJ.Plug.StationApiServer` 及宿主 `CJPlug.Server`，确认零新增警告/错误；
2. 停服后替换现场 `ApiServer` 输出、重启 7660（5066 同步重启以载入 SharedPages 变更）；
3. 复跑截图中的 CMD 命令执行流程，断言 StationAgent 被成功拉起、不再出现 `系统找不到指定的文件`，工具 `notepad` 正常执行并回报；
4. CDP 验证日志空间：输入关键字（含异常文案与来源名）→ 列表仅剩匹配行；切换换行开关 → 长日志由省略号变为多行完整显示；清空、级别开关回归正常。

## 5. 风险与边界

- 环境变量 `CJPLUG_STATIONAGENT_EXE` 若指向老版本 exe，可能引发 Agent/ApiServer 版本错配；仅作显式逃生口，现场不预设该变量。
- 关键字筛选为客户端内存过滤（日志总量已有 `GlobalLogCollector` 上限），不新增后端查询。
- 本次不修改 `InstallService` 安装布局，也不复制现场文件。

## 6. 实施记录（2026-12-29）

| 文件 | 实际变更 |
|---|---|
| `StationApiServer/Services/ToolActionExecute/ExecuteActions.cs` | 新增 `ResolveStationAgentExecutable()`，两处调用替换为统一探测；`using System.IO` |
| `Core/CJ.Plug.SharedPages/LogsWrapper.razor` | 工具栏新增换行 `MudToggleIconButton` + 关键字 `MudTextField`（Immediate/Clearable）；`wrapLinesOverride` 默认 null 保证既有调用行为不变 |
| `Core/CJ.Plug.SharedPages/ExecuteLogs.razor` | 新增 `Keyword` / `WrapLines?`；`RebuildVisibleLogs()` + `Matches()` 统一级别与关键字过滤，SignalR 新日志同走 `Matches`；`EffectiveWrap`/`ContentStyle` 覆盖 `.pe-compact-toolbar`/`process-editor-logs td` 的 nowrap 样式 |
| `WebHost/CJ.Plug.HostWebServer/wwwroot/app.css` | 补 `.pe-compact-toolbar .mud-input-control { min-width:0; flex:1 1 80px; }` 防窄栏挤压 |
| `WebHost/CJ.Plug.MainPageContent/Shell/PlugHeadModule.cs` | `app.css?v=20261229b` → `20261229c` 破浏览器缓存 |

### 6.1 现场部署说明（授权后执行）

- 停服 33136 / 30188；`dotnet build -c Release --no-restore` 构建 `CJ.Plug.StationApiServer.csproj` + `CJPlug.Server.csproj`：**0 错误、本次 5 文件 0 新增警告**。
- 首轮仅替换 `CJ.Plug.StationApiServer.dll` 失败：`TypeLoadException: Could not load type 'CJ.Plug.Models.Shared.LoopbackProxyBypass' from 'CJ.Plug.Models, Version=1.0.3.0'` —— 现场 `ApiServer\` 是 Oct 8 老包，与当前源码相差 74 个 DLL / 199 个新增文件。
- 整目录备份至 `D:\Program Files\CJ\CJPlugStation\_backup-ApiServer-20261229-1335`（2033 文件 / 353.3 MB，含 db 与配置），随后同步构建输出 188 个 `.dll/.exe/.json`，**保留现场 `appsettings.json`（无 Kestrel 段）、`station_tasks.db`、`web.config`**。现场 `Agent\`（Oct 8）未动。

## 7. 现场实测（2026-12-29 13:30~13:40）

| 项 | 结果 |
|---|---|
| 构建 | 两项目 Release `--no-restore` 均成功，0 错误、0 新增警告；产物二进制断言 `CJPLUG_STATIONAGENT_EXE` / `筛选关键字` / `app.css?v=20261229c` 全命中 |
| 服务启动 | 5066 `dotnet` PID 37660、7660 `CJ.Plug.StationApiServer.exe --port 7660` PID 38796；`/` 200、`/api/station/test` = `"pong!"` |
| **StationAgent 定位（核心）** | POST `7660/api/station/executeToolCommand`（`ToolFullPath=C:\Windows\System32\cmd.exe`，`/c echo CJPLUG_AGENT_PROBE_OK`）→ 200；工位机日志 13:36:31 出现 `Command:/c echo...`、`CMD执行完成。`、`图站开始上报执行结果`，**再无「系统找不到指定的文件」**；证实 `../Agent/CJ.Plug.StationAgent.exe` 被成功拉起（Oct 8 版 Agent 与新版 ApiServer 联动成功） |
| 探针附带错误说明 | 手工探针未带 `ExecuteResultData.Ids.CorrelationId`，随后报 `获取工具作业JSON反序列化失败` / `未找到对应的作业`，属探针请求缺字段，非 Agent 定位或本次改动回归 |
| 日志空间 CDP | `app.css?v=20261229c` 加载；工具栏 5 按钮 + `筛选关键字` 输入框；输入 `Elsa` → 2 行筛至 1 行且全命中，清空恢复 2 行；换行开 → `white-space:normal;...overflow:visible` 且 `title=null`，换行关 → `nowrap` + 悬停 `title` 恢复；**0 JS 异常，7/7 PASS** |
| 全链回归 | `cjplug_fullchain_http.py` **25/25 PASS**（含 SignalR `StatusInfo`、图站在线、Swagger 278 paths、MCP、Elsa 7 定义、配置写闭环）；`cjplug_fullchain_cdp.py` 0 JS 异常、0 HTTP≥400 |

**未 commit / 未 push**；现场回滚通道 = `_backup-ApiServer-20261229-1335`（整目录还原 + 停启两服务）。

## 8. 后续布局修复（2026-12-29 17:50，彦祖拍板 A；仅编码，待授权构建）

实机 CDP 盒模型取证（`/ProcessEdit/G8zB`）发现两处布局回归，均源于 13:xx 加关键字筛选时的样式：

| 位置 | 旧值 | 新值 | 效果 |
|---|---|---|---|
| `Core/CJ.Plug.SharedPages/ExecuteLogs.razor:25` Compact `<col>` | `width: 86px;` | `width: 116px;` | 时间格式 `HH:mm:ss.fff`（12 字符）不再截断为 `17:46:27...`；内容列 158→128px |
| `WebHost/CJ.Plug.HostWebServer/wwwroot/app.css:291` `th/td:nth-child(2)` | `width: 86px !important;` | `width: 116px !important;` | 与 ColGroup 同步 |
| `Core/CJ.Plug.SharedPages/LogsWrapper.razor:76` `MudTextField Style` | `flex:1 1 80px;min-width:0;` | 删除 | 内联 Style 落到 `.mud-input`（column flex），80px `flex-basis` 变成高度，把 28px 按钮行撑成 92px 高、下划线甩到「第二行」；删除后恢复单行 ~40px。水平占位仍由 `app.css:260` 的 `.mud-input-control { flex:1 1 80px }` 承担 |
| `WebHost/CJ.Plug.MainPageContent/Shell/PlugHeadModule.cs:37` | `app.css?v=20261229c` | `app.css?v=20261229d` | 破静态资源 7d 缓存 |

静态校验 4 处改动生效、Compact 旧 `86px` 与内联 `flex:1 1 80px` 均清零。**未构建、未重启现场、未 commit / 未 push**；待授权后停服构建 + CDP 复测。
