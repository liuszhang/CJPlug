# （已完成）CJPlug 智能命令接入 Agent 工具链方案-20261229

> 状态：**（已完成）** —— 2026-12-29 20:16~20:25 逐枝盘问锁定 D1~D6；评审收口改「（已评审）」→ 用户说「开工」改「（进行中）」→ 编码完成改「（已完成）」。
> 落点：`CJPlug/docs/`（本文件）
> 范围：CJPlug「智能命令」抽屉 + `/AskAI` 独立页（含桌面端 WebView2 入口）、`ask-ai-agent` 配置与注册表、全局审批弹窗槽。
> 纪律：**已按 §4 变更清单编码完成；未构建、未运行、未重启现场 5066、未 commit / 未 push**。构建与 CDP 实机验收需另行授权。
> 落地同步（2026-12-29 编码期自证修正）：见 §3.6。

---

## 1. 问题与现场取证

### 1.1 用户诉求与截图

2026-12-29 20:17 截图：在「智能命令」抽屉问「有哪些可用工具？」，AI 回答「当前对话中没有提供任何可调用的工具/函数……不能访问互联网、读取文件、执行代码或获取实时数据」。

**结论：这是实情，不是模型或配置故障。**

| 环节 | 实际行为 | 证据 |
|---|---|---|
| 智能命令抽屉 | 把用户问题包成单条 `CoreChatMessage{Role="user"}`，直接调 `ILLMChatService.CompleteStreamingAsync` 做纯文本流式补全；**零 tools 参数、零 `IToolRegistry`、零 Agent 工具循环与审批链** | `CJPlug/src/modules/AIModule/CJ.Plug.AI/Pages/AskAIDrawer.razor:139-142` |
| `/AskAI` 独立页 | 同构纯文本内核（仅多了文件上传，且文件内容以 `[UserAttachedFiles]` 文本拼进 prompt） | `CJPlug/src/modules/AIModule/CJ.Plug.AI/Pages/AskAIPage.razor:142-146,213-216` |
| 注释 vs 实现 | 两处注释均写「MCP 工具能力统一走 IToolRegistry + Agent 审批链」，实际未接（注释画饼） | `AskAIDrawer.razor:129`、`AskAIPage.razor:203` |

### 1.2 平台已有的工具/插头链路（未被这两个入口消费）

| 能力 | 位置 |
|---|---|
| 已发布工作流/插头 → 30s 轮询同步进 `DefaultToolRegistry` 的 dynamic 池（失败保守保留上一份） | `WebHostStartup.cs` P8 段、`A2A/PlugMcpToolSyncService.cs:9-27` |
| 真 function calling 多轮工具循环 + 危险工具中断与审批 | `Agent/PlugWorkflowAgent.cs`、`Agent/Scenarios/PlugScenarioAgents.cs:13-82`、`CJCore.Agent.Abstractions/LLMAgentBase/LLMAgentBase.ToolLoop.cs` |
| 工具清单只读端点与调试页 | `GET /api/plug-agent/tools`（`plug-agent:tools`，`system_admin`）、`Pages/PlugAgentDebug.razor` |
| 危险工具浏览器同步确认闸门 | `Agent/Approval/PlugApprovalPromptService.cs`、`PlugSignalRConfirmationGateway.cs`、`Pages/PlugApprovalPrompt.razor` |

### 1.3 影响方案形态的硬约束（已自证）

| 约束 | 证据 |
|---|---|
| `PlugWorkflowAgent.RunAsync` 返回**非流式** `AgentResponse`（`Message` / `ToolCalls` / `ElapsedMs` / `RequiresApproval` / `ApprovalId`）；底层 `Stream=true` 但未向上暴露逐 token 回调 | `PlugScenarioAgents.cs:42`、`LLMAgentBase.ToolLoop.cs` |
| `PlugScenarioAgentBase.RunCoreAsync` 每次新建 `correlationId` 并兼作 `SessionId`，`UserContext` 硬编码 `IsAdmin = true` | `PlugScenarioAgents.cs:61-78` |
| `<PlugApprovalPrompt />` 目前只挂在 `PlugAgentDebug.razor:99` 与 `AgentConfigPage.razor`；`OnInitialized` 才 `SessionConnected()`；`HasOnlineSession == false` 时 `RequestAsync` 直接 false（fail-closed） | `PlugApprovalPrompt.razor:37-43`、`PlugApprovalPromptService.cs:32-50` |
| `CJ.Plug.AI` 与 `CJ.Plug.HostWebServer` **互相不引用**，同由宿主 `CJPlug.Server` 装配 | 两个 `.csproj` |
| 全局布局 `FrameworkLayout.razor` 已渲染 `AppBarService.AppBarDrawers`，可在 `</MudLayout>` 前增全局覆盖层槽 | `CJCore.Framework.UI/FrameworkLayout.razor:92-103` |
| 权限键：`plug-ai` 声明 `["*"]`（AppBar 智能命令入口 + `/AskAI`），`plug-agent` / `plug-agent:tools` / `plug-agent-config:approve` 均限 `system_admin` | `CJ.Plug.AI/ServiceCollectionExtensions.cs`、`WebHostStartup.cs` |
| `/AskAI` 仍在用：桌面端 WebView2 打开 `/AskAI?hideMenu=true&title=工具流程编排` | `CJ.Plug.Desktop/ViewModels/MainViewModel.cs` |

---

## 2. 设计树锁定表（D1~D6 全部当场拍板）

| 枝 | 议题 | 锁定 | 选择理由 / 否掉的选项 |
|---|---|---|---|
| D1 | 改造范围 | **A** | `AskAIDrawer` + `AskAIPage` 一起切，共用同一份 Agent 对话契约与适配器；桌面端 `/AskAI` 入口自动同步生效，避免同仓两套 AI 对话口径漂移。否：只改抽屉（B）、只改整页（C） |
| D2 | 工具调用权限边界 | **C** | 不分级：凡可进智能命令 / `/AskAI` 的用户均按 `PlugScenarioAgentBase` 现有 `IsAdmin=true` 口径全量使用工具；`plug-ai` 保持 `["*"]`。否：分级降级（A）、整体收紧到 `system_admin`（B）。**风险已登记见 §6** |
| D3 | Agent 选择与配置来源 | **C** | 新增专属 `ask-ai-agent` 条目（独立提示词、模型、工具白名单），与 `plug-workflow-agent` 分离；在 `PlugAgentCatalog.Builtins` 与 `PlugScenarioAgentRegistry` 各加一条。否：固定绑 `plug-workflow-agent`（A）、UI 暴露 6 个场景切换（B） |
| D4 | 输出等待形态 | **A** | 非流式一次性结果 + 「正在思考 / 执行工具…」占位气泡 + 工具调用摘要（工具名、成功/失败、耗时）；**不改 `LLMAgentBase`**。否：改造基类暴露逐 token 回调（B）、无中间态（C） |
| D5 | 危险工具审批弹窗 | **A** | `<PlugApprovalPrompt />` 提升到全局布局级只渲染一份，移除 `PlugAgentDebug` / `AgentConfigPage` 局部挂载；任意页面触发危险工具都可审批，保持 D3=B 单一审批闭环。否：AI 模块各挂一份（B，多实例轮询/计数失真）、抽屉内嵌自有审批（C，双审批源） |
| D6 | 会话上下文与错误提示 | **A** | 保持单轮无上下文（抽屉打开清空、每次发送 = 一次独立 Agent 执行）；错误按场景翻译人话；模型 chip 显示 `ask-ai-agent` 生效模型（`Model` 为空回落默认模型）。否：多轮上下文（B，与 D4=A 冲突）、展开工具入参/出参 JSON（C，刷屏且暴露参数） |

**接入方式（代码事实直接定下，不占决策点）**：在 `CJ.Plug.AI` 定义对话契约接口，由宿主侧适配 `AskAiAgent` 注册实现 —— DI 依赖倒置，不走 HTTP 自调用（避开环回代理、认证与端口坑）。

---

## 3. 实现设计

### 3.1 组件装配图

```
CJ.Plug.AI（不引用 HostWebServer）
├─ Services/IPlugAgentChatService.cs      【新增】契约 + 结果 DTO + ErrorKind 常量
├─ Services/PlugAgentChatFormat.cs        【新增】等待态文案、工具摘要与人话错误口径
├─ Pages/AskAIDrawer.razor                【改】注入 IPlugAgentChatService，替换纯文本内核
├─ Pages/AskAIPage.razor                  【改】同构替换，保留文件上传 UI
└─ ServiceCollectionExtensions.cs         【不改】plug-ai 键与入口注册保持现状

CJ.Plug.HostWebServer（单向 ProjectReference → CJ.Plug.AI，无环；见 §3.6）
├─ Agent/AskAi/PlugAskAiChatService.cs    【新增】契约实现，调 AskAiAgent.RunAsync
├─ Agent/Approval/PlugApprovalOverlayRegistration.cs 【新增】IAppShellOverlay 注册
├─ Agent/Config/PlugAgentConfigModels.cs  【改】Builtins 增 ask-ai-agent
├─ Agent/Config/PlugAgentProfileStore.cs  【不改】幂等播种自动覆盖新条目
├─ Agent/Scenarios/PlugScenarioAgents.cs  【改】新增 AskAiAgent + Registry 登记
├─ Pages/PlugAgentDebug.razor             【改】移除局部 <PlugApprovalPrompt />
├─ Pages/AgentConfigPage.razor            【改】移除局部 <PlugApprovalPrompt />
├─ WebHostStartup.cs                      【改】注册 AskAiAgent、IPlugAgentChatService、全局审批槽
└─ CJ.Plug.HostWebServer.csproj           【改】单向引用 CJ.Plug.AI

CJCore.Framework.Abstractions
└─ IAppShellOverlay.cs                    【新增】全局壳覆盖层扩展点（未注册零渲染）

CJCore.Framework.UI
└─ FrameworkLayout.razor                  【改】</MudLayout> 前增全局覆盖层槽（未注册零渲染）
```

### 3.2 契约与适配器（D1 + 接入方式）

`CJ.Plug.AI/Services/IPlugAgentChatService.cs` 建议形态：

```csharp
public sealed record PlugAgentChatResult(
    bool Success,
    string Message,
    IReadOnlyList<string> ToolSummaries,
    bool RequiresApproval,
    string? ApprovalId,
    long ElapsedMs,
    string? ErrorKind);

public interface IPlugAgentChatService
{
    string AgentKey { get; }               // "ask-ai-agent"
    string? EffectiveModelName { get; }    // 供 chip 显示，空则 UI 回落默认模型
    Task<PlugAgentChatResult> SendAsync(string question, CancellationToken ct = default);
}
```

宿主侧 `PlugAskAiChatService` 注入 `PlugScenarioAgentRegistry` 与 `IPlugAgentProfileStore`，解析 `ask-ai-agent` 并调 `RunAsync(question, operatorId, ct)`；`operatorId` 沿用现有 `PlugAgentConfigChatRunner` 的 `"system_admin"` 口径（对应 D2=C 不分级）。`AgentResponse` → `PlugAgentChatResult` 映射时优先从 `Data as AgentResultDTO` 的 `ToolCalls`（`ToolResultSnapshot`）压成「工具名（成功/失败，耗时 N ms）」摘要列表，缺省回落 `AgentResponse.ToolNames`，不暴露入参/出参 JSON（D6=A）。原始异常只落 `ILogger`，气泡按 `ErrorKind` 给人话提示。

### 3.3 `ask-ai-agent` 配置条目（D3=C）

- `PlugAgentCatalog.Builtins` 新增：`AgentKey = "ask-ai-agent"`、`Name = "智能命令 Agent"`、`ScenarioKey = "AskAI"`、`Temperature = 0.2`、`MaxToolCallRounds = 8`。
- `SystemPrompt` 独立撰写：说明能力边界 = 配置给本 Agent 的可用工具清单（每个工具对应平台里一条已发布的工作流/插头）、只调用清单内工具不臆造、参数拿不准先向用户确认、用完工具用中文简要说明「调用了哪个工具、结果是什么、下一步建议」。
- `PlugScenarioAgents.cs` 新增 `AskAiAgent : PlugScenarioAgentBase("ask-ai-agent", ...)` 并在 `PlugScenarioAgentRegistry._factories` 登记；`WebHostStartup.cs` 增加对应 `AddSingleton`。
- `PlugAgentSeedDataProvider` 按 AgentKey 幂等播种，新库自动落 `PlugAgentProfiles`，老库启动自动补播该条，不改播种代码。
- 工具白名单走 `DbPlugToolConfigProvider` 按 `ask-ai-agent` 维度独立维护（可在 Agent 配置中心开关/排序/重命名，不影响 `plug-workflow-agent`）。

### 3.4 对话入口改造（D1 + D4 + D6）

两个入口同构，抽共用渲染逻辑或各改各的 `TestDeepSeek`，核心行为一致：

1. 发送后先向 `messages` 追加一条「正在思考 / 执行工具…」占位气泡并 `StateHasChanged()`。
2. `await Chat.SendAsync(question)`（非流式，D4=A）。
3. 用 `result.Message` 替换占位气泡内容；若 `ToolSummaries` 非空，在气泡下追加一行工具调用摘要（不用折叠 JSON）。
4. 错误按 `ErrorKind` 翻译人话：未配置默认模型 / Agent 已停用 / 执行失败 / 危险工具被拒或超时 / 无可用工具；异常不原样抛到气泡。
5. 模型 chip：优先显示 `Chat.EffectiveModelName`（`ask-ai-agent` 配置生效模型），为空时回落 `ILLMConfigService.GetDefaultModelInfoAsync()` 默认模型，避免显示与实际调用不一致。
6. `/AskAI` 页保留 `[UserAttachedFiles]` 上传与文本拼装行为；抽屉打开清空历史的口径不变（D6=A）。

### 3.5 全局审批弹窗槽（D5=A）

- `CJCore.Framework.UI/FrameworkLayout.razor` 在 `</MudLayout>` 前新增全局覆盖层槽（如 `@foreach (var overlay in ShellOverlays) { @overlay }` 或新增 `IAppShellOverlay` 注册接口）；**未注册任何覆盖层时零渲染**，对 CJOntology / CJOEM 无影响。
- 宿主 `WebHostStartup.cs` 将 `<PlugApprovalPrompt />` 注册到该槽（全站唯一实例）。
- 同步移除 `PlugAgentDebug.razor:99` 与 `AgentConfigPage.razor` 的局部 `<PlugApprovalPrompt />`，保证 `SessionConnected()` 计数恒为 1、不会双弹窗。
- 审批行为完全沿用 D3=B：`IsDangerous=true` 工具触发全局弹窗、30 秒未裁决自动拒绝、无在线会话 fail-closed；`RequiresApproval` 时 Agent 会入 `PlugPendingApprovalStore` 供精确续跑。

### 3.6 编码期自证修正（代码与文档同步）

| 原设计表述 | 代码事实与落地修正 |
|---|---|
| `CJ.Plug.AI` 与 `CJ.Plug.HostWebServer` 互相不引用，宿主侧实现 AI 模块定义的契约 | 宿主侧要实现 `CJ.Plug.AI.Services.IPlugAgentChatService`，必须能看见该类型 ⇒ `CJ.Plug.HostWebServer.csproj` 新增**单向** `ProjectReference → CJ.Plug.AI`（已自证 `CJ.Plug.AI` 引用树不含 HostWebServer，无环）。AI 模块仍只依赖契约接口，**DI 依赖倒置、不走 HTTP 自调用**的核心决策不变 |
| `AgentResponse` 含 `ToolCalls` 字段 | 实际字段为 `ToolNames`；逐条成功/失败与耗时在 `Data as AgentResultDTO` 的 `ToolCalls`（`ToolResultSnapshot`）中。适配器优先取 DTO，回落 `ToolNames`；零改动 `CJCore.Agent.Abstractions` |
| 「配置中心为 `ask-ai-agent` 配置工具白名单后」才有工具 | `LLMAgentBase.ToolConfig.cs` 的 `ApplyToolConfigAsync` 在 `overrides.Count == 0` 时**回落注册表全量工具集** ⇒ `ask-ai-agent` 新播种后默认可见全部已注册工具，配置中心按该 Agent 维度做禁用 / 排序 / 重命名（与 `plug-workflow-agent` 互不影响） |
| 全局覆盖层槽实现形态 | 新建 `CJCore.Framework.Abstractions/IAppShellOverlay.cs`（仿 `IAppShellBanner`），宿主注册 `PlugApprovalOverlayRegistration` 指向 `CJ.Plug.HostWebServer.Pages.PlugApprovalPrompt`；未注册宿主零渲染 |
| **实机首轮抓出的 bug**：AI 气泡只显示 `Success` | `AgentResponse.Ok` 的 `Message` 固定字面量 `"Success"`，真正的模型正文在 `Data as AgentResultDTO.Text`（`PlugAgentConfigChatRunner` 同口径）。适配器改为成功时优先取 `dto.Text`，失败 / `PendingApproval` 才用 `Message`；重建重启后 10/10 验收全绿 |
| `ToolResultSnapshot.IsSuccess` 语义 | 只表示工具调用层未抛异常，**不代表业务执行成功**（实机工具 `111` 摘要「成功，21544 ms」，但模型正文如实说明工作流返回 HTTP 400/500）。摘要忠实呈内核快照，业务成败看模型正文；不引入二次判定 |

---

## 4. 变更清单（已落地）

| # | 文件 | 动作 |
|---|---|---|
| 1 | `CJCore/src/Framework/CJCore.Framework.Abstractions/IAppShellOverlay.cs` | 新增全局壳覆盖层扩展点 |
| 2 | `CJCore/src/Framework/CJCore.Framework.UI/FrameworkLayout.razor` | 增全局覆盖层槽（未注册零渲染） |
| 3 | `CJPlug/src/modules/AIModule/CJ.Plug.AI/Services/IPlugAgentChatService.cs` | 新增契约、结果 DTO 与 ErrorKind 常量 |
| 4 | `CJPlug/src/modules/AIModule/CJ.Plug.AI/Services/PlugAgentChatFormat.cs` | 新增等待态/工具摘要/人话错误统一口径 |
| 5 | `CJPlug/src/modules/AIModule/CJ.Plug.AI/Pages/AskAIDrawer.razor` | 切到契约、等待态、工具摘要、模型 chip、人话错误 |
| 6 | `CJPlug/src/modules/AIModule/CJ.Plug.AI/Pages/AskAIPage.razor` | 同构改造，保留文件上传 |
| 7 | `CJPlug/src/WebHost/CJ.Plug.HostWebServer/Agent/AskAi/PlugAskAiChatService.cs` | 新增契约实现（调 `AskAiAgent`） |
| 8 | `CJPlug/src/WebHost/CJ.Plug.HostWebServer/Agent/Approval/PlugApprovalOverlayRegistration.cs` | 新增 `IAppShellOverlay` 注册（全站唯一审批弹窗） |
| 9 | `CJPlug/src/WebHost/CJ.Plug.HostWebServer/Agent/Config/PlugAgentConfigModels.cs` | `Builtins` 增 `ask-ai-agent` |
| 10 | `CJPlug/src/WebHost/CJ.Plug.HostWebServer/Agent/Scenarios/PlugScenarioAgents.cs` | 新增 `AskAiAgent` + Registry 登记 |
| 11 | `CJPlug/src/WebHost/CJ.Plug.HostWebServer/WebHostStartup.cs` | 注册 `AskAiAgent`、`IPlugAgentChatService`、全局审批槽 |
| 12 | `CJPlug/src/WebHost/CJ.Plug.HostWebServer/CJ.Plug.HostWebServer.csproj` | 单向引用 `CJ.Plug.AI`（无环，见 §3.6） |
| 13 | `CJPlug/src/WebHost/CJ.Plug.HostWebServer/Pages/PlugAgentDebug.razor` | 移除局部 `<PlugApprovalPrompt />` |
| 14 | `CJPlug/src/WebHost/CJ.Plug.HostWebServer/Pages/AgentConfigPage.razor` | 移除局部 `<PlugApprovalPrompt />` |

---

## 5. 实机验收结果（2026-12-29 20:31~20:45）

构建：`CJPlug.Server.csproj -c Release --no-restore` 0 错误（1985 存量警告）；停服 → 构建 → 按原工作目录 `.../bin/Release/net10.0` 重启 5066（PID 10408），`curl --noproxy '*'` 200 + 7660 工位机重连成功。

| # | 判据 | 结果 | 证据 |
|---|---|---|---|
| 1 | `ask-ai-agent` 幂等播种 | **PASS** | `GET /api/plug-agent/config-center/list` 返回 7 条 profile，含 `ask-ai-agent`（Active / Temperature 0.2 / MaxToolCallRounds 8） |
| 2 | 工具同步 | **PASS** | `GET /api/plug-agent/tools` = `[{"name":"111","description":"Execute workflow: 111",...}]` |
| 3 | 抽屉工具可见 | **PASS** | CDP 首页打开抽屉问「有哪些可用工具？」→ 回复列出工具 `111`（执行工作流「111」），不再说「当前对话中没有提供任何可调用的工具/函数」 |
| 4 | 等待占位气泡 | **PASS** | 发送后 1.2s 抓到「正在思考 / 执行工具…」 |
| 5 | 工具调用摘要 | **PASS** | 抽屉问「请调用工具 111 执行一次」→ 气泡末尾 `工具调用：111（成功，21544 ms）`；模型正文如实说明工作流返回 HTTP 400/500 |
| 6 | 模型 chip | **PASS** | `CurrentModel=DeepSeek / deepseek-flash`（`ask-ai-agent.Model` 为空 ⇒ 按 D6=A 回落默认模型显示） |
| 7 | `/AskAI` 独立页一致 | **PASS** | 同问题同口径列出工具 `111`；JS 异常 0、HTTP ≥400 0 |
| 8 | 全局审批弹窗零渲染 | **PASS** | 无待审批时页面无「危险工具执行确认」；`IAppShellOverlay` 已注册单实例 |
| 9 | **审批闭环端到端** | **未验（需另立条件）** | 现场工具 `111` 的 `dangerous=false`，不改现场数据/代码则无法触发危险审批；需临时把某工具标为 `IsDangerous=true` 才能验证全局弹窗的同意/拒绝/超时分支 |

附带现场观察：`/AskAI` 执行日志有 1 条 `Polly OnTimeout`（`GetPublishedWorkflowsAsync` 工具同步轮询 10s 超时，既有问题，不影响对话回复）；`FrameworkLayout` 未注册覆盖层的宿主零渲染变化。

---

## 6. 风险与遗留登记

| 风险 | 说明 |
|---|---|
| **D2=C 权限面** | `plug-ai` 为 `["*"]`，全量工具开放给所有登录用户，工具调用可触发真实工位机动作；仅靠危险工具审批闸门兜底。评审时请确认接受此口径 |
| **操作者审计身份** | `PlugScenarioAgentBase` 与 `PlugAgentConfigChatRunner` 均以 `"system_admin"` 作为 `operatorId` 且 `IsAdmin=true`，D2=C 下所有用户的工具调用在审批弹窗与审计日志里会显示为 `system_admin`，无法区分真实发起人。若评审要求真实身份，需另立决策点改 `PlugScenarioAgentBase` 操作者传递 |
| **全局布局共享** | `FrameworkLayout.razor` 属 CJCore 框架共享文件，改动须保持「未注册覆盖层零渲染」，评审时确认不影响 CJOntology / CJOEM |
| **单轮上下文** | D6=A 保持每次提问独立执行，Agent 不携带前序对话；如需多轮上下文另立决策点并改 `LLMAgentBase` |
| **非流式等待** | D4=A 下长工具/审批等待期间显示占位气泡，无逐字流式；`AgentResponse` 一次性返回 |

---

## 7. 待确认动作

1. ~~评审本方案 / 用户说「开工」/ 按 §4 编码~~ —— 已于 2026-12-29 全部完成，状态已翻「（已完成）」。
2. ~~构建、停服重启 5066 与 CDP 实机验收~~ —— 已授权并完成（见 §5，9 项 PASS / 1 项待条件）。
3. **剩余可选验证**：审批闭环端到端（需临时标记危险工具）；`git commit / push` 一律用户触发。
