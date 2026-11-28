# P2 任务书（切片 1）：Avalonia 的「壳」与两页真页面

> 2026-11-29。P1 已完成：`x-matrix-core`（`x-matrix.exe --serve`）有 91 条 HTTP 路由，Avalonia 壳通过回环通道读同一份 store 与内核状态。
> P2 要做的不是「再写一遍界面」，而是**把 Vue 那套设计语言搬进原生控件**，并且像 Clash Verge 那样看起来是个桌面程序。

## 一、这一片只做三件事

1. **设计系统落地**：把 `src/styles/tokens.css` 里已经定下来的 token（颜色/圆角/间距/字号/阴影/动效）落成 Avalonia 的 `ResourceDictionary`，浅色 + 深色两套，用一个 `ThemeVariant` 切换。
2. **外壳**：自绘标题栏（可拖动、右侧最小化/最大化/关闭）、左侧导航（分组 + 选中态药丸 + 图标）、内容区容器（卡片 / 分区标题 / 空态 / 滚动条样式）。侧栏不是 ListBox 默认样子，标题栏不是系统默认样子。
3. **两页真页面**：`首页` 与 `节点`。节点页要有：内核切换（Xray / sing-box 两段式）、刷新、搜索/过滤、节点卡片列表（名称/协议徽章/地址/延迟/延迟测速/选中启动）、底部状态栏（内核状态 · 系统代理 · 端点 · 端口）。首页要有：当前节点卡、代理模式、内核与代理状态、快速启停。

其余 9 页先保留「P2 待迁」占位（与现在一样，但要长得像真页面：标题 + 说明 + 空态），不要写假开关。

## 二、判据（我验收用）

1. `dotnet build desktop/XMatrix.Desktop -c Release` **0 警告 0 错误**。
2. `dotnet publish … -r win-x64 --self-contained -o <dir>` 能出包。
3. 起 `x-matrix.exe --serve`（读 `%APPDATA%\com.xmatrix.client\core.endpoint`）+ 起壳：首页显示节点名与「内核：未运行 · 系统代理：关」；节点页显示两行节点；点「启动内核」→ 出现 `xray` 进程、底部变「系统代理：开 · 127.0.0.1:7890」；点「停止内核」→ 复原。
4. 截图能看出「不是 Fluent 默认样子」：侧栏是自绘的（选中项有药丸底色）、标题栏是自绘的、卡片有圆角与描边、字号层级清楚。**深色模式**切换后颜色整体变（截图两张对比）。
5. 窗口仍然完整落在屏幕内（`FitsScreen()` 与 `SettlePlacement()` 不能被这次改动弄坏）。
6. 不许有假开关：没有后端支持的能力要么不出现，要么写了「P2 之后」。
7. `grep -rn "src-tauri" desktop/XMatrix.Desktop/*.csproj` 为空——壳不引用 Rust 工程，只走 HTTP。

## 三、边界

- 只在 `desktop/` 下改；`src-tauri/`、`src/`（Vue）、`docs/` 四份 Lead 文档都不许动。
- 不新增 NuGet 依赖（Avalonia 11.3.23 + 已有包够用）。图标用 `Path` 几何，不引字体图标包。
- 不 commit、不 push。
- 本机不许起内核、不许写系统代理注册表；真机联调由我在 cloudpc-test 上做。

## 四、参考

- `src/styles/tokens.css`（颜色/圆角/间距/字号全在这）
- `src/styles/global.css`（`.surface-plain`：表格/日志不用玻璃）
- `src/views/NodesView.vue`、`src/views/HomeView.vue`（信息层级与文案）
- `desktop/XMatrix.Desktop/{MainWindow.axaml,MainWindow.axaml.cs,Services/CoreClient.cs}`（已有骨架，`Log()` 保留）
- `P0-REPORT.md`（通道协议）
