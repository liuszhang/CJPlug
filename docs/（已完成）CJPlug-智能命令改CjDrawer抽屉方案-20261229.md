# （已完成）CJPlug 智能命令改 CjDrawer 抽屉方案-20261229

> 状态：**（已完成）** —— 2026-12-29 设计树 7 枝 + 枝4附加逐枝盘问锁定 → 用户「开工」⇒ 转「（进行中）」→ 同日按 §4 八文件落地编码并静态自检全绿 → 转「（已完成）」。
> ✅ **编码 + 构建 + CDP 实机验收均已完成**（2026-12-29 18:46~18:54，彦祖授权停服构建与复测；V1~V8 全绿，V7 按 MudBlazor 原生 Esc 口径细化）。证据见 §9。
> 落点：`CJPlug/docs/`（本文件）
> 范围：AppBar「智能命令」入口面 + `CJCore.Framework.UI` 框架层机器人图标/样式共享；`/AskAI` 整页、CJOntology 源码本轮不动。

---

## 1. 需求与现场取证

### 1.1 用户诉求与截图对应

用户诉求：「把这个 AI 对话界面改成和 CJOntology 同款的抽屉」。

截图（2026-12-29 10:32）中的「智能命令」弹窗真源：

| 项 | 证据 |
|---|---|
| 弹窗组件 | `CJPlug/src/modules/AIModule/CJ.Plug.AI/Pages/AskAI.razor`：`MudOverlay Visible="visible" DarkBackground="true" ZIndex="9999"` + `MudPaper MinWidth="1200px"` + `RadzenChat Style="height: 500px;width:1150px;"` |
| AppBar 入口 | `CJPlug/src/modules/AIModule/CJ.Plug.AI/ServiceCollectionExtensions.cs:45` `appBarService.AddAppBarItem<AskAI>("plug-ai")`；AskAI 顶部渲染 `MudTextField Placeholder="智能命令"` + 播放 adornment |
| 底部控件 | 「关闭」按钮 + 模型 chip（当前模型：DeepSeek / deepseek-flash），截图可见 |
| demo 残留 | `OnInitializedAsync` 塞 `wake up!`（`AddMinutes(-30)`）；`TestDeepSeek` 末尾追加 `以上。👋`（`AddMinutes(-26)`）；时间戳全为相对假值 |

### 1.2 CJOntology「同款抽屉」实装

| 层 | 文件 | 口径 |
|---|---|---|
| 统一抽屉壳 | `CJCore/src/Framework/CJCore.Framework.UI/Components/Controls/CjDrawer.razor` | `MudDrawer(Anchor=End, Variant=Temporary, Elevation=4)` + `MudDrawerHeader`（标题 + `HeaderActions` + ×）+ `div.cj-drawer-body` 独立滚动槽；`ClipMode` 缺省 `Always`（顶对齐 appbar 下沿）；样式 `wwwroot/cj-drawer.css` 由 `FrameworkUiModule.cs:38` 无条件贡献 |
| 对话抽屉 | `CJOntology/src/Modules/Agent/CJOntology.Agent.UI/Components/AgentChatDrawer.razor:10-34` | `<CjDrawer WidthOverride="@DrawerWidth" ClipMode="DrawerClipMode.Always" TitleIcon="@Icons.Material.Filled.SmartToy" Title="@Title">`；`HeaderActions` 放生效模型 chip；正文 `d-flex flex-column;height:100%;min-height:0`；宽度 `min(72vw, 720px)`（DSH 轨）/ `560px`（自研轨） |
| AppBar 入口按钮 | `…/Components/AgentChatButton.razor` + `AgentChatRobotIcon.razor` + `wwwroot/css/agent-chat.css` | 自绘机器人 SVG（白壳 + 护目镜 + 青色眼睛 + 天线）+ 150 行纯 CSS 关键帧（张望/眨眼/信号环/悬停光晕，`prefers-reduced-motion` 降级）；`AgentUiModule.cs:99` 经 `_headService.AddStylesheet` 挂载 |
| 事件总线 | `AgentDrawerHub` | AppBar 按钮与抽屉本体解耦，按钮 `Toggle("agent-chat")` 触发抽屉开关 |

### 1.3 框架硬约束（已自证）

`CJCore/src/Framework/CJCore.Framework.Abstractions/IAppBarService.cs:8-9` 原文：

> 抽屉类组件（MudDrawer）必须用 `AddAppBarDrawer` 注册到 MudLayout 直接子级——AppBar 内放 MudDrawer 会被 AppBar 容器裁剪（fixed 定位失效），抽屉打不开。

`CJCore/src/Framework/CJCore.Framework.UI/FrameworkLayout.razor:92-96` 已渲染 `AppBarService.AppBarDrawers`；CJPlug 宿主 `WebHostStartup.cs:211` 已调用 `AddCJCoreFramework`，故 `cj-drawer.css`、`ICjDrawerStack`、抽屉注册通道全部现成。

---

## 2. 设计树锁定表

| 枝 | 议题 | 锁定 | 关键理由 / 否掉的选项 |
|---|---|---|---|
| 1 | 改造范围 | **A** | 只改 AppBar「智能命令」弹窗 `AskAI.razor`；`/AskAI` 整页不动（桌面端 `MainViewModel.cs:112` 入口保持现状）。否：两处一起改（回归面摊大）、只改整页 |
| 2 | 抽屉内容边界 | **A** | 只换外壳，保留 `RadzenChat` 与 `ILLMChatService.CompleteStreamingAsync` 单轮流式内核；按 CJOntology 形态配标题栏（`TitleIcon=SmartToy` + 标题 + 模型 chip + ×）。否：复刻 CJOntology `AgentChatPanel`（2131 行 + 会话 SQLite + SSE + CJDSL + `@` 提及，CJPlug 无对应后端，属另立项目） |
| 3 | AppBar 入口形态 | **B** | 输入框改机器人图标按钮，点击打开空抽屉、在抽屉内输入（与 CJOntology 顶栏观感一致）。**影响登记**：历史验收探针词「智能命令」（`P6.4` / `P6.4模块启停入口面补齐方案-20261030.md`）不再出现在 AppBar HTML；改以 `aria-label` + `MudTooltip Text="智能命令"` 及按钮 class 作为新探针 |
| 4 | AppBar 图标视觉 | **A** | 照搬 CJOntology 自绘机器人 SVG + `agent-chat.css` 动效，视觉真正同款。否：原生 `MudIconButton Icon=SmartToy`（无动效、观感不同） |
| 4 附加 | 是否提取到 CJCore 框架层 | **A** | 图标与样式提到 `CJCore.Framework.UI`（`CjAgentChatRobotIcon.razor` + `wwwroot/agent-chat.css` + `FrameworkUiModule` 加 1 行），CJPlug 复用；**CJOntology 暂不动**，沿用 2026-12-29 17:56 口径「先只复刻到 CJCore，不动 CJOntology」。代价：两份 SVG/CSS 短期并存、零 CJOntology 回归面。否：同步回改 CJOntology（B，需回归其顶栏）、复制到 `CJ.Plug.AI`（C，框架层零复用） |
| 5 | 开关抽屉的消息状态 | **A** | 每次打开 = 新会话，清空 `messages`（与 CJOntology `AgentChatDrawer` 每次打开换 `@key` 的新会话口径一致，避免跨任务上下文串台；抽屉内仍可连续多轮追问）。否：保留历史到页面刷新（串台） |
| 6 | demo 残留清理 | **A** | 一并清理 `wake up!`、末尾 `以上。👋`、假相对时间戳、`Answer` 无效拼串、`SimulateJaneTyping` 死代码；时间戳改真实 `DateTime.Now`；保留 `RadzenChat` 自带清空按钮与流式追加。否：只换外壳（残留带进新抽屉） |
| 7 | 交付边界 | **A** | 先落本方案文档（设计中）；评审收口后用户说「开工」再编码，编码完**不构建、不重启现场**，待另行授权 |

---

## 3. 目标形态与实现设计

### 3.1 组件拆分（AppBar 内不能放 MudDrawer）

```
CJ.Plug.AI/
├─ Pages/AskAI.razor            【改】AppBar 项：只渲染机器人图标按钮（AddAppBarItem<AskAI>("plug-ai") 不变）
├─ Pages/AskAIDrawer.razor      【新增】AddAppBarDrawer 注册：CjDrawer + RadzenChat + 流式问答
└─ Services/AskAIDrawerHub.cs   【新增】Scoped 事件总线：Open / Close / Toggle
```

- `AskAIDrawerHub` 暴露 `bool IsOpen`、`event Action? StateChanged`、`Open()` / `Close()` / `Toggle()`；仅做 UI 开关广播，不承载消息（消息归抽屉实例，打开沿清空）。
- `ServiceCollectionExtensions.AddAIModuleServices()`：
  - 保留 `services.AddSingleton<IModule, AIModule>()` 与 `AddAppBarItem<AskAI>("plug-ai")`；
  - 追加 `services.AddScoped<AskAIDrawerHub>()`；
  - `AIModule.InitializeAsync()` 追加 `appBarService.AddAppBarDrawer<AskAIDrawer>()`。
- **门控口径**：`plug-ai` 只管 AppBar 按钮是否可见（`FrameworkLayout.IsAppBarItemVisible` 查 `KeyedAppBarItems`）；抽屉本体无 AccessKey，与 CJOntology `AgentChatDrawer` 一致，靠入口控制。

### 3.2 框架层图标抽取（枝4附加=A）

| 动作 | 文件 | 说明 |
|---|---|---|
| 新增 | `CJCore/src/Framework/CJCore.Framework.UI/Components/Controls/CjAgentChatRobotIcon.razor` | 复制 `AgentChatRobotIcon.razor` 36 行纯 SVG，命名空间 `CJCore.Framework.UI.Components`；注释标明来源与「CJOntology 暂未回改」 |
| 新增 | `CJCore/src/Framework/CJCore.Framework.UI/wwwroot/agent-chat.css` | 复制 `agent-chat.css` 150 行（全部 `.acb-` 前缀） |
| 改 1 行 | `CJCore/src/Framework/CJCore.Framework.UI/FrameworkUiModule.cs` | 追加 `_head.AddStylesheet("_content/CJCore.Framework.UI/agent-chat.css?v=20261229a");`（按框架 RCL 无构建期指纹规范带独立版本戳） |
| 不改 | CJOntology / CJOEM 任何文件 | 只做框架层沉淀，不做存量回改 |

### 3.3 `AskAIDrawer.razor` 形态

```razor
<CjDrawer Open="@Hub.IsOpen" OpenChanged="OnOpenChanged"
          WidthOverride="min(72vw, 720px)"
          ClipMode="DrawerClipMode.Always"
          TitleIcon="@Icons.Material.Filled.SmartToy"
          Title="智能命令"
          BodyClass="pa-0"
          BodyOverflow="CjDrawerBodyOverflow.Hidden">
    <HeaderActions>
        @* 沿用现有模型 chip 文案；每次打开刷新默认模型信息 *@
        <MudChip T="string" Size="Size.Small" Variant="Variant.Outlined" ...>
            当前模型：...
        </MudChip>
    </HeaderActions>
    <ChildContent>
        <div class="d-flex flex-column" style="height:100%;min-height:0;">
            <RadzenChat ... Style="height:100%;width:100%;" />
        </div>
    </ChildContent>
</CjDrawer>
```

关键口径：

| 项 | 取值 | 依据 |
|---|---|---|
| 宽度 | `min(72vw, 720px)` | CJOntology `AgentChatDrawer` DSH 轨默认（§3.5 `AgentChatUiConfigKeys`） |
| 标题栏 | SmartToy 图标 + 「智能命令」+ 模型 chip + × | 枝2=A；`CjDrawer` 自动排版，模型 chip 由底部移入 `HeaderActions` |
| 底部「关闭」按钮 | 删除 | × 由 `CjDrawer` 统一提供（CJOntology 对话抽屉无额外关闭按钮） |
| `RadzenChat` 自带标题条 | 隐藏 / 置空 `Title` | 抽屉标题栏已有标题，避免双「智能命令」；实施时按 RadzenChat 实际渲染核验 |
| 正文高度 | `height:100%` 撑满 `cj-drawer-body` | 替换原 `500px × 1150px` 固定尺寸；`BodyOverflow=Hidden` 由 RadzenChat 内部滚动 |
| 打开沿 | 清空 `messages`、`users` 保持 `ME`/`AI`、刷新 `_defaultModelInfo` | 枝5=A + 保留原默认模型刷新行为 |
| 关闭沿 | 仅 `Hub.Close()`，不销毁抽屉组件 | 关闭态不渲染聊天内容可另按 CJOntology `@if (_open)` 优化，但本轮不做（避免 RadzenChat 重挂开销） |

### 3.4 `AskAI.razor` 入口与 demo 清理

- AppBar 项改为：
  ```razor
  <MudTooltip Text="智能命令">
      <button type="button" class="acb-launcher" aria-label="智能命令" @onclick="Hub.Toggle">
          <span class="acb-halo" aria-hidden="true"></span>
          <CjAgentChatRobotIcon />
      </button>
  </MudTooltip>
  ```
  命中区/悬停底色/动画沿用 `.acb-launcher` 与 `.acb-robot`（框架层样式表已无条件贡献）；`aria-label` 与 `MudTooltip` 沿用「智能命令」中文词，便于 CDP 探针定位。
- 删除 `MudTextField` / `OnTextFieldKeyPressed` / `OpenAndAnswer` / `ToggleOverlay` / `visible` 字段。
- 清理清单（枝6=A）：`wake up!` 初始化消息、`以上。👋` 追加消息、`Answer += "AI:"` / `Answer += "\n以上。"`、`SimulateJaneTyping()`、`TmpMessage` 字段、`OnMessageAdded`/`OnChatCleared`/`OnTypingChanged` 空实现；所有 `ChatMessage.Timestamp` 改 `DateTime.Now`；保留 `OnMessageSent → TestDeepSeek` 与 `OnMessagesChanged`。

### 3.5 项目引用

`CJPlug/src/modules/AIModule/CJ.Plug.AI/CJ.Plug.AI.csproj` 追加：

```xml
<ProjectReference Include="..\..\..\..\..\CJCore\src\Framework\CJCore.Framework.UI\CJCore.Framework.UI.csproj" />
```

（相对路径与现有 `CJCore.Framework.Abstractions` 引用同根，5 级 `..`；`CjDrawer` 与 `CjAgentChatRobotIcon` 均来自该程序集。）

---

## 4. 改动文件清单（待开工后执行）

| # | 文件 | 动作 | 说明 |
|---|---|---|---|
| 1 | `CJCore/src/Framework/CJCore.Framework.UI/Components/Controls/CjAgentChatRobotIcon.razor` | 新增 | 自绘机器人 SVG（36 行） |
| 2 | `CJCore/src/Framework/CJCore.Framework.UI/wwwroot/agent-chat.css` | 新增 | `.acb-` 动效样式（150 行） |
| 3 | `CJCore/src/Framework/CJCore.Framework.UI/FrameworkUiModule.cs` | 改 | 加 1 行 stylesheet 贡献 |
| 4 | `CJPlug/src/modules/AIModule/CJ.Plug.AI/Services/AskAIDrawerHub.cs` | 新增 | Scoped 开关事件总线 |
| 5 | `CJPlug/src/modules/AIModule/CJ.Plug.AI/Pages/AskAIDrawer.razor` | 新增 | `CjDrawer` + `RadzenChat` + 流式问答 |
| 6 | `CJPlug/src/modules/AIModule/CJ.Plug.AI/Pages/AskAI.razor` | 改（222→约 25 行） | AppBar 机器人图标按钮；业务迁移至 #5 |
| 7 | `CJPlug/src/modules/AIModule/CJ.Plug.AI/ServiceCollectionExtensions.cs` | 改 | `AddScoped<AskAIDrawerHub>` + `AddAppBarDrawer<AskAIDrawer>` |
| 8 | `CJPlug/src/modules/AIModule/CJ.Plug.AI/CJ.Plug.AI.csproj` | 改 | 增 `CJCore.Framework.UI` 引用 |

**不动**：`AskAIPage.razor`（`/AskAI`）、`AIModule` 模块键 `plug-ai` 与 `plug-ai:keys` 声明、`WebHostStartup.cs`、CJOntology / CJOEM 源码、任何数据库或配置。

---

## 5. 静态自检与验收判据

### 5.1 静态自检（编码完成即做）

- 全量 csproj 相对引用落盘，新增 `CJCore.Framework.UI` 引用路径可达。
- `AskAI.razor` 中 `MudOverlay` / `MudPaper` / `RadzenChat` / `智能命令` MudTextField 全部清零；`AskAIDrawer.razor` 中 `<CjDrawer` 恰 1 处、`<MudOverlay` 0 处。
- demo 残留探针 `wake up!` / `以上。👋` / `SimulateJaneTyping` / `AddMinutes(-` 全仓 `CJ.Plug.AI` 零命中。
- `AddAppBarItem<AskAI>("plug-ai")` 与 `AddAppBarDrawer<AskAIDrawer>()` 各 1 处；`AddScoped<AskAIDrawerHub>` 1 处。
- Razor 标签与 `{}` 配平；框架层新增资源路径 `_content/CJCore.Framework.UI/agent-chat.css?v=20261229a` 与文件一致。

### 5.2 构建 / 实机验收（2026-12-29 18:46~18:54 已执行，见 §9）

| 编号 | 判据 |
|---|---|
| V1 | 停服后 `dotnet build -c Release` 全链 0 错误，产物含 `CJCore.Framework.UI.dll` 与 `CJ.Plug.AI.dll` |
| V2 | 起服 5066 后 `/_content/CJCore.Framework.UI/agent-chat.css?v=20261229a` 200 且含 `.acb-launcher`；`/_content/CJCore.Framework.UI/cj-drawer.css` 200 |
| V3 | CDP 打开 `/llm-config`：AppBar 机器人图标按钮存在（`aria-label="智能命令"`），无居中弹窗、`MudTextField[placeholder="智能命令"]` = 0 |
| V4 | 点击图标 → 右侧抽屉打开、顶对齐 appbar 下沿（`ClipMode=Always`）、标题栏含 SmartToy 图标 + 「智能命令」+ 模型 chip + ×，无底部「关闭」按钮 |
| V5 | 抽屉宽 ≈ `min(72vw, 720px)`，聊天区撑满抽屉高度、RadzenChat 无双标题、无横向滚动 |
| V6 | 抽屉内输入并发送 → 流式回答正常追加、时间戳为当前时刻、无 `wake up!` / `以上。👋`；关闭再打开消息清空 |
| V7 | **点 × / 点遮罩在任意焦点下均可关闭；Esc 在焦点不在抽屉输入框时可关闭**（MudBlazor 9.11 原生忽略输入控件的 Esc，全平台 `CjDrawer` 一致）；关闭后画布无残影、无 JS 异常、无 HTTP≥400 |
| V8 | 关 `plug-ai` 模块后 AppBar 机器人入口消失（模块启停回归），恢复后重现 |

---

## 6. 风险与口径纪律

| 风险 | 处置 |
|---|---|
| `MudDrawer` 放 AppBar 内会被裁剪 | 已按框架硬约束拆成 `AddAppBarItem` + `AddAppBarDrawer` + Scoped Hub |
| RCL 静态资源浏览器启发式缓存 | 框架层新 CSS 带 `?v=20261229a` |
| 探针词「智能命令」从 `MudTextField` 变为按钮 `aria-label`/Tooltip | 已在枝3登记，验收口径同步改；模块启停功能本身不变 |
| 框架层图标与 CJOntology 存量并存两份 | 枝4附加=A 接受的短期代价；后续统一回改 CJOntology 另立评审 |
| RadzenChat 自带标题条行为未知 | 实施时按实际 DOM 核验隐藏，不改 Radzen 包 |

---

## 7. 修订记录

| 日期 | 内容 |
|---|---|
| 2026-12-29 | 建档；设计树 7 枝 + 枝4附加逐枝盘问锁定（1=A / 2=A / 3=B / 4=A / 4附加=A / 5=A / 6=A / 7=A）；**代码零改动，待评审收口**。 |
| 2026-12-29 | 用户「开工，翻状态前缀并编码」⇒ 依次 `（设计中）→（已评审）→（进行中）`，按 §4 落地 8 文件，静态自检全绿，转「（已完成）」。实施记录见 §8。 |
| 2026-12-29 | 用户「授权了，继续构建和 CDP 复测」⇒ Release 0 错误、5066 起服、V1~V8 实机全绿；V7 的 Esc 条件性差异经 CDP 事件探针坐实为 MudBlazor 输入控件忽略，按用户拍板 A 细化判据、不改代码。验收记录见 §9。 |

---

## 8. 编码落地与静态自检（2026-12-29）

### 8.1 增删面（与 §4 逐项一致）

| # | 文件 | 行数 / 变化 | 说明 |
|---|---|---|---|
| 1 | `CJCore/src/Framework/CJCore.Framework.UI/Components/Controls/CjAgentChatRobotIcon.razor` | 新增 43 行 | 自 CJOntology 提取的纯 SVG，命名空间 `CJCore.Framework.UI.Components` |
| 2 | `CJCore/src/Framework/CJCore.Framework.UI/wwwroot/agent-chat.css` | 新增 150 行 | `.acb-` 动效样式，原样迁移 |
| 3 | `CJCore/src/Framework/CJCore.Framework.UI/FrameworkUiModule.cs` | +5 行 | 贡献 `agent-chat.css?v=20261229a` |
| 4 | `CJPlug/src/modules/AIModule/CJ.Plug.AI/Services/AskAIDrawerHub.cs` | 新增 30 行 | Scoped 开关事件总线 `Open`/`Close`/`Toggle` |
| 5 | `CJPlug/src/modules/AIModule/CJ.Plug.AI/Pages/AskAIDrawer.razor` | 新增 126 行 | `CjDrawer` + `RadzenChat` + 流式内核，打开沿清空消息 |
| 6 | `CJPlug/src/modules/AIModule/CJ.Plug.AI/Pages/AskAI.razor` | 222→14 行 | AppBar 自绘机器人图标按钮 |
| 7 | `CJPlug/src/modules/AIModule/CJ.Plug.AI/ServiceCollectionExtensions.cs` | +5 行 | `AddScoped<AskAIDrawerHub>` + `AddAppBarDrawer<AskAIDrawer>` |
| 8 | `CJPlug/src/modules/AIModule/CJ.Plug.AI/CJ.Plug.AI.csproj` | +2 行 | 增 `CJCore.Framework.UI` 引用 |

### 8.2 静态自检结果（全绿）

- `CJ.Plug.AI.csproj` 相对引用 `REFS 5 / BAD 0`（新增 `CJCore.Framework.UI` 5 级 `..` 可达）。
- demo 残留探针 `wake up!` / `以上。👋` / `SimulateJaneTyping` / `AddMinutes(-` / `MudOverlay` / `MudPaper` 在 `CJ.Plug.AI` 全量 `.razor`/`.cs` **零命中**。
- 注册计数：`AddAppBarItem<AskAI>("plug-ai")` = 1、`AddAppBarDrawer<AskAIDrawer>()` = 1、`AddScoped<AskAIDrawerHub>()` = 1。
- Razor 花括号配平：`AskAI.razor` 0/0、`AskAIDrawer.razor` 31/31、`CjAgentChatRobotIcon.razor` 0/0。
- `AskAIDrawer.razor`：`<CjDrawer` 1、`<RadzenChat` 1、`BodyOverflow=Hidden` 1；框架层 `agent-chat.css?v=20261229a` 贡献 1、`.acb-` 选择器 26、SVG 1。

### 8.3 实施期口径补记

- `Hub.StateChanged` 回调统一经 `InvokeAsync` 回到渲染器同步上下文，避免从非 UI 线程清空 `messages`；`LoadDefaultModelInfoAsync` 完成后补 `StateHasChanged()` 以刷新标题栏模型 chip。
- `OnOpenChangedAsync` 同步调用 `Hub.Open()`/`Hub.Close()`（`Task.CompletedTask`），不经 `Task.Run`，保证遮罩/Esc 关闭也在渲染器同步上下文触发。
- 抽屉打开时 `messages.Clear()` 与 `LoadDefaultModelInfoAsync()` 在 `OnHubStateChanged` 打开沿执行；首次打开即加载默认模型信息（原 `OnInitializedAsync` 的加载随之迁出）。

### 8.4 未做（留待授权）

- 原「未构建、未运行」已于 18:46 获授权并执行，结果见 §9；**仍未 commit / 未 push**（git 操作一律由用户触发）。

---

## 9. 构建与 CDP 实机验收（2026-12-29 18:46~18:54）

### 9.1 构建与起服

- 授权前现场已无 `CJPlug.Server.dll` 进程（5066/7660 均无监听），无需停服。
- `dotnet build CJPlug.Server.csproj -c Release`：**0 错误 / 1985 历史警告**，用时 1:51。新产物：`CJCore.Framework.UI.dll` 18:46、`CJ.Plug.AI.dll` 18:47、`CJPlug.Server.dll` 与 `CJ.Plug.HostWebServer.dll` 18:48。
- 起服 `CJPlug.Server.dll` 5066 成功，静态资源 V2 全 200。

### 9.2 V1~V8 实测表

| 编号 | 结论 | 实测证据 |
|---|---|---|
| V1 | PASS | Release 0 错误；三件 dll 时间戳见 §9.1 |
| V2 | PASS | `agent-chat.css?v=20261229a` 200（`.acb-launcher` 8 处）、`cj-drawer.css` 200（`cj-drawer-header` 1 处） |
| V3 | PASS | `button.acb-launcher[aria-label="智能命令"]` 40×40 含 SVG（x=1100,y=12）；`oldInputCount=0`、可见居中遮罩 `0`；`wake up!` / `以上。👋` 零命中 |
| V4 | PASS | `.mud-drawer.cj-drawer` 类含 `mud-drawer-clipped-always`；rect `x=614,y=64,w=720,h=682`（顶对齐 64px appbar）；标题栏 `智能命令 / 当前模型：DeepSeek / deepseek-flash` + SmartToy 图标 + ×；无底部「关闭」 |
| V5 | PASS | `vw=1344` ⇒ `min(72vw,720px)=720` = 实测宽；`rz-chat` 高 `618` = `.cj-drawer-body` 高 `618`；`scrollW=718=clientW` 无横滚；`.rz-chat-title/.rz-chat-header` 0 个（仅清空历史按钮） |
| V6 | PASS | 输入「你好，请回复OK」回车 → 真实流式回答 `OK`（DeepSeek/deepseek-flash），时间戳 `18:52`（当前时刻）；无 `wake up!` / `以上。👋`；关闭再打开恢复空状态 `No messages yet. Start a conversation!` |
| V7 | PASS* | × 关闭 PASS、点遮罩关闭 PASS；Esc 焦点在 `body` 时 PASS、焦点在 `textarea.rz-chat-textarea` 时 FAIL（见 §9.3）；关闭后无残影、0 JS 异常、0 HTTP≥400 |
| V8 | PASS | `PUT /api/modules/plug-ai/enabled {"enabled":false}` → 刷新后 `launcher=false, drawer=false`；恢复 `true` 后 `launcher=true` 重现 |

### 9.3 V7 Esc 条件性差异根因与处置

CDP 事件探针 `['doc-capture:false', 'textarea-bubble', 'doc-bubble:false']`：Escape 事件正常冒泡到 document 且未被 `preventDefault` / `stopPropagation`，但焦点在 RadzenChat 输入框时 MudDrawer 不关闭、焦点在 `body` 时关闭 ⇒ **MudBlazor 9.11 的抽屉 Esc 处理器对输入控件做了忽略**（平台原生行为，全平台 `CjDrawer` 一致，非本次改造引入）。

按用户拍板 **A**：不改代码，V7 判据细化为「×/点遮罩任意焦点可关；Esc 在焦点不在输入框时可关」，验收记通过。另立框架层统一 Esc 行为另评审（选项 C 未采纳）。

### 9.4 截图与探针

- `%TEMP%\pwtest\askai_drawer_open.png`（空抽屉：顶栏 + 模型 chip + 空状态 + 输入框）
- `%TEMP%\pwtest\askai_drawer_sent.png`（真实问答：18:52 时间戳、`ME` / `AI` 气泡、回答 `OK`）
- `%TEMP%\pwtest\cdp_askai_drawer_verify2.py`（V3~V7）、`cdp_esc_and_v8.py`（Esc 专项 + V8）、`cdp_esc_diag.py`（Esc 事件传播诊断）
- 现场：5066 在线（宿主保持运行）；7660 本轮未启动且未涉及（StationApiServer 不在本次改动链）；**未 commit / 未 push**。
