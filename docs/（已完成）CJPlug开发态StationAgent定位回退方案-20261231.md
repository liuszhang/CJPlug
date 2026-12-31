# CJPlug 开发态 StationAgent 定位回退方案

> 状态：已完成 · 日期：2026-12-31 · 适用：CJPlug 5066 / 本机开发态工位机 StationApiServer 7660

## 1. 背景与根因

2026-12-31 12:26 执行器界面执行报 `提交执行到图站失败: HTTP 500 InternalServerError`，为 2026-12-29 同根因复发：

| 环节 | 事实 | 证据 |
|---|---|---|
| 报错来源 | `StationApiClient.StationToolExecutionAsync:32`（前缀「提交执行到图站失败」仅此方法有） | `src/Core/CJ.Plug.Models/ApiClient/StationApiClient.cs:32` |
| 7660 进程 | PID 36084，12:24:46 以纯 `dotnet CJ.Plug.StationApiServer.dll` 启动，工作目录 `src/PlugStation/CJ.Plug.StationApiServer/bin/Release/net10.0` | 进程命令行 / StationLogs |
| 环境变量 | `CJPLUG_STATIONAGENT_EXE` Machine / User / 进程三级均空（12-29 的临时 env 随进程重启丢失） | `[Environment]::GetEnvironmentVariable` 三档实测 |
| 站服日志 | `StationLogs/log20261231.txt` 两次只到「工具已解析到本地路径: C:\Windows\System32\cmd.exe」（12:26:51 / 12:26:55），无 `Command:` 与 `CMD执行完成。` | 站服日志 |
| 任务库 | `station_tasks.db` 新增 id=6（notepad）/ id=7（calc）停在 `Status=running`、`ProcessId=NULL`、无 Result | 站服任务库 |
| 探测路径 | 同目录、`../Agent/`、`../StationAgent/` 实测全 MISSING；Agent exe 仅存在于 `src/PlugStation/CJ.Plug.StationAgent/bin/Release/net10.0/` | 目录实测 |

根因：SDK 默认输出 `bin/<Cfg>/<tfm>/` 下两个工程分属不同目录，`ResolveStationAgentExecutable()` 的三级探测均基于部署布局（同目录 / `../Agent` / `../StationAgent`），开发态没有 `Agent\` 兄弟目录；`FileNotFoundException` 又在 `InvokeStationAgentAsync` 的 try 之外 ⇒ 未捕获异常 ⇒ HTTP 500 且无 `CLog.Error`。

## 2. 决策（2026-12-31，彦祖选 A）

- **A（已选）**：`ResolveStationAgentExecutable()` 追加第 4 级「开发仓回退」探测；`CJ.Plug.StationApiServer.csproj` 加 `ProjectReference ReferenceOutputAssembly="false"` 指向 StationAgent，保证同批重建。
- 不选 B（构建后拷贝 68MB Agent 输出到 `../Agent`，双产物易不一致）。
- 不选 C（开发启动脚本 + env 变量，绕过脚本启动仍复发）。

### 2.1 探测顺序（最终）

1. 环境变量 `CJPLUG_STATIONAGENT_EXE`（命中但文件不存在 → 直接抛错，不回落）；
2. `BaseDirectory/CJ.Plug.StationAgent.exe`（同目录）；
3. `BaseDirectory/../Agent/CJ.Plug.StationAgent.exe`（安装布局 / 交付 `station-settingui` 载荷）；
4. `BaseDirectory/../StationAgent/CJ.Plug.StationAgent.exe`（平铺变体）；
5. **开发仓回退**：自 `BaseDirectory` 逐级向上（最多 8 级），在每级祖先目录探测
   `<祖先>/CJ.Plug.StationAgent/bin/<Cfg>/<tfm>/CJ.Plug.StationAgent.exe`；
   当前输出目录符合 `bin/<Cfg>/<tfm>` 约定时只试当前 `<Cfg>`，否则 Release / Debug 各试一次。
   全部落空仍抛 `FileNotFoundException`，消息列出全部已探测路径。

## 3. 变更清单

| 文件 | 变更 |
|---|---|
| `src/PlugStation/CJ.Plug.StationApiServer/Services/ToolActionExecute/ExecuteActions.cs` | `candidates` 改为 `List<string>`，追加 `BuildDevRepoCandidates()`；补充方法 XML 注释 |
| `src/PlugStation/CJ.Plug.StationApiServer/CJ.Plug.StationApiServer.csproj` | 新增 `ProjectReference` 指向 `CJ.Plug.StationAgent.csproj`（`ReferenceOutputAssembly="false"` + `Private="false"`）保证同批重建；新增 `_RemoveCopiedStationAgentArtifacts` target，在 `CopyFilesToOutputDirectory` 后删除 SDK 误拷进 ApiServer 输出目录的 apphost 三件套（`CJ.Plug.StationAgent.exe` / `.deps.json` / `.runtimeconfig.json`，缺 dll 的残缺拷贝，会把开发仓回退误命中到同目录） |

不改部署布局、不改 `05.Build` 打包脚本、不复制文件、不改 `InstallService`。

## 4. 验证计划（已授权）

1. 停 7660（PID 36084）；`dotnet build -c Release --no-restore` 构建 `CJ.Plug.StationApiServer.csproj`（含连带重建 StationAgent），要求 0 错误、0 新增警告；
2. **不带** `CJPLUG_STATIONAGENT_EXE` 重启 7660（`dotnet CJ.Plug.StationApiServer.dll`，工作目录 `bin/Release/net10.0`）；
3. POST `7660/api/station/executeToolCommand`（Standalone，`cmd.exe /c echo CJPLUG_DEV_FALLBACK_OK`）→ 断言 200、`station_tasks.db` 新行 `completed`、日志出现 `Command:` 与 `CMD执行完成。`；
4. 5066（PID 40636）未改动不重启；请彦祖在执行器界面再点一次执行复测。

## 5. 实施记录

| 时间 | 项 | 结果 |
|---|---|---|
| 12:43 | 停 7660（PID 36084） | 端口无 LISTENING，进程退出 |
| 12:44 | 首次构建 `CJ.Plug.StationApiServer` Release `--no-restore` | 0 错误；构建后意外发现 ApiServer 输出目录多了 `CJ.Plug.StationAgent.exe/.deps.json/.runtimeconfig.json`（`ReferenceOutputAssembly=false` 仍被 SDK 拷入 apphost 三件套，且缺 `.dll`，属残缺拷贝）⇒ csproj 补 `Private="false"` + `_RemoveCopiedStationAgentArtifacts` 删除 target |
| 12:46 | 清掉误拷三件套后再次构建 | 0 错误 / 31 警告（与 12-29 基线一致）；ApiServer 输出目录 `grep StationAgent` 零命中；Agent exe 已随同批重建（12:44，162816 B） |
| 12:47 | **不带** `CJPLUG_STATIONAGENT_EXE` 启动 7660（`dotnet CJ.Plug.StationApiServer.dll`，cwd=`bin/Release/net10.0`） | PID 19596；`GET /api/station/test` = `"pong!"` |
| 12:47 | POST `7660/api/station/executeToolCommand`（`ExecuteMode=Standalone`，`cmd.exe`，`/c echo CJPLUG_DEV_FALLBACK_OK`，CorrelationId=`DEV-FALLBACK-PROBE`） | **HTTP 200**；响应 `executeStatus=1 / executeSubStatus=3`；站服日志出现 `Command:/c echo CJPLUG_DEV_FALLBACK_OK`、`CMD执行完成。`；`station_tasks.db` id=8 `completed` / `已完成` |
| — | 5066（PID 40636）未改动、未重启；未 commit / 未 push | 待彦祖在执行器界面复测 |

> 探针遗留说明：`cmd /c echo` 的具体回显被引号解析吞掉（日志 `'/c' 不是内部或外部命令`），与本次定位修复无关（12-29 探针同样现象）；站服任务状态与日志已足以证明 Agent 被真实拉起并执行。

## 6. 风险与边界

- 开发仓回退命中兄弟工程输出 = 同配置、同 TFM 的 StationAgent 构建产物；`ProjectReference` 保证构建 ApiServer 时同批重建，避免旧 exe。
- 生产/交付态依旧由第 3 步行命中 `../Agent/`，回退分支不生效。
- 探测失败仍为 fail-fast（异常消息带探测清单），不静默回落。
