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
- **订阅/设置等页面**：订阅、配置（切片 2）、路由、规则集（切片 3）已是真页面，其余 5 页（策略组/连接/日志/设置/关于）仍是占位（文案「P2 之后接入」），没有可点的假开关；真页面按后续切片逐个接入。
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
## P2 切片 3：路由 / 规则集 / 合并覆盖，外加窄窗溢出修复

三件事：把「路由」「规则集」两页从占位换成真页面（侧栏 11 个入口里现在是 4 真 5 占位），配置页补上 `profile_merge_set` 的编辑，并修掉 I-06（窄窗下列表页卡片画到窗口外）。

### 一、窄窗布局约定（I-06 的修法与以后写页面要守的规矩）

I-06 的现象是窗口窄到约 520 DIP 时，页面上有些卡片被画到窗口右沿之外、左右各裁一截（节点页标题显示成「ne-One-Line-in-US」，首页「当前节点」左侧被切）。根因不是 ListBox，而是**固定宽度的卡片**：内容区只有 260 DIP（520 − 侧栏 208 − 页面边距 26×2），而首页两张卡写死 `Width/MinWidth=300`、节点卡写死 `Width=308`，比视口还宽。

修法（最小改动，不用 `ClipToBounds` 掩盖）：

- **新增 `Converters/ClampWidthConverter`**：`Convert(value, "max,reserve")` 返回 `min(max, 可用宽度 − reserve)`，下限 120，可用宽度非法/为 0 时回退到 max（首帧不闪成 0）。绑定源是**容器的实测宽度**而不是窗口宽度，所以侧栏、边距、滚动条都被算进去。
- **卡片宽度改成绑容器**：首页 `Width="{ReflectionBinding #HomeScroll.Bounds.Width, Converter=…, ConverterParameter='300,20'}"`，节点卡 `Width="{ReflectionBinding $parent[ListBox].Bounds.Width, …, '308,20'}"`。用 `ReflectionBinding` 是因为工程开了 `AvaloniaUseCompiledBindingsByDefault`，编译绑定解不了控件属性路径。
- **以后写页面的三条规矩**：
  1. 页面根用 `ScrollViewer`（垂直 Auto、水平 Disabled）+ `Grid`，列宽写 `*`，**不写死宽度**；
  2. 卡片里的文字区不要用 `HorizontalAlignment="Stretch"` 配 `MaxWidth`（会居中或溢出），要换行就给 `TextWrapping="Wrap"`，要单行就给 `TextTrimming`；
  3. 工具栏用 `WrapPanel`（按钮按窗口宽度自动换行），弹层用页内覆盖层 + `MaxHeight` 按页高算（`SizeDialogs()`），不新开 Window。

证据：`desktop/screenshots/` 下 `narrow-home.png` / `narrow-subscriptions.png` / `narrow-profiles.png` / `narrow-nodes.png`，四张都是窗口 520 DIP 宽（125% 缩放下 650 物理像素，高 700 DIP）。四页都没有横向裁切：notice 条整句换行，卡片右缘在滚动条左侧。

### 二、路由页 `Views/RoutingView`

数据来自 `POST /routing/list_rules`（**裸数组**，不是 `{"rules":[…]}`）。写操作返回的也是整张表（`move_rule`/`toggle_rule` 成功后直接拿返回值重画列表，不再多发一次 list）。

| 命令 | 请求体字段 | 返回 | 壳里的用法 |
| --- | --- | --- | --- |
| `list_rules` | 无 | `RoutingRule[]` | 进页面/刷新 |
| `upsert_rule` | `{"rule":{…}}` | `RoutingRule[]` | 新建 + 编辑共用；**id 由壳生成**（`Guid.NewGuid()`），core 不会替你造 |
| `delete_rule` | `{"id":…}` | `RoutingRule[]` | 先弹确认，确认后删 |
| `move_rule` | `{"id":…,"delta":-1\|1}` | `RoutingRule[]` | 上移/下移；到端点时 core 原样返回列表，壳自己把按钮置灰并提示「已经是最上面一条了」 |
| `toggle_rule` | `{"id":…}` | `RoutingRule[]` | 「停用/启用」按钮（不是 CheckBox） |
| `test_domain` | `{"domain":…}` | `RuleTest{rule,action,skipped}` | 试域名，原话写到信息条：命中的是**规则名**不是 id；`skipped` 是只看域名判不了的条数（geoip/端口/进程） |

`RoutingRule` 的字段（`Models/RoutingRuleItem.cs` 里一一对应）：`id`（string）、`name`、`enabled`（bool）、`matcher`、`action`。`matcher` 是 `{"kind":…,"value":…}`，`kind` 取值与壳里的中文：

| kind | 中文 | 值 |
| --- | --- | --- |
| `domain_suffix` | 域名后缀 | 域名 |
| `domain_keyword` | 域名关键词 | 关键字 |
| `domain_full` | 完整域名 | 域名 |
| `domain_regex` | 域名正则 | 正则 |
| `geosite` | 域名分类 | 分类名 |
| `ip_cidr` | IP 段 | CIDR |
| `geoip` | 地区 | 地区码 |
| `port` | 端口 | **数字**（壳按 1–65535 校验后写成 JSON number，不是字符串） |
| `process` | 进程 | 进程名 |
| `rule_set` | 规则集 | 规则集 id |

**与任务书不一致的三处（照 core 改的）**：① core 没有 `{"kind":"domain"}`，最接近的是 `domain_full`（完整域名），另外多一个任务书没列的 `rule_set`；② action 只有三种可选（`proxy` / `direct` / `block`），策略组走的是 `{"kind":"group","group_id":"…"}` 而不是任务书写的 `{"kind":"proxy-group","group":"g-load"}`——本片不暴露选组，读到 group 规则的行动作显示「策略组 {id}」，一编辑就会提示会改掉它；③ 所有响应都是裸 JSON 数组，不是带信封的对象。

### 三、规则集页 `Views/RuleSetsView`

| 命令 | 请求体字段 | 返回 | 壳里的用法 |
| --- | --- | --- | --- |
| `list_rule_sets` | 无 | `RuleSet[]`（裸数组） | 进页面/刷新 |
| `create_rule_set` | `{"name","url"}` | `RuleSet[]` | 新建；**id 由 core 生成**（`rs-…`），url 空串 = 本地集 |
| `upsert_rule_set` | `{"ruleSet":{…}}` | `RuleSet[]` | 只用于「改名」——core 没有更窄的改名通道，所以整行回写 |
| `delete_rule_set` | `{"id"}` | `RuleSet[]` | 先确认，文案写明「引用它的规则会因此匹配不到东西」 |
| `toggle_rule_set` | `{"id"}` | `RuleSet[]` | 停用/启用 |
| `set_rule_set_text` | `{"id","text"}` | `RuleSet`（单条） | 本地集正文；**正文为空或一行都认不出时 core 400**，原话「这份列表里没有任何能识别的规则」直接显示在弹层里 |
| `refresh_rule_set` | `{"id"}` | `RuleSet` | 远程集按 url 重新下载；走 200s 超时的慢通道池 |
| `geo_assets` | 无 | `GeoAsset[]`（裸数组） | Geo 数据区 6 行 → 本机 core 实际只返回 2 行（`geoip.dat` / `geosite.dat`），壳按返回画，不写死 6 |
| `update_geo_assets` | 无 | `GeoUpdate{lines,updated,restart_needed}` | 「更新资产」按钮，会下几十 MB；点一次就置灰，跑完把 lines 拼成一句话写进 notice |

⚠️ **`upsert_rule_set` 的字段名是 camelCase `ruleSet`**：这个参数结构体上挂了 `#[serde(rename_all="camelCase")]`，传 `{"rule_set":…}` 会 400 `missing field ruleSet`。其余所有命令都是 snake_case，唯独这一条不是。

`RuleSet` 字段：`id`、`name`、`enabled`、`source`（`local` / `remote`）、`url`、`update_interval_minutes`、`updated_at_ms`、`entry_count`、`last_error`。壳里的显示：来源徽章（本地/远程）、`N 条`、`上次更新 MM-dd HH:mm` / `还没更新过`、`last_error` 独行红字。

**text 没有读回通道**：`RuleSet` 里只有 `entry_count`，没有正文。所以「编辑正文」的弹层从空白开始，并明确写「core 不提供读回正文的通道，所以这里从空白开始；保存会把当前正文整份替换掉，不是追加」——按钮叫「整份替换」而不是「保存」。

### 四、配置页的合并覆盖

配置行的 `merge` 字段（`ProfileView.merge`，空串=没有）现在可以编辑：行动作区有「合并覆盖」按钮，弹层是多行等宽文本框（`TextBox.area`），保存调 `POST /profile/profile_merge_set {"id","text"}`，返回的 `ProfileView` 里的 `merge` 就是回显源。行上显示「合并覆盖：无」或「合并覆盖：有（N 行）」（N = 非空行数）。弹层里写明**这不是 JSON，是 YAML 片段，会并到内核配置的顶层（和顶层 `dns:`、`routing:` 同级）**；清空后保存等于去掉覆盖。

### 五、自测（真机，520 DIP 窄窗）

core 用 `--serve` 副本跑（端口 47101），壳是 Release 构建。走过的流程与看到的：

- 路由：新建「示例域名直连」（域名后缀 `example.com` → 直连）→ 列表出现 `01`，`/routing/list_rules` 里确认 `id` 是新 GUID；试 `a.example.com` → 信息条 `a.example.com → 命中「示例域名直连」→ 直连`；再建一条 `test.org` → 拦截，上移/下移两次（core 侧顺序跟着变）、端点行按钮置灰、停用（核心里 `enabled:false`、行上「已停用」徽章）、删除（确认框「「示例域名直连」：域名后缀 example.com → 直连」后核心里只剩一条）。
- 规则集：新建本地集 `C-LOCAL`（url 留空）→ 行上「本地 · 0 条 · 还没更新过」；「编辑正文」贴三行 → 保存后 `entry_count:3`、行上「本地 · 3 条 · 上次更新 11-29 07:42」；删除 → 列表空。失败路径：正文填 `###!!!` → 弹层里红字「这份列表里没有任何能识别的规则」（core 原话）；下载地址填 `not-a-url` → 壳本地先拦下「下载地址必须 http:// 或 https:// 开头；地址留空才是本地集」，不去打扰 core。
- 合并覆盖：给「默认」写 `dns:\n  enable: true` → 行上「合并覆盖：有（2 行）」、notice「已保存「默认」的合并覆盖（2 行）」；关掉再点开弹层，文本框里就是刚保存的两行（说明读回的是 core 的 `merge`，不是壳自己记的）。

### 这一片刻意不做

- **策略组（`group` / `group_id`）的选择**：路由规则的动作只给 代理/直连/拦截 三选一，因为策略组页还是占位；选组等策略组页落地再接，读到 group 规则时如实显示「策略组 {id}」。
- **规则排序的拖拽**：只有上移/下移按钮，没有拖拽重排（拖拽在窄窗里容易误触，也让键盘不可达）。
- **远程规则集的源码查看**：只能看到条数与更新时间，正文要向 url 自己取；core 没有读回通道，不假装能看。
- **Geo 资产的路径/时间编辑**：只读展示 `path` / `exists` / 体积，只有「更新资产」一个动作。

### 踩到的坑

- **`upsert_rule_set` 的 `ruleSet` camelCase**（见上）：这条最容易踩，因为其余 14 条命令全是 snake_case。
- **`upsert_rule` 不生成 id**：Vue 前端用 `crypto.randomUUID()`，桌面壳必须自己 `Guid.NewGuid()`；漏了会写进一条 `id:""` 的规则。
- **`move_rule` 到端点不报错**：core 原样返回列表，所以「上移/下移」的置灰只能壳自己按行号判断（第一/最后一行），不能靠 core 报错。
- **弹层里的 TextBox 是 `AcceptsReturn` 多行**：默认的 `TextBox.input` 样式按单行算高，多行正文另加了 `TextBox.area`（等宽字体、`MinHeight=120`、换行），否则 YAML 一贴就变成横向滚动的一条。
## P2 切片 4：策略组 / 连接 / 日志，外加 I-07 窄窗复核

### 一、I-07 复核：四个宽度数字 + 根因 + 最小修法

用 `XM_DEBUG_*` 探针（已删）在 837 宽两档各量一遍，数字如下（本机 2560×1440、125%，所以 DIP×1.25=物理像素）：

| 口径 | 窗口 Bounds.Width | PageHost.Bounds.Width | 页面 Content.Bounds.Width | GetWindowRect | GetSystemMetrics |
| --- | --- | --- | --- | --- | --- |
| 窗宽 837 DIP（相当于 844×795、100% 截图器上的 837×720 窗口） | 836.8 | 577.6 | 577.6 | 1046×900 px | 2560×1440 |
| 真 837×720 px 窗口（本机 669.6×576 DIP） | 669.6 | 410.4 | 410.4 | 837×720 px | 2560×1440 |

两档里 `页面宽度 == PageHost 宽度 == 客户区宽 − 侧栏 208 − 页边距 52`，差值为 0。逐页 `DumpOverflow` 在 235.2 / 298.4 / 410.4 / 577.6 DIP 四个宽度下**没有一条控件右沿越过页面宽度**，`rootDesiredW` 也都不超过 `pageW`。像素层面复核 837×720 那组：卡片左边 x=292 px、右边 x=804 px（宽 513 px = 410.4 DIP），窗口右沿 836 px，右侧 32 px 外边距完整。

**结论：I-07 的「右沿被裁」不是页面布局缺陷。** 根因有两条，都在取证/窗口尺寸这一层：

1. **截图或 UIA 进程不 DPI-aware**：它按 1.25 折算坐标去截 1046×900 的物理窗口，只截到 837×720 的一块，右边 20% 直接丢掉——卡片右圆角、notice 条、URL 尾巴被切，画面和 issue 描述一模一样。同一窗口改成 `SetProcessDPIAware()` 再截，右圆角与 26 DIP 外边距都在。UIA 报的 `BoundingRectangle` 是裁剪后的矩形，所以「无越界」当初证明不了没裁，反过来也不成立。
2. **小屏分支拿 Avalonia 报的 `Screens.Scaling` 折算窗口尺寸**（I-06 里已记录它会「说 1.5、实际 1 px/DIP」）。报小了，`screenWidth / Scaling` 得到的 DIP 宽度被合成器按更大倍率画出来，窗口就比屏幕宽，右侧连内容一起被屏幕边缘切掉——这也会正好切在右沿。

**最小改动（`MainWindow.axaml.cs`，布局文件一行没动）**：新增 `MeasureDipFactor(IntPtr handle)`，用 `GetWindowRect(handle) / Bounds.Width` 实测「每 DIP 多少物理像素」（实测值不合理时才回退到 `hostScale()`）；`SettlePlacement()` 的小屏分支（`screenWidth < 1140 || screenHeight < 760`）改用它算 DIP 上限，并去掉原来的 `return`，继续走下面已有的 `GetWindowRect` 三轮校验循环——最终以真实矩形是否越出屏幕为准。这样报告值和实测值不一致时，窗口尺寸跟实测走。

四页截图（Release 构建、窗口 837×720 px）：`D:\tmp\p2d\final837-routing.png`、`final837-profiles.png`、`final837-rulesets.png`、`final837-subscriptions.png`。

### 二、策略组页 `Views/GroupsView`

| 命令 | 请求体字段 | 返回 | 壳里的用法 |
| --- | --- | --- | --- |
| `list_groups` | 无 | `ProxyGroup[]`（裸数组） | 进页面/刷新 |
| `upsert_group` | `{"group":{id,name,enabled,kind,members,selected}}` | `ProxyGroup[]` | 新建 + 编辑共用；**id 由壳生成**（`group-` + GUID 前 8 位） |
| `delete_group` | `{"id"}` | `ProxyGroup[]` | 先确认；文案写明指向它的规则会被改回当前节点 |
| `select_group_member` | `{"id":…,"nodeId":…}` | `ProxyGroup[]` | 行内每个成员一个「选它」按钮 |
| `toggle_group` | `{"id"}` | `ProxyGroup[]` | 「停用/启用」按钮（不是 CheckBox） |
| `engine/group_delay` | `{"id"}` | `u32` | 「测整组延迟」，一个组**只回一个数** |

`ProxyGroup` 字段：`id`、`name`、`enabled`、`kind`、`members`（节点 id 数组，有序）、`selected`（可为 null）。`kind` 是 kebab-case 字符串，一共四个：`select` / `url-test` / `fallback` / `load-balance`；壳里的中文是「手动选择 / 自动测速 / 回退 / 负载均衡」。

core 的 `ProxyGroup::validate()` 有三条硬约束，壳在提交前就该拦住：`name` 不能空、**`members` 至少一个节点**（空成员 400「策略组「x」至少要有一个节点」）、`selected` 必须在 `members` 里。壳的弹层因此把成员做成了必选（一个都没勾时「保存」直接红字，不去打扰 core）。

`delete_group` 有副作用：**指向该组的规则 action 会被 core 改写成「当前节点」**，所以确认框写的是「指向它的规则会被改回当前节点」，不是「什么都不影响」。

### 三、连接页 `Views/TrafficPage`

| 命令 | 请求体字段 | 返回 | 壳里的用法 |
| --- | --- | --- | --- |
| `engine/traffic_sample` | 无 | `TrafficSample \| null` | 采样一次 / 每秒自动采样；**`null` = 内核没在跑（不是错误）** |
| `engine/traffic_history` | `{"minutes":60}` | `TrafficPoint[]` | 页面底部「最近一小时」列表 |
| `engine/traffic_clear_history` | 无 | 无（null） | 「清空历史」 |
| `engine/close_connection` | `{"id"}` | 无 | 行内「断开」 |
| `engine/close_connections` | `{"ids":[…]}` | 无 | 「断开全部」（当前采样里的全部 id） |

**没有 `/engine/connections` 这条路由**：连接表就在 `traffic_sample` 里。所以「刷新连接」和「采样」是同一次请求，页面上是一个「采样一次」按钮，不是两个。

`TrafficSample` 字段：`up_total`、`down_total`、`direct_up`、`direct_down`（后两个可空）、`connections`（`ConnectionInfo[]`）、`supports_connections`（bool）。
`ConnectionInfo`：`id`、`host`、`network`、`rule`、`chains`（string[]）、`upload`、`download`（可空）、`start`（RFC3339）、`process`。

⚠️ **`up_total` / `down_total` 是累计字节，不是速率。** 壳不假装有速率通道：它记下相邻两次采样的字节数与真实时间差自己算（Δt < 0.05 s 或计数回退时显示「—」），页面底部的说明也照实写「速率是壳按相邻两次采样差/真实时间算的，不是内核直接给的」。

`supports_connections == false` 是第三种状态，不能写成「没有连接」：Xray 没有 Clash API，读不到连接表，页面显示「该内核不提供连接列表」并把「断开全部」置灰。

失败原话（内核没跑时点断开）：`500` + `{"error":{"code":"engine","message":"内核没在运行，没有连接可断开"}}`；非 sing-box：`500` +「Xray 不提供连接列表，断不开单个连接」。

### 四、日志页 `Views/LogsView`

| 命令 | 请求体字段 | 返回 | 壳里的用法 |
| --- | --- | --- | --- |
| `engine/engine_log_tail` | `{"kind":"xray\|sing-box","lines":500}` | `string` | 「刷新一次」，整段替换文本框 |
| `engine/engine_log_delta` | `{"kind":…,"since":<字节游标>}` | `LogDelta{text,size,reset}` | 「实时追尾」每秒递增 |
| `engine/engine_log_clear` | `{"kind":…}` | 无（null） | 「清空日志」 |

`kind` 只有两个值：`xray` / `sing-box`；**壳默认跟随当前内核**（`CoreStatus.Kind`），用户手动选过之后才不再跟随。日志文件是 `log_dir/{kind}.log`，服务模式下在 `%ProgramData%\X-Matrix\`。

`LogDelta.size` 是**字节游标**（不是行数）：`text` 是本页新增的文本，`size` 是读完之后的新文件大小，`reset=true` 表示文件变短了（被清空/轮转），壳必须从头重读——所以「追尾」逻辑是 `since = size`，`reset` 时先清屏再把游标归零。`tail` 只读文件末 64 KiB、`lines` 被 clamp 到 1–2000，单页上限 256 KiB，壳超过 600 KB 就裁到 400 KB 防止文本框无限长。

`engine_log_clear` 对不存在的文件也返回成功；**服务模式下日志是 SYSTEM 写的，普通权限清不掉**，此时 core 回 `Io` +「清空日志失败（路径）：…服务模式下的内核日志是 SYSTEM 写的…」，壳把原话贴到 notice，不显示「已清空」。

### 五、自测（真机：core `--serve` + Release 壳，UIA 真点）

- **策略组**：点「新建策略组」→ 名称填 `Fallback-Test-Group`、类型选「回退」（键盘 ↓↓）、成员勾两个 → 保存。core `list_groups` 返回 `{"kind":"fallback","members":["vless-18ea2e7eabfffa7c-0","vless-demo-hk-1"],"selected":"vless-18ea2e7eabfffa7c-0"}`（id=`group-f9c94f9d`）。点第二个成员那行的「选它」→ `selected` 变成 `vless-demo-hk-1`。点「测整组延迟」→ notice 是 core 原话「内核没在运行，测不到真实延迟；先启动内核」（`engine/group_delay` 返回 `{"error":{"code":"engine",…}}`，同一条话）。点「停用」→ `enabled:false`、按钮变「启用」；再点 → `enabled:true`。点「删除」→ 确认框「「Fallback-Test-Group」…」，确认后 `list_groups` 变 `[]`、摘要「0 个策略组」。
- **连接**：内核没跑时进页面 → 空态「内核没在运行」、说明「启动内核后这里才会出现连接」、历史「还没有历史记录」、「断开全部」置灰。点「采样一次」→ `engine/traffic_sample` 真实返回 `null`，摘要仍是「内核没在运行 · 累计 ↑ — ↓ —」，不报错、不编数。
- **日志**：`xray.log` 先写 3 行 → 点「刷新一次」→ 文本框 3 行、摘要「Xray 日志 · 已加载文件末尾 500 行（…）」。追加 2 行再刷新 → 5 行。勾「实时追尾」后再追加 1 行 → 4 秒内自动多出该行（无需再点刷新）。点「清空日志」→ 文件变 0 字节、文本框清空、`engine_log_tail` 返回 `""`。

### 六、与任务书不一致的地方（都照 core 改了）

1. **组类型不是「fallback / balance」两个**：core 的 `GroupKind` 是四个 kebab-case 值 `select` / `url-test` / `fallback` / **`load-balance`**（不是 `balance`）。
2. **`group_delay` 不逐成员探活**：它收 `{"id"}`、只回一个 `u32`（整组一个延迟）。任务书写的「探活该组所有成员」在 core 里没有对应通道，壳如实只显示一个组级数字，并在按钮旁注明。
3. **没有 `/engine/connections`**：连接表在 `traffic_sample.connections` 里，采样与连接列表是同一次请求。
4. **`select_group_member` 的字段是 `nodeId`（camelCase）**，这条参数结构体挂了 `#[serde(rename_all="camelCase")]`，传 `node_id` 会 `missing field nodeId`。
5. **`traffic_sample` 的 `up_total`/`down_total` 是累计字节**，不是速率；任务书按速率列字段，壳改为自己差分。
6. **`LogDelta.size` 是字节游标**，不是行数上限；`reset` 表示文件变短。
7. 任务书里这些命令都写成 GET，**实际全是 POST**（和前面几片一样）。

### 这一片刻意不做

- **策略组嵌套**：`members` 只接受节点 id，不支持「组里套组」（core 的 `members` 就是这个语义，壳不自己发明）。
- **连接的地理位置 / 进程图标**：`ConnectionInfo` 只有 `host`/`process` 字符串，没有 IP 归属或可执行文件路径，页面只照实显示这两项。
- **日志搜索 / 过滤**：只有 tail、追尾、清空三件事，没有关键字过滤（日志页要的是「看见内核在说什么」，不是日志分析器）。

### 踩到的坑

- **`Screens.Scaling` 不能当作真倍率用**（I-06 遗留 + I-07 复核）：见第一节，小屏分支现在用 `GetWindowRect / Bounds.Width` 实测。
- **`ListBox` 多选要走 `SelectionMode="Multiple"`**，编辑策略组时成员多选框一次只能勾一个的话，多半是写成了 `Single`；壳是 Multiple + 代码里按 `_nodes` 顺序回填 `SelectedItems`。
- **日志文本框的滚动条要写 `ScrollViewer.VerticalScrollBarVisibility`**（不是裸 `VerticalScrollBarVisibility`），否则 Avalonia 编译期报 `AVLN2000 无法解析属性`。
- **「实时追尾」开着时「刷新一次」要置灰**：`tail` 是快照、`delta` 是增量，两个同时用会把游标搞乱（快照覆盖正文后 `since` 还停在旧游标，会重复或漏行）。
- **`traffic_sample` 返回 null 不是错误**：`ReadFromJsonAsync<TrafficSample?>` 要允许 null，按「内核没跑」渲染，不要当成 bad_response 抛异常。
