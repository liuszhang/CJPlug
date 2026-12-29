# CJPlug Agent 配置中心与全场景 Agent 化方案（内核单轨）

> 状态：已完成评审（D1=A 内核单轨、D2=B 全 5 场景+审批门控、D3=B SignalR 同步确认+自动续跑） · 日期：2026-12-29 · 适用：CJPlug 5066 / 工位机 StationApiServer 7660
> 参照：`CJOntology/docs/（已完成）Agent配置中心提示词模型工具技能统一方案-20261112.md`、`CJPlug/docs/（进行中）CJPlug接入CJCore实施计划-20261029.md`（B2 / P8.3 / P8.4）

## 1. 结论与 D1 口径

D1 定为 **A（内核单轨）**：在 5066 宿主内建 `AgentProfiles` 单一真相 + 卡片化配置中心 + `api/plug-agent/config-center/*`，所有场景 Agent 统一走 CJCore `LLMAgentBase<TConfig>` + `IToolRegistry` + `ILLMChatService`；**不引入 CJOntology 的 DSH 内核轨**，不整包照搬其 1346 行端点。

目标态一句话：用户在配置中心按场景管理「提示词 / 模型 / 工具白名单 / 启停」，各业务场景的边缘调用全部收敛为 `LLMAgentBase` 的子类或入口，LLM 与工具执行共用同一条受控链。

### 1.1 现状取证（为什么不能只改一处）

| 维度 | CJCore 统一体系 | CJPlug 现状 | 证据 |
|---|---|---|---|
| 执行框架 | `LLMAgentBase<TConfig>`：多轮工具循环、轮次上限、危险工具中断、`IConfirmationGateway` / `IPendingApprovalStore`、`TokenJuice` 压缩 | 仅 `PlugWorkflowAgent` 1 个子类，且仅 `/debug/plug-agent` 调试页可用，`IsDangerous=false` | `CJCore/src/Modules/Agent/CJCore.Agent.Abstractions/LLMAgentBase.cs`、`LLMAgentBase.Core.cs:64-89`；`CJPlug/src/WebHost/CJ.Plug.HostWebServer/Agent/PlugWorkflowAgent.cs:22-24` |
| LLM 客户端 | `AddCJCoreLLM` / `ILLMChatService` / `LLMClient`（端点规范化、协议适配、`LlmCallGuard` 看门狗与重试） | 主服 `Program.cs` 零命中；仅 `WebHostStartup.cs:390-391` 局部 `AddLLMChatService<PlugLlmConfigReader>()` | `CJCore/src/Modules/LLM/CJCore.Modules.LLM/CJCoreLLMModuleExtensions.cs:20`、`WebHostStartup.cs:390-394` |
| LLM 配置真源 | `LLM_LlmProviders` / `LLM_LlmModelConfigs` / `LLM_McpServerConfigs` | `LlmProviders` / `LlmModelConfigs` / `McpServerConfigs` / `McpConfigPaths` + `/api/llm` 页 | `CJCore/.../LLMModuleDbConfig.cs:24,35,49`；`CJPlug/.../LlmConfigDbConfig.cs:11-14` |
| 业务旁路 | — | ① `AiWorkflowBuilderService` → `OllamaSharp` 硬编码 `localhost:11434/qwen3:4b`；② `CJ.Plug.AIChat` → MEAI `IChatClient` 硬编码；③ `LLMPlugCommonExecuteService` → 裸 `HttpClient` 自拼 `/v1/chat/completions`；④ `DeepSeekService.OpenRouter.cs` → 裸 `HttpClient`（`:26` 硬编码密钥） | 上轮 LLM 调用取证清单；`DeepSeekService.cs:7,10`、`DeepSeekService.OpenRouter.cs:24-26` |
| 工具面 | `IToolRegistry`（static ∪ dynamic）、`IAgentToolConfigProvider` 按 Agent 裁剪 | P8 供给侧已就绪（`DefaultToolRegistry` + `PlugMcpToolSyncService` + `PlugMcpToolExecutor`），缺消费方与白名单落库 | `WebHostStartup.cs:364-377`；`CJCore/.../IToolRegistry.cs:8-20`、`IAgentToolConfigProvider.cs:33-39` |
| 权限 | `RequireModuleAccess` + `IModuleAccessDeclaration` + `NeedsIdentity` ① 分支 | 已有 `plug-agent`、`plug-agent:tools` 键；`/api/plug-agent` 已在 ① 分支 | `WebHostStartup.cs:67-101,401-404,564-577` |

结论：CJPlug 不是「没接 CJCore」，而是**只接了 Agent 消费链的一段**；配置、模型策略与 4 条业务调用仍是自留地。CJOntology 的做法是「`AgentProfiles` 单一真相 + 按 Agent 治理提示词/模型/工具/技能 + 按场景派发」，这套治理口径可以移植，但实现只需复用 CJCore 已给的扩展点。

## 2. 架构设计（内核单轨）

```
                    ┌───────────────────────────────────────────────┐
                    │  Agent 配置中心  /admin/agent-config           │
                    │  卡片：提示词 | 模型 | 工具白名单 | 对话 | 启停   │
                    │  API: /api/plug-agent/config-center/*          │
                    └──────────────────────┬────────────────────────┘
                                           │ 读写
                    ┌──────────────────────▼────────────────────────┐
                    │  单一真相：AgentProfiles (+Prompts/ToolConfigs) │
                    │  挂在 DataDbContext（IModuleBusinessDbConfig） │
                    │  PlugAgentCatalog 代码目录播种（Builtin）       │
                    └──────────────────────┬────────────────────────┘
                        ┌──────────────────┴──────────────────┐
                        │ IAgentConfig 动态实现                 │ IAgentToolConfigProvider
                        │ (DbPlugAgentConfig)                  │ (DbPlugToolConfigProvider)
                        ▼                                      ▼
              ┌──────────────────────────────────────────────────────┐
              │  LLMAgentBase<DbPlugAgentConfig>  统一执行链          │
              │  多轮循环 / 轮次上限 / IsDangerous fail-closed        │
              │  IConfirmationGateway + IPendingApprovalStore（D3=B） │
              └─┬─────────────────────────┬───────────────────────┬─┘
                │ ILLMChatService         │ IToolRegistry         │ ISessionStore
                ▼                         ▼                       ▼
     CJCore LLMClient              static 工具 ∪ dynamic       会话持久化
     LlmCallGuard/看门狗           PlugMcpToolSyncService      （可选，Phase 2）
     协议归一 / TokenJuice         PlugMcpToolExecutor → MCP → 工作流 → 工位机
```

### 2.1 数据模型（精简对齐 CJOntology，不引入项目域/技能体系）

在 `CJPlug` 新增 Agent 配置模块，经 `IModuleBusinessDbConfig` 汇入 `DataDbContext`（P4 既有数据底座，不新建第二套库），表落在 `CJPlug/Data/main.db`：

| 表 | 关键列 | 说明 |
|---|---|---|
| `PlugAgentProfiles` | `AgentKey`(唯一)、`Name`、`Description`、`Icon`、`ScenarioKey`、`Status`(Active/Disabled)、`Source`(Builtin/User)、`SystemPrompt`、`Provider`、`Model`、`Temperature?`、`MaxToolCallRounds?`、`SortOrder`、`Version`、`UpdatedAt` | 唯一真相；`ScenarioKey` 对应第 3 节场景 |
| `PlugAgentToolConfigs` | `AgentKey`、`ToolName`、`IsEnabled`、`SortOrder`、`DisplayName?`、`Description?` | 供 `DbPlugToolConfigProvider` 实现按 Agent 白名单/排序/改名，对应 `ToolConfigOverride` |
| `PlugAgentAuditLogs` | `AgentKey`、`Action`、`Operator`、`BeforeJson`、`AfterJson`、`CreatedAt` | 写操作留痕，对齐 CJOntology 配置中心审计 |
| `PlugPendingApprovals` | `ApprovalId`、`AgentKey`、`ToolName`、`ArgsJson`、`UserId`、`ResumeContextJson`、`Status`、`ResultSummary`、`CreatedAt`、`HandledAt` | D3=B 审批落库与精确续跑依据，见 §6.2 |

对齐 CJOntology 的 `AgentProfileEntity` 核心字段（Key/Name/Description/Icon/Status/Model/Temperature/MaxToolCallRounds/SortOrder/Version），**刻意不移植** `OwnerProjectCode`、`Availability`、`GraphPolicy`、`ContextPolicy`、`Skill*` —— CJPlug 无项目域与技能仓库，移植只会产生空列和空 UI。

### 2.2 运行期桥接（全部用 CJCore 现成扩展点，零改 CJCore）

| 扩展点 | CJPlug 实现 | 行为 |
|---|---|---|
| `IAgentConfig` | `DbPlugAgentConfig(AgentKey, IAgentProfileStore)` | 从 `PlugAgentProfiles` 读 SystemPrompt / Model / Temperature / MaxToolCallRounds；行不存在或 `Status != Active` → fail-closed 不执行 |
| `IAgentToolConfigProvider` | `DbPlugToolConfigProvider` | `GetOverridesAsync(agentName)` 读 `PlugAgentToolConfigs` 交 `LLMAgentBase.ApplyToolConfigAsync` 裁剪；未配置 = 沿用注册表默认 |
| `ILLMConfigReader` | 保留 `PlugLlmConfigReader` 直到 Phase 0 完成，之后切 `DbLLMConfigReader` | 见 §2.3 Phase 0 |
| `IToolRegistry` | 沿用 `DefaultToolRegistry` + `PlugMcpToolSyncService` | 不新增第二套工具注册 |
| `IConfirmationGateway` | `PlugSignalRConfirmationGateway` | D3=B：SignalR 弹窗同步确认，30s 超时 / 离线 / 无权限一律 `false` |
| `IPendingApprovalStore` | `PlugPendingApprovalStore` | D3=B：落 `PlugPendingApprovals` 表，供精确续跑与审计，不注册内存实现 |

参照实现：`CJOntology.Agent.Model/DbAgentToolConfigProvider.cs:18-59`（Singleton + 每次 `CreateAsyncScope()` 解析 `DbContext`，避免 Agent 为 Singleton 时的 captive dependency；字段与 `ToolConfigOverride` 一一对应）。CJPlug 统一用 `AgentKey` 同时作 `PlugAgentProfiles.AgentKey` 与 `IAgentConfig.AgentName`，规避 CJOntology `AgentKeyAlias.Normalize`（`:40-43`）那套「规范键 vs 运行名」双键漂移。

`PlugWorkflowAgent` 作为首个迁入者：去掉硬编码 `PlugAgentConfig`，改由 `DbPlugAgentConfig("plug-workflow-agent")` 注入，行为与现有调试页保持一致（回归基线）。

### 2.3 分阶段实施

| 阶段 | 内容 | 交付判据 |
|---|---|---|
| **Phase 0：B2 LLM 配置归一（前置）** | 主服启用 `AddCJCoreLLM`；`LLM_*` 表成为唯一模型真源；`/api/llm` 配置页与 `PlugLlmConfigReader` 改为读 CJCore 表；保留 PDZ 变量作为 `LLMPlug` per-plugin 覆盖例外 | 主服 `ILLMChatService` 可用；`LlmProviders/LlmModelConfigs` 与 `LLM_LlmProviders/LLM_LlmModelConfigs` 不再双写；`DeepSeekService.OpenRouter.cs:26` 硬编码密钥清理另立工单 |
| **Phase 1：配置中心骨架** | `PlugAgentProfiles` 等三表 + `PlugAgentCatalog` 播种 + 桥接实现 + `/admin/agent-config` 卡片页 + `api/plug-agent/config-center/*` + 权限键声明与菜单 + `PlugWorkflowAgent` 迁入 | 配置中心可改提示词/模型/工具白名单并即时生效；连续重启幂等；`plug-agent-config` 写键进权限矩阵且经 `NeedsIdentity` ① 分支 |
| **Phase 2：全 5 场景 Agent 化 + 审批门控（D2=B / D3=B）** | 同步完成 `LogDiagnosis` / `WorkflowBuilder` / `WorkflowLLM` / `KnowledgeChat` / `StationOps` 五场景迁移，并同批落地 SignalR 同步确认 + 批准后自动续跑，`StationOps` 的工位机 CMD/Python/REST/CATIA/NX 工具标 `IsDangerous=true` | 五条业务调用全部收敛到 `LLMAgentBase`；危险工具未实时确认不执行，审批留痕可查，确认后精确执行一次 |

### 2.4 权限与门控（必须同批落地，否则重演历史坑）

- 权限键族挂在 `plug-agent-config` 下（读）、`plug-agent-config:prompt-write` / `:tool-write` / `:agent-write` / `:approve`（写与审批），`roles=["system_admin"]`；页面 `[CJCore.Framework.Abstractions.ModuleAccess("plug-agent-config", "system_admin")]`，菜单 `AccessKey="plug-agent-config"`，`IModuleAccessDeclaration` 三处同键。
- 端点路径统一前缀 `/api/plug-agent/config-center/*` ⇒ 自动命中 `WebHostStartup.NeedsIdentity` ① 分支（`:82` 已含 `/api/plug-agent`），避免「声明了 `RequireModuleAccess` 却落 ② 分支 ⇒ 恒 500」。
- 高危约束：`PlugWorkflowAgent.cs:22` 当前 `IsDangerous=false`，`LLMAgentBase` 对 `IsDangerous=true` 的工具是 fail-closed。按 D2=B，5 场景同步迁移，`StationOps` 接工位机真实执行工具前**必须**完成 D3=B 审批门控，不能靠「调试页手工确认」兜底。
- ⚠ **内核两条危险工具路径语义不同，不能混用 pass-through 网关**（已核实）：
  - LLM 编排路径（`LLMAgentBase.ToolLoop.cs:180-201`）：`ConfirmAsync=false` 直接拒绝；`ConfirmAsync=true` **仍不执行**，而是写 `IPendingApprovalStore.DefineAsync` 并返回 `LoopResult.PendingApproval`（同轮其余工具调用全部丢弃，fail-closed）；
  - 直通道（`LLMAgentBase.ToolInvocation.cs:42-49`）：`ConfirmAsync=true` **立即真正执行工具**；`CJOntology` 的 `ApprovalFlowConfirmationGateway.cs:26-36` 恒返回 `true`（pass-through），若照搬到直通道等于「无审批裸奔」。
  - 因此 CJPlug 的 `PlugSignalRConfirmationGateway` 在两条路径都以「在线实时确认」为放行前提，且 LLM 路径另配精确续跑闭环（见 §6）。

## 3. 功能场景 Agent 化清单（Phase 2）

| ScenarioKey | 场景 Agent | 迁移来源（现调用） | 工具池 / 风险 | D2=B 处置 |
|---|---|---|---|---|
| `LogDiagnosis` | 日志诊断 | 日志空间 + 工位机 `StationLogs`（人工检索） | 只读日志检索，低风险 | Phase 2 同批迁移 |
| `WorkflowBuilder` | 工作流生成 | `AiWorkflowBuilderService.cs:45` → `_deepSeekService.Ask()`（`OllamaSharp` 硬编码） | 工作流创建/保存 API，副作用中等 | Phase 2 同批迁移 |
| `WorkflowLLM` | 工作流 LLM 插件 | `LLMPlugCommonExecuteService.cs:44-47,102-135`（裸 HttpClient + PDZ 变量） | 保留 PDZ 变量覆盖，执行换 `ILLMChatService` | Phase 2 同批迁移 |
| `KnowledgeChat` | 知识问答 | `CJ.Plug.AIChat/ServiceCollectionExtensions.cs:15-30`（MEAI `IChatClient` + 本地向量库） | 检索/入库工具；向量库沿用 | Phase 2 同批迁移 |
| `StationOps` | 工位机运维 | StationManage / ToolDeploy / CMD / Python / REST / CATIA / NX | ⚠ 可执行真实工位机命令，全部标 `IsDangerous=true` | Phase 2 同批迁移，**与 D3=B 审批门控一并上线**，未实时确认不得下发 |

每个场景 Agent 都是 `LLMAgentBase<DbPlugAgentConfig>` 的薄子类（对齐 `PlugWorkflowAgent` 的写法：只装 `AgentRequest`、交回 `AgentResponse`），由 `PlugAgentCatalog` 声明式播种到 `PlugAgentProfiles`，不散落硬编码 Prompt。

## 4. 不变项与风险

- 不改 CJOntology，不引入 DSH 内核轨；不改现场 `appsettings.json`、`Data/` 与工位机安装布局。
- 现有 4 条旁路在 Phase 0/2 完成前保持原行为，不搞「半迁双跑」；`LLMPlug` 的 PDZ 变量覆盖作为显式例外保留。
- Phase 0 切模型配置真源、Phase 1/2 新增四表，均涉及 `Data/main.db` ⇒ 每个阶段实施前停服并整库备份（含 `-wal`/`-shm`），经显式授权后方可执行。
- D2=B + D3=B 的风险集中点：`StationOps` 与 SignalR 同步确认/精确续跑必须**同批上线**，且直通道不得绕过审批（见 §2.4、§6）。
- 编码与实施：**不编码、不构建、不运行、不 commit / push**，直至「评审通过，开始编码」及每阶段停服/构建/运行授权。

## 5. 决策点 D2（已定 B）：全 5 场景 + 审批门控同批落地

| 选项 | 范围 | 结论 |
|---|---|---|
| A | 低风险 2 场景先行 | 未选 |
| **B** | **一次覆盖全部 5 个场景（含 `StationOps`），同步实现审批门控** | **已拍板**：Phase 2 按 §3 全表推进，审批门控作为 `StationOps` 上线前置闸门 |
| C | 仅 `PlugWorkflowAgent` 迁入 | 未选 |

## 6. 决策点 D3（已定 B）：SignalR 同步确认 + 批准后自动续跑

| 选项 | 做法 | 结论 |
|---|---|---|
| A | 挂起审批队列（两段式） | 未选 |
| **B** | **浏览器同步确认（SignalR 弹窗，30s 超时拒绝）+ 批准后自动续跑闭环** | **已拍板**：危险工具触发即推确认框，操作者在线点「同意执行」后落地并精确续跑该条工具调用 |
| C | 角色分级 | 未选 |

### 6.1 内核硬约束（已核实，决定续跑只能这么做）

| 事实 | 证据 | 对 D3=B 的影响 |
|---|---|---|
| `LLMAgentBase.ExecuteAsync` 非 virtual，`ExecuteCoreAsync` / `RunAgentLoopAsync` 为 private | `LLMAgentBase.Execution.cs:32,72`、`LLMAgentBase.ToolLoop.cs:54` | **CJPlug 子类无法覆盖危险工具循环**，不能把 LLM 路径改成「确认后同轮直接执行」 |
| LLM 编排路径 `ConfirmAsync=true` 仍不执行工具，写 `IPendingApprovalStore.DefineAsync` 并 `return LoopResult.PendingApproval`，同轮其余工具丢弃；调用方拿到 `AgentResponse.RequiresApproval=true, ApprovalId` | `LLMAgentBase.ToolLoop.cs:180-201`、`LLMAgentBase.Execution.cs:145-155`、`AgentResponse.cs:51-52` | 同步确认网关返回 `true` 后，必须配「批准后自动续跑」，否则工具永远停在挂起态 |
| 直通道 `ConfirmAsync=true` 立即真正执行工具 | `LLMAgentBase.ToolInvocation.cs:42-49` | 直通道无需续跑；但**不得使用 CJOntology pass-through 网关**（无连接/超时一律 `false`） |

### 6.2 D3=B 落地设计（零改 CJCore）

1. **`PlugSignalRConfirmationGateway : IConfirmationGateway`**（Singleton）
   - `ConfirmAsync(toolName, arguments, UserContext?, timeoutSeconds=30)`：经 `/mainHub` 维护的 `UserId → ConnectionId(s)` 映射向在线操作者推 `ConfirmToolCall`（含 `confirmationId`、工具名、参数 JSON、发起人、30s 倒计时）；用 `TaskCompletionSource<bool>` 等待前端 `ConfirmToolCallResult`。
   - 同意 → `true`；拒绝 / 超时 / 无在线连接 / 无审批权限 → `false`（内核直接拒绝，fail-closed，不入审批队列）。
   - 多连接向该用户全部在线连接广播，首个响应生效；同一 `confirmationId` 以原子状态防重复裁决。
   - 审批权键：`plug-agent-config:approve`（`roles=["system_admin"]`），进权限矩阵；`/mainHub` 走 `NeedsIdentity` ② 分支，Hub 方法自身须做身份与角色校验，不依赖 HTTP 授权中间件。
2. **`PlugPendingApprovalStore : IPendingApprovalStore`**（Singleton，经 `IServiceScopeFactory` 读 `PlugPendingApprovals` 表）
   - 参照 CJOntology `DbPendingApprovalStore` 的 Singleton + scope 模式（`LlmAgentPipelineExtensions.cs:97-109`）；**现场必须落库，不注册 `InMemoryPendingApprovalStore`**（重启丢待审批）。
   - 表列见 §2.1；`ResumeContextJson` 保存场景 Agent 名、原始问题、OperatorId、SessionId。
3. **`PlugApprovalResumeService`（批准后自动续跑）**
   - 操作者点「同意执行」后：`ConfirmAsync` 返回 `true` → 内核落 `DefineAsync` → 前端拿 `ApprovalId` 自动调 `ApproveAsync(approvalId)`（或由 Hub 的 `ConfirmToolCallResult` 驱动同一原子流程）。
   - 续跑**只精确执行这一条已批准的工具调用**：`IToolRegistry.Resolve(toolName)?.ExecuteAsync(argsJson, ToolExecutionContext)`，带 `OperatorId`、写 `AgentLog` 与审计、更新 `Status=Executed/Failed` + `ResultSummary`；不整轮重跑 Agent。
   - **为什么不整轮重跑**：重跑会再次调 LLM，可能改选工具或改参数，引入不可预期的二次副作用；精确执行已批准调用，结果确定、审计一一对应。
   - 执行失败/超时：`Status=Failed`，前端提示，不自动重试；拒绝：`Status=Rejected`，工具不执行。
   - `StationOps` 的 CMD/Python/REST/CATIA/NX 工具全部 `IsDangerous=true`，均经此闭环，无绕过口。

### 6.3 D3=B 验收判据

| 用例 | 期望 |
|---|---|
| 危险工具 + 操作者在线点「同意」 | `ConfirmAsync=true` → `PendingApproval` 落库 → 自动 `ApproveAsync` → 工具精确执行一次、`Status=Executed`、工位机侧可见执行记录 |
| 危险工具 + 点「拒绝」 | `ConfirmAsync=false` → 内核返回「被确认闸门拒绝」，工具零执行、不入队 |
| 危险工具 + 无在线连接 / 30s 无响应 | `ConfirmAsync=false`（fail-closed），工具零执行 |
| 直通道调用危险工具 | 同走 SignalR 同步确认；超时/无连接拒绝，无 pass-through 裸奔 |
| 无 `plug-agent-config:approve` 角色 | 弹窗无裁决权、Approve 端点 403 |
| 服务重启后查 `PlugPendingApprovals` | 记录仍在（DB 持久化），不丢审计 |

## 7. 实施与实测收口（2026-12-29 15:33）

### 7.1 四条业务旁路收敛（Phase 2 补全）

| 旁路 | 旧值 | 新值 | 效果 |
|---|---|---|---|
| `AiWorkflowBuilderService.cs` | `_deepSeekService.Ask()`（`OllamaSharp` 硬编码） | 按 Scope 解析 `ILLMChatService.CompleteAsync` | 统一读 `LLM_*` 默认模型 |
| `LLMPlugCommonExecuteService.cs` | 裸 `HttpClient` 自拼 `/v1/chat/completions`；配置不全即报错 | PDZ 显式 `LLMUrl+LLMModel` 时保留裸 HTTP（保 `reasoning_content` 思考输出例外）；否则走 `ILLMChatService` | 模型真源归一 + 显式覆盖例外不退化 |
| `CJ.Plug.AIChat/ServiceCollectionExtensions.cs` | 硬编码 `OllamaApiClient(localhost:11434, qwen3:4b)` | 新增 `CoreLlmChatClientAdapter : IChatClient` 委托 `ILLMChatService`（含 tools / JsonMode / 流式）；embedding 与向量库沿用 Ollama | 对话出站归一，检索能力不变 |
| `DeepSeekService.OpenRouter.cs:26/133/231` | 三处硬编码 OpenRouter API Key | `ResolveOpenRouterApiKey()` 读参数/`CJPLUG_OPENROUTER_API_KEY`/`OPENROUTER_API_KEY`，否则 fail-fast | 密钥清零（`CJPlug/src` grep `sk-or-v1-` 零命中） |

### 7.2 实施中实测发现并修复的 4 个真缺陷

1. **独立宿主 5066 批量归档闸门 fail-fast**：Phase 0 从 `ConfigModuleApiServices()` 删 `AddLlmConfigModuleApiServices()` 时连旧 `LlmConfigDbConfig` 模型登记一起丢失 ⇒ `DataDbContext` 缺 4 张历史表、判「模型整体回退」删表 4 张 ≥ 阈值 3 ⇒ 中止启动。修法：`ModuleConfig.cs:100` 补回 `services.AddSingleton<IModuleBusinessDbConfig, LlmConfigDbConfig>()`（与 `ConfigModuleDbConfigServices` 同集合），**不放行 `CJ_MASS_ARCHIVE_ALLOW`**；DB `sqlite_master` 自证 4 表仍在。
2. **LLM 种子失败 `NOT NULL constraint failed: LLM_LlmModelConfigs.SupportsThinking`**：F1 自研 diff 建表路径只认 `GetDefaultValueSql()`，而 `LLMModuleDbConfig.cs` 用 `HasDefaultValue(false)` ⇒ 建出 `NOT NULL` 无 `DEFAULT` 列，EF 因 `OnAdd` 省略该列 ⇒ 种子失败、`LLM_*` 三表全空。修法：4 个非空列改 `HasDefaultValueSql("false"/"30")`（SQLite/PG 均合法）；下次启动自动迁移重建表并补齐默认值，`LLM_LlmProviders=6 / LLM_LlmModelConfigs=7`，`[Seed] Failed=0`。
3. **`/api/llm/*` 未映射**：Phase 0 只调了 `AddCJCoreLLM()`，漏调 `app.MapCJCoreLLM()`，且 `NeedsIdentity` ① 分支缺 `/api/llm` ⇒ 请求落 catch-all 返回 `text/html` 假 200。修法：`WebHostStartup.cs` ① 分支补 `/api/llm`，`MapPlugWebHost` 补 `app.MapCJCoreLLM()`。
4. **映射后 Swagger v1 500**：NSwag 报 `The operation 'CreateMcpServerConfig' has more than one body parameter`（`LLMConfigApi.cs:282,298` 的 `DbContext db`/`IServiceProvider sp` 被 ApiExplorer 当 body）。修法：两处服务参数显式 `[FromServices]`；`/swagger/v1/swagger.json` 500 → 200/292 paths。

### 7.3 实测结果

- 构建：`CJPlug.Server` Release **0 错误**（新增文件 0 警告；58 条均为存量模块既有警告）。
- 数据备份：`CJPlug/Data/_backup/20261229-agent-phase2/`（main.db 三件套，md5 `e682f143d3beeaf32c614d7c68edf696`），未搬库、未放行批量归档。
- 全链回归：**HTTP/API/SignalR/DB 25/25 PASS** + **CDP 7/7 PASS**（0 JS 异常、0 HTTP≥400）+ Agent/LLM 专项 **10/10 PASS** + `/admin/agent-config` CDP 渲染 PASS（0 异常、0 失败请求）。
- Agent/LLM 专项要点：配置中心 `list` 6 个内置 Agent；未登录访问配置中心/审批端点 302；管理员 `approvals/pending`、`approvals`、`audit` 均 200；`/api/llm/getAllProviders` 6 条、`getDefaultModelInfo` 返回 `qwen3:4b`；`PlugAgentProfiles=6`，四张 Agent 表与 `PlugPendingApprovals` 落盘。

### 7.4 直通道入口补全（D3=B 实机回归所需）

为实机覆盖「直通道危险工具同走 SignalR 同步确认」，给配置中心场景对话补一个受权限保护的显式直调入口（仍走 `LLMAgentBase.HandleDirectToolCallAsync` → `IConfirmationGateway`，不绕门）：

- `PlugScenarioAgents.cs`：抽出 `RunCoreAsync`，新增 `RunDirectToolAsync(toolName, parameters, operatorId)`，构造 `AgentRequest.DirectTool`。
- `PlugAgentConfigCenterEndpoints.cs`：`PlugAgentChatDto` 增 `DirectTool` / `Parameters`；`{agentKey}/chat` 按 `DirectTool` 分流（端点原有 `RequireModuleAccess("plug-agent-config", roles:["system_admin"])` 不变）。

### 7.5 D3=B 危险工具审批闭环实机回归（2026-12-29 15:53，7/7 + 重启持久化 PASS）

现场默认 LLM（本地 Ollama `localhost:11434/qwen3:4b`）无模型缓存、`OmniRoute:20128` 未运行，故用**确定性 OpenAI 兼容 SSE stub** 仅替换 LLM 决策输出；其余全部为真实链路：真实 5066 宿主、真实 `PlugScenarioAgentRegistry` / `LLMAgentBase.ToolLoop` / `DefaultToolRegistry`、真实 `MCPTools` 动态工具 `111` 临时标 `isDangerous=true`、真实 `/mainHub` + `PlugApprovalPrompt.razor` CDP 弹窗、真实 `PlugPendingApprovals` SQLite 表、真实 `/api/plugbridge/call`。测试结束 stub 已停止，两项临时 DB 配置按原快照精确恢复并自证（`/api/plugbridge/tools` 回 `isDangerous=false`，默认模型回 `qwen3:4b`）。

| 判据 | 实测结果 | 硬证据 |
|---|---|---|
| C00 危险标记同步 | PASS | `config-center/list` 显示工具 `111` `dangerous=true` |
| C01 在线同意→精确执行一次 | PASS | CDP 弹窗出现 `111`；`approvals/decide=true` 200；`PlugPendingApprovals` 新增 1 行 `Status=Executed`、`ResultSummary` 含真实执行回执 `[CJPlug] 工具 111` |
| C02 拒绝→零执行不入队 | PASS | 确认弹窗出现后 `decide=false`；响应「操作 '111' 被确认闸门拒绝」；审批表零新增 |
| C03A 无在线会话 fail-closed | PASS | 关闭 CDP 浏览器后请求：无 pending、审批表零新增、返回被拒 |
| C03B 30s 超时 fail-closed | PASS | 在线但不裁决，30s 后自动拒绝；审批表零新增 |
| C04 直通道同走同步确认 | PASS | `DirectTool=111` 触发弹窗；批准后直接执行工具返回 `[CJPlug] 工具 111` 响应，非 `PendingApproval`；无 `PlugPendingApprovals` 新增（直通道不经 DefineAsync） |
| C05 无 approve 角色 | PASS | 未登录 `approvals/decide` 401、`approvals/pending` 302 |
| C06 重启持久化 | PASS | 重启 5066 后 `GET approvals` 仍返回 2 条 `Status=Executed` 记录 |

- 回归：恢复配置并重启后 **HTTP/API/SignalR/DB 25/25 + CDP 7/7（0 异常/0 HTTP≥400）+ Agent/LLM 10/10**，7660 在线。
- 审计留痕：本次回归在 `PlugPendingApprovals` 留下 2 条 `Executed` 测试记录（工具 `111`，操作者 `admin`），按审计语义保留未删。**未 commit / 未 push。**
