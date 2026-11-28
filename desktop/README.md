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
- **订阅/设置等 9 个页面**在 P2 切片 1 仍是占位（文案「P2 之后接入」），没有可点的假开关；真页面按 P2 切片 2+ 逐个接入。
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