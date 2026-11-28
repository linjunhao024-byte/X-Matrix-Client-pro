# XMatrix.Desktop

Avalonia 11 桌面客户端骨架（P0 阶段）。它只做一件事：读 core 进程写下的
`core.endpoint`，通过 loopback HTTP + `X-Core-Token` 显示节点与内核状态，并把
「启动/停止内核」转成 core 的 POST 请求。**界面自己不启动内核、不碰系统代理。**

## 构建

需要 .NET SDK 10（本机装在 `D:\CODE.config\dotnet`，不在 PATH 里）：

```powershell
$env:DOTNET_ROOT = 'D:\CODE.config\dotnet'
$env:PATH = 'D:\CODE.config\dotnet;' + $env:PATH
dotnet build desktop\XMatrix.Desktop\XMatrix.Desktop.csproj -c Debug
```

产物：`desktop\XMatrix.Desktop\bin\Debug\net10.0\XMatrix.Desktop.exe`。

## 和 core 一起跑

两个进程必须用**同一个 Windows 用户**跑，因为端点文件在用户 AppData 下。

1. 起 core（无窗口，写端点文件后返回提示）：

   ```powershell
   cd src-tauri
   .\target\release\x-matrix.exe --serve --port 47100
   ```

   端口写 `0` 表示让系统分配；实际端口、token、pid 写在
   `%APPDATA%\com.xmatrix.client\core.endpoint`（JSON，tmp+rename 落盘）。

2. 另开一个终端起桌面端：

   ```powershell
   $env:DOTNET_ROOT = 'D:\CODE.config\dotnet'
   $env:PATH = 'D:\CODE.config\dotnet;' + $env:PATH
   dotnet run --project desktop\XMatrix.Desktop\XMatrix.Desktop.csproj
   ```

   打开窗口时会自动读端点文件并拉 `/nodes`、`/status`；点「刷新」可重新读。
   状态栏会显示当前 core 的 pid 与端口，底部一行显示内核/系统代理/混合端口。

3. 收尾只关 core：

   ```powershell
   $token = (Get-Content "$env:APPDATA\com.xmatrix.client\core.endpoint" | ConvertFrom-Json).token
   curl.exe -s -X POST -H "X-Core-Token: $token" http://127.0.0.1:47100/shutdown
   ```

   窗口随之显示「未连接」，这是预期行为；`core.endpoint` 会被删除。

## 边界（P0 故意不做的）

- **不启动内核**：启动按钮只是把 `{kind:"xray", nodeId}` POST 给 core；真正的
  内核拉起、端口占用检查、系统代理开关全部在 core 内完成。本机 dev 上不要用它
  起内核（硬规则）。
- **不读注册表**：系统代理状态来自 core 的 `/status`，不是界面自己查。
- **订阅/设置等页面**：订阅与配置在 P2 切片 2 已是真页面，其余 7 页仍是占位（文案「P2 之后接入」），没有可点的假开关；真页面按后续切片逐个接入。
- 端点文件名带 `.endpoint`，不叫 `.json`：它不是用户配置，是进程间握手的临时
  凭证，删掉只会让界面显示「未连接」。

## 已知缺口

- 没有自动重连：core 重启后需点「刷新」（P1 做 endpoint 文件 watcher）。
- 托盘、开机自启、主题跟随系统都未接；主题目前由侧栏底部按钮在浅色/深色之间手动切换（默认浅色），不跟随系统。

## P2 切片 1：桌面壳与首页/节点页

本次把 Avalonia 壳从「能跑的骨架」做成「像桌面程序」的窗口，并按 Vue 的信息层级做出首页与节点页。

- **自绘标题栏**：40px 高，左侧品牌，右侧自绘最小化/最大化/关闭按钮；拖动空白处移动窗口，双击最大化/还原。窗口尺寸适配逻辑（`FitsScreen()` / `SettlePlacement()` / `WorkArea()`，含 Win32 work-area 查询）原样保留：屏幕装不下 1180×760 时会自动最大化。
- **侧栏导航**：208px，总览/配置/运行/系统四组共 11 个入口；首页、节点是真页面，其余 9 页共用 `Views/PlaceholderView`，统一写「P2 之后接入」，不放任何假开关。底部固定「关于」与主题切换。
- **首页 `Views/HomeView`**：当前节点卡（运行状态徽章、内核/系统代理/代理模式）、右侧快速启停卡、四张状态卡（内核状态/系统代理/代理模式/节点数）、通道卡（`core.endpoint` 路径与连接方式）。
- **节点页 `Views/NodesView`**：Xray / sing-box 选段、搜索框（名称/地址/协议）、节点卡两列（协议徽章、运行中徽章、地址、延迟徽章、测速/启动）、空状态、底部汇总；「测速」「全部测速」分别调 `POST /node/test_node_latency`、`POST /node/test_nodes_latency`。
- **主题与控件**：`Resources/Theme.axaml` 提供浅/深两套 `ResourceDictionary`（颜色全部取自 `src/styles/tokens.css`，不另造），`Resources/Controls.axaml` 统一 `btn/primary/danger/ghost/sm`、`nav`、`titlebar`、`input`、`card/panel/nodecard`、`badge`、`seg`、滚动条与空状态样式；所有主题色走 `DynamicResource`，切换 `Application.Current.RequestedThemeVariant` 整窗即时变色。
- **页面切换**：`MainWindow` 用 `ContentControl`（`PageHost`）+ `Dictionary<string,Control>` 缓存页面，未引入 MVVM 框架。
- **数据层**：`Services/CoreClient` 增加只读 `POST /settings/get_settings` 取 `mode`、单节点/批量延迟接口；`Models/NodeItem` 改为 `INotifyPropertyChanged`，支持延迟、测速中、运行中状态；`Models/CoreStatus` 增加 `NodeId`/`Mode`。**未新增任何 NuGet 依赖。**

### 怎么跑

```powershell
# 构建
$env:DOTNET_ROOT = 'D:\CODE.config\dotnet'
& D:\CODE.config\dotnet\dotnet.exe build desktop\XMatrix.Desktop -c Release

# 发布（自包含 win-x64）
& D:\CODE.config\dotnet\dotnet.exe publish desktop\XMatrix.Desktop -c Release -r win-x64 --self-contained true -o D:\tmp\p2pub
D:\tmp\p2pub\XMatrix.Desktop.exe
```

core 另起一个进程（同一 Windows 用户，才会写/读到同一 `core.endpoint`）：

```powershell
D:\tmp\p2core\x-matrix.exe --serve --port 47100
```

壳启动后自动读 `%APPDATA%\com.xmatrix.client\core.endpoint` 并拉 `/nodes`、`/status`；点「刷新」可重读。截图在 `desktop/screenshots/`（`home-light.png` / `nodes-light.png` / `home-dark.png`）。

### 哪些 token 没有 1:1 的 Avalonia 等价物

- **`--bg-glow`（3 层 radial-gradient + `color-mix`）**：Avalonia 没有多层径向渐变叠加，也没有 `color-mix`。用一层对角 `LinearGradientBrush` 近似（浅色 `#1F5B5BD6 → #005B5BD6 → #0D0F172A`，深色 `#338F8FF8 → #008F8FF8 → #1A5B5BD6`），观感接近但**不是同一套叠加**。
- **`backdrop-filter: blur(18px) saturate(180%)`（.glass 毛玻璃）**：Avalonia 没有跨平台的 backdrop blur。卡片只用半透明 `SurfaceGlass`（浅 56% / 深 60%）模拟通透感，**没有真正模糊背后的内容**；做不到的部分不假装做到。
- **`rgba()` token**：直接映射为 `#AARRGGBB` 的 `SolidColorBrush`；**阴影**用 `BoxShadows` 近似（CSS 与 Avalonia 的 blur/offset 语义不完全一致，按视觉最接近取值）。
- **动效 `--duration-fast/base`、`cubic-bezier`**：本次没有实现页面/控件过渡动画，只保留 FluentTheme 默认的交互反馈，因此这些 token 暂无对应实现。
- 间距/圆角/字号按 token 的 px 值写入；Avalonia 用 DIP，系统缩放 125% 时物理像素按比例放大（所以同一窗口在高 DPI 屏截图里更大）。

## P2 切片 2：订阅 / 配置（profiles）/ 主题记忆

把「订阅」和「配置」两页从占位换成真页面，并补上深色模式重启后仍然深色。

- **订阅页 `Views/SubscriptionsView`**：数据来自 `POST /subscription/list_subscriptions`。每行显示名称、地址、节点数、更新间隔、上次更新时间；如果 core 的订阅行带 `traffic_used/total` 或 `expires_at_ms`（机场 `subscription-userinfo` 头给过），额外显示流量与到期。`last_error` 不藏 hover，整句换行显示。操作只有「更新」「删除」：「更新」调 `POST /subscription/refresh_subscription`，结果用 `RefreshOutcome` 的 imported/removed/filtered/skipped 拼成一句话；**单条刷新失败时 core 不写 `last_error`**，所以壳把这一次 core 返回的原话直接写到该行，下一轮列表刷新后才回到 core 记录的值。删除先弹确认，确认后调 `delete_subscription`。
- **新建订阅**：弹层只问名称和 http(s) 地址，调 `create_subscription`，成功后立刻对这条新订阅 `refresh_subscription` 一次；拉不到就把 core 的原话留在行上和页面 notice 里，**不删行、不假装成功**。名称与地址在壳里先做非空 / http(s) 校验。
- **配置页 `Views/ProfilesView`**：`POST /profile/profiles_list` 的行显示名称、节点数、是否使用中（蓝色「使用中」徽章）、是否已有 merge 覆盖。「使用」调 `POST /profile/switch`，notice 会写清 `restarted/stopped/note`（内核按新配置重启 / 这套配置没有可启动节点而停掉）。「新建」只问名字，建出来是空配置，不提供「从当前配置复制」。「改名」调 `profile_rename`。「删除」先确认，当前正在使用的配置由 core 拒绝（400 `invalid_input`），壳原话显示「删除失败：不能删除正在使用的配置：先切到另一个」，**不预禁用删除按钮**。
- **主题记忆 `Services/ShellUi`**：只写 `%APPDATA%\com.xmatrix.client\shell-ui.json`，内容 `{"dark":true|false}`（无 BOM）；先写 `.tmp` 再 `File.Move(overwrite)`，读坏文件回浅色，**从不读写 core 的 `store.json`**。启动时读回，缺失即浅色。
- **`Services/CoreClient` 增量**：订阅 4 个（list/create/delete/refresh）、配置 5 个（list/create/rename/delete/switch）方法，全部 POST，带体统一手动序列化 + `StringContent`（`PostAsJsonAsync` 会 chunked，core 读不到长度）；已有方法签名未改。
- **`Resources/Controls.axaml` 增量**：`Border.dialog`（弹层卡）、`Border.notice` 及 `.error`/`.info`、`TextBlock.field-label` / `field-error`、`StackPanel.form`；`ListBox.transparent` 的 `ListBoxItem` 补 `HorizontalContentAlignment=Stretch`，行卡才能在窄页占满。弹层是页内覆盖层（不是新 Window），高矮窗口下 `MaxHeight` 由代码按页高设置，表单可滚。
- **自测截图**：`desktop/screenshots/subs-light.png`、`profiles-light.png`、`subs-dark.png`、`narrow.png`（窗口 620 DIP 宽，内容区约 360 DIP 不横向裁切）。订阅数据是 core 真实返回：一条指向 `http://127.0.0.1:9/x` 的订阅，行上原样显示 core 的失败句。

### 这一片刻意不做

- **merge 覆盖的编辑**（`profile_merge_set`）：配置行只显示「合并覆盖：有/无（编辑在切片 3）」，不放只读假按钮。留给切片 3。
- **订阅的 tuning 字段**（`enabled`、`update_interval_minutes`、`rename_prefix`、`include`、`exclude`）：core 已存，这一片只读展示已能读到的结果，不做编辑。
- **订阅流量统计页 / 图表**：只有后端给了 `traffic_used/total` 与 `expires_at_ms` 时在行上只读显示，没有单独统计页。
- **从当前配置复制新建**：新建只问名字，建空配置。
- **到期/定时的自动刷新调度**：仍由 core 的 `refresh_due` 决定，壳只提供手动「更新」与「刷新」。

### 自测踩到的坑

- **`APPDATA` 环境变量对壳无效**：.NET 的 `Environment.GetFolderPath(ApplicationData)` 走 `SHGetKnownFolderPath`，不读 `APPDATA`，所以用 `APPDATA=...` 隔离数据只对 Rust core 有效，壳永远读真实 `%APPDATA%\com.xmatrix.client\`。本机自测时临时把真实 `core.endpoint` 指向隔离 core（先备份、测完还原），**没有**改 `store.json`。
- 窗口截图用 `PrintWindow(hwnd, hdc, 2)` 比 `CopyFromScreen` 稳：被别的窗口挡住或没抢到前台时，屏幕拷贝会把别人的窗口截进来。