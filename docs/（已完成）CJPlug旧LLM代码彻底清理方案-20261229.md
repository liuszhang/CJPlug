# CJPlug 旧 LLM 代码彻底清理方案（B：全迁全删）

> 状态：**待评审**（评审通过后按 PowerShell `Rename-Item` 翻转为「（已完成）」再编码）
> 日期：2026-12-29　范围：`CJPlug/src`　前置：Agent 配置中心与场景 Agent 化方案 §7 已收口
> 铁律：不 commit / 不 push；不放行 `CJ_MASS_ARCHIVE_ALLOW`；停服并备份 `main.db` 三件套

## 1. 结论

B 方案可行，但**必须先迁 3 组活跃消费点、再删 4 个旧项目 + 2 个死类 + 1 个注释文件**。全仓取证显示：

- 真零调用：3 组（`CJ.Plug.LlmConfigApi`、`PlugAgentConfig`/`PlugLlmConfigReader`、`MainApiClient_DeepSeekApiClient`）。
- 活跃阻塞：3 组（旧 `/LlmConfig` UI、`CJ.Plug.LlmConfigApiClient`、`CJ.Plug.DeepSeekIn`），共 7 个 Razor 消费页 + 2 处 DI。
- 永久禁删：`CJ.Plug.LlmConfigModel`（4 张历史表的模型登记，删即触发 `MASS-ARCHIVE-BLOCKED`）。

等价性核心发现：**旧 MCP SSE 直连分支在现场是死路径**（`LLM_McpServerConfigs=0`、`McpServerConfigs=0`），因此 7 页可无损收敛到 CJCore `ILLMChatService` 流式接口；未来 MCP 工具能力统一由 `PlugMcpToolSyncService → IToolRegistry → Agent 工具循环 + 审批门控` 承载。

## 2. 取证台账

### 2.1 零调用（可直接摘除）

| # | 目标 | 证据 |
|---|---|---|
| Z1 | `CJ.Plug.LlmConfigApi/`（7 文件） | `AddLlmConfigModuleApiServices()` / `AddLlmConfigModuleApi()` 全仓零调用；仅 `ModuleConfig.cs:8` using、`CJ.Plug.ModuleConfig.csproj:37`、`CJ.Plug.LlmConfig.csproj:16` 入边 |
| Z2 | `HostWebServer/Agent/PlugAgentConfig.cs`、`PlugLlmConfigReader.cs` | 仅自身定义与注释命中，零 `new`/零继承/零 DI |
| Z3 | `Core/CJ.Plug.ApiClient/ApiClients/MainApiClient_DeepSeekApiClient.cs`、`MainApiClient.cs:45,76` | 整文件与两行均为注释 |

### 2.2 活跃消费（必须先迁）

| # | 目标 | 活跃消费点 | DI / csproj |
|---|---|---|---|
| A1 | `CJ.Plug.LlmConfig`（旧 `/LlmConfig` UI） | `LlmConfigList.razor` 17 处接口调用 + 3 Dialog + `LlmConfigMenu.cs`（`Href="/LlmConfig"`, `AccessKey="plug-llm-config"`） | `ModuleConfig.cs:5,56` → `WebHostStartup.cs:171` |
| A2 | `CJ.Plug.LlmConfigApiClient` | `LlmConfigList.razor`、`AskAI.razor`、`AskAIPage.razor`、`PlugLlmConfigReader.cs` | `CJ.Plug.AI.csproj:25`、`CJ.Plug.LlmConfig.csproj:15`、`CJ.Plug.HostWebServer.csproj:77`、`CJ.Plug.LlmConfig/ServiceCollectionExtensions.cs:36` |
| A3 | `CJ.Plug.DeepSeekIn`（`IDeepSeekService` 11 方法） | `AskAI.razor:233,245,257`、`AskAIPage.razor:244,255,265`、`UnitTestPage.razor:146`、`NXAIModelPlugCommonSettingPage.razor:192`、`CalculatorPlugCommonSettingPage.razor:114` | `CJ.Plug.AI/ServiceCollectionExtensions.cs:29`、`ProcessManageModule/ServiceCollectionExtensions.cs:50`；csproj 4 条：`CJ.Plug.ApiClient:19`、`CJ.Plug.AI:27`、`ProcessManageApi:16` |

### 2.3 禁删护栏

| 目标 | 理由 |
|---|---|
| `CJ.Plug.LlmConfigModel/DbContext/LlmConfigDbConfig.cs` + 4 实体 | `ModuleConfig.cs:104,128` 登记 `IModuleBusinessDbConfig`；删则 `DataDbContext` 判删 `LlmProviders`/`LlmModelConfigs`/`McpServerConfigs`/`McpConfigPaths` 4 张历史表 ⇒ `MASS-ARCHIVE-BLOCKED` fail-fast。只冻结只读 |
| `CJ.Plug.AIChat` 的 `OllamaApiClient` embedding | `ServiceCollectionExtensions.cs:16` 向量检索仍依赖，且对话出站已由 `CoreLlmChatClientAdapter` 归一；不在此批 |
| `LLMPlugCommonExecuteService` PDZ 显式覆盖裸 HTTP | `LLMUrl+LLMModel` 显式覆盖时保留 `reasoning_content` 思考输出；默认已走 `ILLMChatService`；不在此批 |

## 3. 等价性核实与迁移映射

### 3.1 A1 旧配置 UI → CJCore `/llm-config`

| 维度 | 旧 `CJ.Plug.LlmConfig` | 新 `CJCore.Modules.LLM.UI` |
|---|---|---|
| 路由 / 菜单 | `/LlmConfig`，`LlmConfigMenu`（"管理"组） | `/llm-config`，`LLMUiMenuService.cs:18` |
| 权限键 | `plug-llm-config`（`["system_admin"]`） | `llm-config`（`CJCoreLLMModuleExtensions.cs:86` 已按 `AccessRoles=["system_admin"]` 声明） |
| 功能面 | Provider / ModelConfig / MCP CRUD、设默认、测连接（17 方法） | `LLMConfigPage.razor` 覆盖 Provider / Model / MCP CRUD + 设默认 + 测连接 + MCP 探测，`[ModuleAccess("llm-config")]` + 子键门控 |
| DB 痕迹 | `MA_ModuleDefinitions` / `MA_ModuleFeatures` / `TRA_SysConfigs` 均 **0 命中** | 无迁移影响 |

结论：**下线旧 UI，不迁移 17 个 CRUD 方法**；删除 `AddLlmConfigPageModuleServices()` 及 `LlmConfigMenu`/`plug-llm-config` 声明，CJCore `/llm-config` 已完整接管。管理端旧书签 `/LlmConfig` 将落 catch-all 200（既有 Blazor 行为），如需兼容可加一条 301 重定向（可选，不属必需）。

### 3.2 A2 适配层 → CJCore `ILLMConfigService`

Phase 0 的 `LlmConfigApiClient.cs` 已逐方法验证 17 个接口均可映射到 CJCore `ILLMConfigService`（返回类型差异仅在 `DefaultModelInfoResponse` 与 `TestConnectionDetail`）。迁移后所有消费页直接注入 `ILLMConfigService`：

- `AskAI.razor` / `AskAIPage.razor`：只用 `GetDefaultModelInfoAsync()` + `GetMcpServerConfigsAsync()`，均一一对应。
- `LlmConfigList.razor`：随 A1 一并下线。
- `PlugLlmConfigReader.cs`：随 Z2 一并删除。
- `CJ.Plug.AI.csproj:25`、`CJ.Plug.HostWebServer.csproj:77` 改引 `CJCore.Modules.LLM.Api`（后者已通过 `CJCore.Modules.LLM` 传递引用，只需删旧引用）。

### 3.3 A3 `IDeepSeekService` 11 方法 → `ILLMChatService`

| 消费页 | 旧调用 | 新调用 | 保真度 |
|---|---|---|---|
| `UnitTestPage.razor:146` | `Ask("1+1等于几？")` 流式 | `CompleteStreamingAsync([new ChatMessage(Role.User, ...)])` | 等价 |
| `NXAIModelPlugCommonSettingPage.razor:192` | `Ask(PrePromat+editorCode)` 流式 | 同上 | 等价 |
| `CalculatorPlugCommonSettingPage.razor:114` | `Ask(prompt)` 流式 | 同上 | 等价 |
| `AskAI.razor:233,245,257`、`AskAIPage.razor:244,255,265` | 按 `ProviderName.Contains("ollama")` 三分支选 `AskWithTool(...)` / `StreamChatCompletionAsync(...)`，并注入 `_mcpConnectionString` | 删除三分支，统一 `CompleteStreamingAsync`（自动读 `LLM_*` 默认模型）；`GetDefaultModelInfoAsync` 仅用于诊断日志展示 | 流式逐字输出等价；**旧 MCP SSE 直连不等价保留** |

**旧 MCP SSE 分支为何可停用（实测证据）**：`LLM_McpServerConfigs=0`、`McpServerConfigs=0`，`GetMcpServerConfigsAsync()` 返回空 ⇒ `_mcpConnectionString=null`，两页的 MCP 工具链在生产现场从未生效。后续若启用工具能力，统一走 `PlugMcpToolSyncService` 同步 `/api/plugbridge/tools` → `DefaultToolRegistry` → `LLMAgentBase.ToolLoop` + D3=B 审批门控，避免页面层绕过审批直连 MCP。

**未迁移的旧方法**：`ChatCompletionAsync` / `Ask(Question, Uri, string)` / `StreamReasoningFromContentAsync` 等无活跃调用，随 `CJ.Plug.DeepSeekIn` 一并删除。

## 4. DI / csproj / sln 摘除清单

### 4.1 DI 注册摘除

| 文件:行 | 摘除内容 |
|---|---|
| `ModuleConfig.cs:5,8,56` | `using CJ.Plug.LlmConfig;`、`using CJ.Plug.LlmConfigApi;`、`services.AddLlmConfigPageModuleServices();` |
| `CJ.Plug.AI/ServiceCollectionExtensions.cs:2,29` | `using CJ.Plug.DeekSeekIn;`、`services.AddScoped<IDeepSeekService, DeepSeekService>();` |
| `ProcessManageModule/ServiceCollectionExtensions.cs:50` | `services.AddSingleton<IDeepSeekService, DeepSeekService>();` |
| `CJ.Plug.LlmConfig/ServiceCollectionExtensions.cs:36` | 随项目整体删除（`ILlmConfigApiClient` Scoped 注册） |

### 4.2 csproj / sln 摘除

| 文件:行 | 摘除内容 |
|---|---|
| `CJ.Plug.ModuleConfig.csproj:37` | `CJ.Plug.LlmConfigApi` 引用 |
| `CJ.Plug.AI.csproj:25,27` | `CJ.Plug.LlmConfigApiClient`、`CJ.Plug.DeepSeekIn` 引用（`:26` AIChat 保留） |
| `CJ.Plug.ApiClient.csproj:19` | `CJ.Plug.DeepSeekIn` 引用 |
| `ProcessManageApi.csproj:16` | `CJ.Plug.DeepSeekIn` 引用（CJCore LLM.Api 引用保留） |
| `CJ.Plug.HostWebServer.csproj:77` | `CJ.Plug.LlmConfigApiClient` 引用 |
| `CJPlug/CJ.Plug-Aspire.sln:278,280,282` 及 `240,124` | `CJ.Plug.LlmConfigApi`、`CJ.Plug.LlmConfigApiClient`、`CJ.Plug.LlmConfig`、`CJ.Plug.DeepSeekIn` 四个项目条目与其配置段；**`CJ.Plug.LlmConfigModel`（`:276`）保留** |

### 4.3 物理删除清单（git 可恢复，共 4 项目 + 2 死类 + 1 注释文件）

```
CJPlug/src/modules/LlmConfigModule/CJ.Plug.LlmConfigApi/        (7 文件)
CJPlug/src/modules/LlmConfigModule/CJ.Plug.LlmConfigApiClient/  (3 文件)
CJPlug/src/modules/LlmConfigModule/CJ.Plug.LlmConfig/           (9 文件)
CJPlug/src/modules/AIModule/CJ.Plug.DeepSeekIn/                 (6 文件)
CJPlug/src/WebHost/CJ.Plug.HostWebServer/Agent/PlugAgentConfig.cs
CJPlug/src/WebHost/CJ.Plug.HostWebServer/Agent/PlugLlmConfigReader.cs
CJPlug/src/Core/CJ.Plug.ApiClient/ApiClients/MainApiClient_DeepSeekApiClient.cs
```

## 5. 执行步骤与闸门

| 步 | 动作 | 判据 |
|---|---|---|
| S0 | 停服；备份 `CJPlug/Data/main.db` 三件套至 `_backup/20261229-llm-cleanup/` 并记 md5 | 备份成功；5066/7660 已停 |
| S1 | 迁 7 页：3 页 `Ask` → `ILLMChatService.CompleteStreamingAsync`；2 页 AskAI 统一流式 + `ILLMConfigService`；2 处 Razor `@inject` 替换 | 7 页无 `IDeepSeekService` / `ILlmConfigApiClient` 引用 |
| S2 | 摘 §4.1 DI + §4.2 csproj/sln | 待删 4 项目入边全零；`LlmConfigDbConfig` 两处登记仍在 |
| S3 | 物理删 §4.3 文件 + 清注释 | 全仓 grep `CJ.Plug.LlmConfigApi\b\|CJ.Plug.LlmConfigApiClient\|CJ.Plug.DeekSeekIn\|IDeepSeekService\|PlugAgentConfig\b\|PlugLlmConfigReader` 零命中（排除注释/文档） |
| S4 | `dotnet build -c Release`；重启 5066/7660（**不放行 `CJ_MASS_ARCHIVE_ALLOW`**） | 0 错误；`[Seed] Failed=0`；`sqlite_master` 4 张历史表仍在；`/swagger/v1/swagger.json` 200 |
| S5 | 全链回归 + 页面实测 | HTTP 25/25、CDP 7/7（0 JS 异常/0 HTTP≥400）、Agent/LLM 10/10；`/llm-config` 200、`/LlmConfig` 已下线；`UnitTest`/`NXAIModel`/`CalculatorPlug`/`AskAI` 四处流式对话冒烟通过 |
| S6 | 同步方案文档状态（PowerShell `Rename-Item`）+ 追加 `.workbuddy/memory/2026-12-29.md` | 文档与代码一致；**未 commit / 未 push** |

## 6. 风险与回滚

- **最大风险**仍是模型快照：S4 必须自证 4 张历史表未归档，任一 `MASS-ARCHIVE-BLOCKED` 出现立即停并复核 `ModuleConfig.cs:104,128`。
- **回滚**：4 个删除项目均在 git 跟踪内，可 `git checkout -- <path>` 恢复；数据侧用 S0 三件套备份恢复（需显式授权，注入 `Data__Root`，不静默搬库）。
- **不在此批**：`CJ.Plug.AIChat` Ollama embedding、`LLMPlugCommonExecuteService` PDZ 裸 HTTP 例外；两项已归一对话主链，保留功能边界另案处理。

## 7. 决策点

请确认本方案是否评审通过、按 S0→S6 执行（推荐：通过）。评审通过后再落地编码，不提前构建/运行。

## 8. 实施与实测收口（2026-12-29 16:27）

### 8.1 变更清单

| 批 | 动作 | 结果 |
|---|---|---|
| S0 | 停服 5066/7660；备份 `main.db` 三件套至 `CJPlug/Data/_backup/20261229-llm-cleanup/` | main.db md5 `c14d92a162b704015783b5c830d53df9` |
| S1 | 5 页迁移：`UnitTestPage` / `NXAIModelPlugCommonSettingPage` / `CalculatorPlugCommonSettingPage` 的 `Ask`→`ILLMChatService.CompleteStreamingAsync`；`AskAI.razor` / `AskAIPage.razor` 改注入 `ILLMChatService` + `ILLMConfigService`，`_defaultModelInfo` 改 `(LlmProvider, LlmModelConfig)?`，删除旧 MCP SSE 直连三分支 | 7 页零旧接口 |
| S2 | 摘 4 处 DI + 5 条 csproj + `CJ.Plug-Aspire.sln` 4 项目条目（56 行，含 NestedProjects / 配置段）；`CJ.Plug.UnitTest.csproj` 补 `CJCore.LLM.Abstractions`、`CJ.Plug.AI.csproj` 补 `CJCore.Modules.LLM.Api`；`LlmConfigDbConfig` 两处登记保留 | 入边全零；sln 残留 0 |
| S3 | 物理删 4 项目目录（27 个 git 跟踪文件）+ `PlugAgentConfig.cs` + `PlugLlmConfigReader.cs` + `MainApiClient_DeepSeekApiClient.cs`，清 5 处历史注释 | 全仓旧符号 grep **零命中** |
| S4 | `CJPlug.Server` Release 构建 **0 错误**；停服重启 5066/7660（**未放行 `CJ_MASS_ARCHIVE_ALLOW`**） | `[Seed] Failed=0`、`MASS-ARCHIVE-BLOCKED=0`、`fail/crit=0`；4 张历史表仍在；`swagger=200` |

### 8.2 实测判据

- **全链回归**：HTTP/API/SignalR/DB **25/25 PASS**；CDP **7/7 PASS**（0 JS 异常、0 HTTP≥400）；Agent/LLM 专项 **10/10 PASS**。
- **改造页 CDP 7 项**：`/llm-config` CJCore 接管渲染 PASS；`/LlmConfig` 已下线（404 页）PASS；`/AskAI` 与 `/UnitTest` DI 注入正常 PASS；`/admin/agent-config` 无回归 PASS。
- **流式出站真实冒烟**：起确定性纯文本 SSE stub 临时替默认模型（`LLM_LlmModelConfigs:3 → (5,'cleanup-selftest')`，不重启服务，`DbLLMConfigReader` 现读）；经 CDP 真实输入事件，`/AskAI` 2s 内渲染「统一LLM流式出站正常」，`/UnitTest` 的 TestAI 同样渲染 ⇒ `CompleteStreamingAsync` 链路逐字输出等价。测完按 `cleanup_selftest_orig.json` 精确回滚（`model3=(2,'qwen3:4b')`）并停 stub（`20128=000`）。
- **回滚保障**：4 个删除项目全在 `CJPlug` 子仓 git 跟踪内（27/27，零未跟踪文件），可 `git checkout` 恢复。**未 commit / 未 push。**

### 8.3 取证坑

- CDP 驱 Blazor/Radzen 输入框不能用 JS `Event('input')` 合成（按钮保持 `rz-state-disabled`）；须用 `Input.insertText` + `Input.dispatchKeyEvent`（真实输入事件）才能触发双向绑定。
- `CJPlug` 是根仓的 git submodule，全仓检索与 `git ls-files` 须在 `CJPlug/` 子仓内执行，在根仓会报 `pathspec is in submodule`。
- `CJCore.LLM.Abstractions` 在 `UnitTestPage.csproj` 的相对引用为 5 级 `..`（`modules/UnitTestModule/CJ.Plug.UnitTest` → 仓根），3/4 级均找不到命名空间。

## 9. 遗留修复：LLM 配置菜单与桌面死链（2026-12-29，彦祖选 A；仅编码）

| 文件 | 旧值 → 新值 | 效果 |
|---|---|---|
| `CJ.Plug.HostWebServer/SystemConfig/PlugLlmUiMenuService.cs`（新增 35 行） | 无 → 替换 CJCore `LLMUiMenuService`：`Href=/llm-config`、`Text=LLM 配置`、`GroupName=管理`、`Order=80`、`AccessKey=llm-config` | 管理组恢复入口，不新增「系统」组、不造端点 |
| `CJ.Plug.HostWebServer/WebHostStartup.cs` | 仅 `services.Remove(LLMUiMenuService)`（S0→S6 删旧 `/LlmConfig` 后漏补回）→ remove 后注册 `PlugLlmUiMenuService` | 菜单唯一登记；`IModuleAccessDeclaration("llm-config")` 由 `AddCJCoreLLM` 的 `Declare` 提供，不重复声明 |
| `CJ.Plug.Desktop/ViewModels/MainViewModel.cs:118` | `http://localhost:5066/LlmConfig?...` → `http://localhost:5066/llm-config?...` | 桌面「LLM配置」不再指向已下线路由 |

静态校验：菜单项四字段齐备、`{}` 配平、启动装配 remove+replace 成对、桌面旧链接清零。

### 9.1 实机构建与 CDP 验收（2026-12-29 18:23~18:27，彦祖授权）

按铁律停 `CJPlug.Server.dll`（PID 23180）后构建：`CJPlug.Server` Release **0 错误**（仅适配器 1 条历史 `CS8603` 警告）、`CJ.Plug.Desktop` Release **0 错误 0 警告**；起服 5066 后 5066/7660 均 **200**，宿主日志 0 未处理异常 / 0 `MASS-ARCHIVE-BLOCKED`。

| 判据 | 实测 |
|---|---|
| 侧栏菜单 | 「管理」组内出现「LLM 配置」，`href=llm-config`（唯一登记） |
| `/llm-config` CDP | 渲染真实 CJCore 配置页：「LLM 配置管理 / 当前: Ollama（本地） / qwen3:4b」、供应商列表、模型配置、MCP Server 配置；`is404=false`、`noAccess=false`、17 卡片 / 4 输入框 |
| `/admin/agent-config` 回归 | 通用壳 CDP PASS：6 卡片、列表 6 项、搜索 `3 / 6`、提示词抽屉含真实 `System Prompt`；0 JS 异常、0 HTTP≥400 |
| 桌面死链 | 静态断言 `/LlmConfig?` 清零、唯一 `/llm-config?` |

**未 commit / 未 push。**
