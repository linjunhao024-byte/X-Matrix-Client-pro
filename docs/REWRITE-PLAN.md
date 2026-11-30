# 重写计划：Avalonia UI + Rust 内核 sidecar

> 决策日期：2026-11-28。用户原话：「按照顶部候选表剩下的执行」之后，真人实测中提出
> 「不要 Tauri 形式，要 Clash 的 UI 设计质感」，并在给出两条路线后选择
> **「换原生框架重写（Avalonia / Qt）」**，进一步确认为 **Avalonia + Rust sidecar**。
>
> 本文件是这次转向的路线图与判据。它的地位低于 `docs/ACCEPTANCE.md`（行为真相源），
> 高于普通笔记：每次阶段推进都要在下面「进度」表里留一行。

---

## 0. 为什么会有这次转向（先把话说明白）

- 现状：Tauri 2（Rust 后端）+ Vue 3（前端）。**Clash Verge Rev 也是同一套**（Tauri + 前端框架），
  所以「Clash 的形式」并不等于「原生控件」；v2rayN 才是 .NET 原生控件那一支。
- 但用户的直观感受没错：现在的应用带着**浏览器的味道**——权限气泡、文本可拖选、右键出网页菜单、
  Ctrl+滚轮缩放、启动闪黑窗、内存偏高。这些是**我们没做的产品化**（`tauri.conf.json` 连
  `visible:false` 都没设、CSS 里没有一条 `user-select:none`），不是框架做不到。
- 结论：即便这些都能在 Tauri 里修掉，用户要的是**原生控件的质感**（菜单、滚动、焦点、托盘、
  字体渲染都由系统画）。这个诉求只有换 UI 层才能满足，所以按用户选择重写。

## 1. 架构决定

```
┌────────────────────────────┐        ┌──────────────────────────────┐
│ XMatrix.exe（Avalonia, C#）│  HTTP  │ x-matrix-core.exe（Rust）    │
│ 窗口/托盘/主题/i18n/视图    │ ─────► │ 内核进程、配置生成、系统代理、│
│ 只负责画界面与发命令        │ JSON   │ TUN、服务模式、WebDAV、多配置 │
└────────────────────────────┘        └──────────────────────────────┘
```

- **保留**：`src-tauri` 里除了 Tauri 接线以外的全部 Rust 逻辑（`engine/`、`sysproxy/`、
  `net/`、`service.rs`、`commands/` 里的业务体、539 个单测）。它们是这个项目最贵的部分。
- **重写**：所有用户可见层——11 个视图 + 14 个组件 + 主题 token + i18n 装配 + 托盘 + 单实例 +
  提权握手。设计语汇（颜色、圆角、间距、信息层级）从 `src/styles/tokens.css` 与现有页面
  逐条搬到 Avalonia 样式里，像素级对齐，不重新发明。
- **丢掉**：`tauri` / `tauri-plugin-*` 依赖、`src/` 整个 Vue 前端、`src/services/bindings.ts`。
- **传输**：回环 HTTP/1.1 + JSON（沿用 `src-tauri/src/net/http.rs` 的极简风格，服务端同样手写，
  不引入 axum/hyper）。端口由 core 启动时选一个空闲端口，写入
  `%APPDATA%\com.xmatrix.client\core.endpoint`（`{"port":…,"token":…,"pid":…}`）；
  UI 读这个文件连上去，请求带 `X-Core-Token`。文件权限仅当前用户可读。
- **谁拥有内核**：core。UI 退出不该杀内核（托盘常驻语义不变），core 常驻；UI 与 core 的
  生命周期解耦，关窗口 = 隐藏，退出 = 给 core 发 `shutdown`。
- **提权**：仍由 UI 层发起（`ShellExecuteEx runas` 拉起自己 + `--relaunch-wait=<pid>` 握手），
  但 core 若以非管理员运行，提权后需要重启 core（沿用现有 `elevate.rs` 的判据）。
- **服务模式**：`XMatrixKernel` 服务与作业目录协议原样保留，core 是唯一客户端。

## 2. 阶段与判据

| 阶段 | 目标 | 判据（可核对） | 预计 |
|---|---|---|---|
| P0 骨架 | core 暴露 5 条命令（状态、节点列表、启停内核、设置读写、版本） | Avalonia 壳能连上 core，节点页读出真数据并启停内核一次；`ProxyEnable` 变化正确 | 3–5 天 |
| P1 通道 | 98 条 IPC 全部映射成 HTTP 路由 + token 校验 + 错误码 | 一条脚本把 98 条逐个打通（含错误分支），Rust 侧 539 测试仍全绿 | 1 周 |
| P2 视图 | 11 个视图按依赖序迁移（节点→订阅→路由→策略组→连接/日志→配置→规则集→设置→关于→首页） | 每页与 Tauri 版截图并排比对：布局、字号、颜色、空态、错误态一致 | 3–4 周 |
| P3 系统面 | 托盘、单实例、热键、提权、服务模式、轻量模式、打包（单安装包带 core） | §56/§57/§60 的既有判据在 Avalonia 版重跑通过 | 1 周 |
| P4 验收 | 按 `docs/ACCEPTANCE.md` §49–§65 逐节在新 UI 重跑 | 每节新增「Avalonia 版」小节；旧 Tauri 版结论保留不删 | 1 周 |

**并行共存**：P0–P2 期间 Tauri 版必须保持可构建、可安装（用户还在用它实测）。
只有 P4 全部通过后才删 Vue 前端。

## 3. 边界与禁区

- 不在本机起内核、不写本机系统代理（沿用全局规则）；真机一律 cloudpc-test。
- 重写期间**不再往 Vue 里加新功能**；新需求一律进 Avalonia 版。
- Rust 侧的对外行为（配置生成、错误文案、命令语义）**不改**；只加一层 HTTP 映射。
- i18n：873 键 × 3 语言从 `scripts/i18n-pairs.json` 直接生成 C# 资源，不手抄。
- 设计：颜色/圆角/间距一律取 `src/styles/tokens.css` 的现值；`C:\Users\83611\DESIGN-SKILL.md`
  的门槛（不允许写死颜色、圆角 ≤ 20 等）在 Avalonia 样式里同样适用。

## 4. 风险

1. **观感回退风险**：原生控件默认样式平庸，若照搬 token 不做细节（阴影、层级、间距节奏），
   会比现在的 Vue 版更丑。对策：P2 每页必须并排比对截图，不达标不算完成。
2. **迁移期双份维护**：修 bug 要判断改哪一边。对策：bug 先修 Rust/核心层，UI 层两版各跟一次；
   Vue 版只做「不修就不能用」的修复。
3. **Rust 依赖 Tauri 的运行期**：`commands/` 里用了 `tauri::State`/`AppHandle`（事件、托盘、
   窗口）。对策：P0 就把业务体与 Tauri 接线分开（`commands` 只留薄壳，业务进 `core/`），
   这也是 P1 能一条条映射的前提。
4. **时间**：按上表 6–7 周；若中途用户改主意，P0/P1 的产出（core 通道）对 Tauri 版也仍有价值。

## 5. 进度

| 日期 | 阶段 | 做了什么 | 判据结果 |
|---|---|---|---|
| 2026-11-28 | 决策 | 用户选定 Avalonia + Rust sidecar；本文件建立 | — |
| 2026-11-28 | 记账 | 实测问题 I-01（闪黑窗）、I-02（剪贴板权限气泡）、I-03（回首页再闪两次）登记在 `docs/ISSUES.md` | — |
| 2026-11-28 | **P0 完成** | `x-matrix-core.exe --serve`：端点文件（tmp+rename）+ token 校验 + `/health` `/status` `/nodes` `/engine/start` `/engine/stop` `/shutdown`；Avalonia 壳（`desktop/XMatrix.Desktop`）四项导航 + 节点页读真数据 + 窗内启停内核；顺手挖出四个真缺陷（core 继承 `set_nonblocking`、`PostAsJsonAsync` 的 chunked 正文、`HttpClient` 连接复用、错误行被刷新抹掉） | §66 八条判据全过：`xray#2424` + `ProxyEnable=1 ProxyServer=127.0.0.1:7890` + `/status running=True`；停止后全复原。本机 `cargo test --lib` 564 / `npm run check` 136 || 2026-11-29 | **P1 批次 A 完成**（engine 22 + sysproxy 2） | 业务体搬进 `src-tauri/src/services/`，`commands/{engine,sysproxy}.rs` 只留薄壳；`core/endpoints.rs` 改表驱动 `ROUTES`（P0 六条 + 新 22 条）+ `NOT_ROUTED`；`every_ipc_command_has_a_route()` 对 `["engine","sysproxy"]` 严格断言 24 条 | 云电脑逐条打：`200=17 non-200=6`（6 条全是设计内错误分支），`engine_apply`/`engine_start` 起 `xray#3048`/`xray#6172` 且 `ProxyEnable=1 ProxyServer=127.0.0.1:7890`，`engine_stop` 复原；`cargo test --lib` **590** / vitest 136 / `bindings.ts` 未变 |
| 2026-11-29 | **P1 批次 B 完成**（node 12 + group 5 + process 1 + import 2） | `services/{node,group,process,import}.rs`；四个 `commands/*.rs` 变薄壳（`probe_nodes` 因 `block_on` 依赖留在壳里）；`core/endpoints.rs` 加 20 条路由，`state_route!` 宏覆盖 15 条；覆盖测试 6 模块断言 44 条 | 云电脑逐条打：`200=17 non-200=3`（3 条都是我喂错 id 的设计内 404）；`upsert_group`/`select_group_member`/`toggle_group`/`delete_group` 状态正确、`export_node_links` 出真链接、`test_nodes_latency` 实测 37 ms；`cargo test --lib` **622** / vitest 136 / `bindings.ts` 未变 |
| 2026-11-29 | **P1 批次 C 完成**（subscription 6 + ruleset 9 + routing 6） | `services/{subscription,ruleset,routing}.rs`；`loaded_sets` 下移到 services，批次 A 的分层倒挂消除；`core/endpoints.rs` 加 21 条路由；覆盖测试 9 模块断言 65 | 云电脑逐条打：`200=14 non-200=6`（6 条是我给的不存在 id，404 正确）；`upsert_rule` 后 `test_domain a.example.org` 命中 `C-RULE`；`create_rule_set`/`create_subscription` 落盘并读回；`geo_assets` 6 条；`cargo test --lib` **637** / vitest 136 / `bindings.ts` 未变 |
| 2026-11-29 | **P1 完成（98/98 有归属）** | 批次 D：settings 4 + profile 6 + backup 2 + webdav 3 + kernel 2 + service 3 + elevate 2 + system 11；22 条路由 + 11 条 `NOT_ROUTED`（弹框/窗口/进程生命周期动作）；`COVERED_MODULES` 17 模块、断言 `checked == 98`，通道共 91 条路由 | 云电脑逐条打 19 条：`200=12 non-200=7`（7 条是我给的空体/错 id/错字段名，均产品正确）；`kernel_check` 真问 GitHub 得 v26.11.9（16,697,596 B）、`check_update` 得 v0.1.0、`exit_ip` 得 180.119.140.33；`profile_merge_set` 补测 200；`cargo test --lib` **647** / vitest 136 / `bindings.ts` 未变 |
| 2026-11-29 | **P2 切片 1：壳 + 首页 + 节点页** | `Resources/{Theme,Controls}.axaml`（浅/深两套 token，控件样式全 `DynamicResource`）；自绘 40px 标题栏 + 208px 侧栏（4 组 11 入口）+ `ContentControl` 页面缓存；`Views/{HomeView,NodesView,PlaceholderView}`；9 个未迁页统一「P2 之后接入」 | 云电脑实测：窗口 837×720 完整在屏内；首页读真状态、节点页两行节点、深色切换生效；窗内点「启动」→ `xray#4024` + `ProxyEnable=1 ProxyServer=127.0.0.1:7890`，点「停止内核」→ `ProxyEnable=0`；`/shutdown` 后端点消失、无残留；`dotnet build` 0 警告 0 错误、publish 219 文件。当场修掉四个缺陷（MinWidth 960 挡小屏、首页硬一行、工具栏溢出与搜索框居中、NodeItem 的 UIA 名字） |
| 2026-11-29 | **P2 切片 2：订阅 + 配置 + 主题持久化** | `Views/SubscriptionsView`（建完即拉、行上显示 core 原话）、`Views/ProfilesView`（建/改名/使用/删，删当前档由 core 拒绝）、`Services/ShellUi.cs`（`shell-ui.json` 记住深浅色）；配置页只读显示「合并覆盖：有/无」 | 云电脑实测（§72）：建订阅 `http://127.0.0.1:9/z` → 行 + `「P2B2」更新失败：拉取订阅失败：error sending request for url (...)`；新建 `P2B-C` → 切换 → `使用中：P2B-C` → 切回默认；深色写入 `{"dark":true}` 且重启后仍是深色；`dotnet build` 0 警告 0 错误、publish 219 文件；`/shutdown` 后 `ProxyEnable=0x0`。遗留 I-06（窄窗列表页横向溢出） |
| 2026-11-29 | **P2 切片 3：路由 + 规则集 + 合并覆盖** | `Views/RoutingView`（10 种 matcher、上移/下移/停用/删除/试域名）、`Views/RuleSetsView`（本地集正文整份替换、geo 资产、远端刷新）、配置页「合并覆盖」YAML 编辑；`Converters/ClampWidthConverter.cs` 修首页/节点页写死宽度的卡片 | 云电脑实测（§73）：建规则 → core 同一条 JSON → 试域名命中 → 上移改顺序 → 停用 `enabled:false` → 删除掉一条；本地集 `entry_count` 0→2；`merge: "dns:…"`；837×720 窗口无 UIA 越界。遗留 I-07（列表页右沿视觉裁剪） |
| 2026-11-29 | **P2 切片 4：策略组 + 连接 + 日志** | `Views/GroupsView`（四种 GroupKind、选成员、测整组延迟、停用、删除）、`Views/TrafficPage`（采样/历史/断开/清空，累计字节差分算速率）、`Views/LogsView`（尾行/字节游标增量/清空）；`MainWindow.axaml.cs:288` 新增 `MeasureDipFactor()` | 云电脑实测（§74）：组建→选成员→停用→删除 core JSON 全对；连接页内核没跑显示 core 原话不编数；日志 3→5 行→清空 0 字节。**I-07 撤回**（截图进程不 DPI-aware 的伪影） |
| 2026-11-29 | **P2 切片 5：设置页 + 关于页** | `Views/SettingsView`（端口/系统代理+PAC/TUN 三条/内核与启动/测速/网络细节/WebDAV/热键/其它，整份回写）、`Views/AboutView`(app_info/check_update/exit_ip/app_elevated + 能力表照 §64)；关键控件加 `AutomationProperties.AutomationId`（`system-proxy`/`pac-enabled`/`tun-enabled`/`mixed-port`/`save-settings`/`check-update`/`exit-ip`） | 云电脑实测（§75）：系统代理开关写 `store.json`（`True→False→True→False`）；端口 7890→7891→越界 70000 被前端拦住不写盘→回 7890；关于页 `app_info`/`check_update`(真问 GitHub, `v0.1.0 has_update false`)/`exit_ip`(`180.119.140.33 via direct`)/`app_elevated true`；能力表 TUN 与内核更新两行文字实测与 §64 一致；`w2 fits: True`。新记 I-09（GitHub 上 v0.1.0 的 Release 正文过时） |
| 2026-11-29 | **P3 切片 1：托盘 + 单实例 + 启动/关闭行为** | `Services/{TrayService,SingleInstance,AutostartService}.cs`；`App.axaml.cs:66` 判定 `start_minimized`（3s 超时一律显示窗口）、`MainWindow.axaml.cs:607/612` 判定 `close_to_tray`、`:555/1257/1282/642` 四个托盘回调；`Program.cs:22` 第二实例唤醒后退出 | 云电脑实测（§76，16 条判据）：点 × 收进托盘（窗口 vis=False、壳与 core 都活、`shell.log` 有记录、全屏截图见托盘图标）→ 再启动一次 `shells=1` 且窗口回前台；`close_to_tray=false` 时点 × 壳与 core 双退出且 `ProxyEnable=0`；`start_minimized` 启动无可见窗口、第二次启动叫出来；自启注册表 `"C:\p3\XMatrix.Desktop.exe"` 写入/删除与 core `autostart_status` 一致。新记 **I-10**（壳不自己拉起 core，自启只能起空壳） |
| 2026-11-29 | **P3 切片 2：壳管 core 生死 + 提权行 + 热键回显（修 I-10）** | `desktop/XMatrix.Desktop/Services/CoreProcess.cs`（381 行：`EnsureRunningAsync`/`ShutdownOwnedAsync`/`ResolveExe`/`LaunchAsync`/`HealthyAsync`）、`Program.cs:48` 先确保 core 再建 UI + `--relaunch-wait` 交接、`MainWindow.axaml.cs:641/649/693/885/1050`（`IsExiting`/`ExitApplicationAsync`/`RestartElevatedAsync`/`RefreshAsync` 开头确保 core/`SetElevation`）、`SettingsView.axaml:136-148` 提权三件套（`elevation-status`/`elevation-restart`/`elevation-error`）+ 四个热键框 `hotkey-*-hint`、`SettingsView.axaml.cs:119/158/164/177/197/225/239` | 云电脑实测（§77，15 条判据）：**只起壳**→15 秒内 `core 已连接`、`shells=1 cores=1 endpoint=port=11365 pid=8400`，`shell.log` 写「启动：已起 core」；关壳→`shells=0 cores=0 endpoint=absent`、日志写「退出：已请求自己起的 core shutdown / 已正常退出」；**先起 core 再起壳**→复用不重起（同 pid 3712），关壳后 `cores=1 endpoint=present`、日志写「core 不是本壳起的，不关它」；提权行 `已以管理员身份运行` + 按钮禁用「无需提权」；`Ctrl+Shift+Nope` 保存后 `hotkey-mode-hint` 显示 core 原话「看不懂「Nope」这个按键…」、改回 `Ctrl+Shift+M` 后消失；`ProxyEnable` 全程 0。未验：UAC 未提权分支（云电脑 `EnableLUA=0`）、真实物理热键按下 |
| 2026-11-29 | **P3 切片 3：6 预设强调色 + 自定义 + 轻量模式** | 新 `Services/AccentTheme.cs`（308 行：6 预设浅/深两套、`Normalize/Resolve/TryParseHex`、HSL 派生自定义色、WCAG 选对比色、`Apply` 改已合并字典的 `SolidColorBrush.Color` 与 `BgGlow`）、新 `Services/LiteMode.cs`（62 行：`EmptyWorkingSet` + 前后 MB）、`Services/ShellUi.cs` 加 `Accent`、`SettingsView.axaml` 新「外观」卡片（`accent-*` 九个 AutomationId）、`MainWindow.axaml.cs:2655` 的 `ApplyAccent/ApplyLiteMode/TrimWorkingSet/StopTrayHeartbeat`、`LogsView/TrafficPage` 的 `Suspend/Resume` | 云电脑实测（§78，12 条判据）：像素统计证明变色（`accent-before` 靛蓝 1432 / 翠绿 81 → 点翠绿后 靛蓝 82 / **翠绿 1431**；自定义 `#0ea5e9` → **天蓝 1255**；reset 后靛蓝 1432）；`shell-ui.json` 依次 `{"dark":false,"accent":"emerald"}` → `{"accent":"#0ea5e9"}` → `{"dark":false}`；非法 `zzz` 给红字且文件不变；重启后仍 `accent:"emerald"` 且整屏靛蓝 **0** / 翠绿 **1596**；轻量模式 `工作集收缩：205 MB → 2 MB`、日志 25 秒行数 45→45（不追尾）。**真机抓到并修掉一个崩溃**：`Color.Parse("1F5B5BD6")` 抛 `FormatException` 让壳在窗口出来前就死（`AccentTheme.cs:182`）→ 补 `#` 前缀并全改 `TryParse`/`ParseOr`。未验：深色主题下的强调色截图、轻量模式关掉后追尾恢复 |
| 2026-11-29 | **P3 切片 4：三语基础设施 + 外壳文案** | 新 `Services/Loc.cs`（`Current/T/Changed/SetLanguage`，查不到→zh→键名）、`Services/LocUi.cs`、`desktop/tools/gen_i18n.py`（从 `scripts/i18n-pairs.json` 生成三份 873 键 json，字节稳定）、`Resources/i18n/{zh,en,tw}.json`（EmbeddedResource）、`Services/ShellUi.cs` 加 `Language`、`MainWindow.axaml` 11 个导航按钮补 `AutomationId=nav-*` 并本地化侧栏/页头/底栏 | 云电脑实测（§79，12 条判据）：`English` → 侧栏 `Home/Nodes/…/About`、`shell-ui.json` `{"language":"en"}`；`繁體中文` → `首頁/節點/…/關於`、`language:tw`；**杀掉壳重开仍是繁体**；切回简体正常；每轮 `ProxyEnable=0x0`。当场修掉字典缺陷：`nav.profiles` 与 `nav.settings` 的繁体都是「設定」→ 改成「設定檔」并重生成两版字典。未验：页面正文（大部分仍中文）、分组标题、英文/繁体窄窗排版 |
| P4 切片 1 | 代理模式 / 保存闭环 / stale / 还原系统代理 | ✅ 2026-11-29（§80） |
| P4 切片 2 | 节点页的增/改/删/排序/标签/探测 | ✅ 2026-11-29（§81） |
| P4 切片 3 | 节点导入（粘贴 / 剪贴板 / 文件 → 预览 → 写入） | ✅ 2026-11-29（§82） |
| P4 切片 4 | 节点导出（分享链接 / 二维码 / 批量导出） | ✅ 2026-11-29（§83） |
| P4 切片 5 | 真实延迟 / 带宽 / 内核信息与配置预览 | ✅ 2026-11-29（§84） |
| P4 切片 6 | 订阅编辑 / 到期检查 / 流量行 | ✅ 2026-11-29（§85） |
| J2 | 每行一个可访问 id（I-12）/ 勾选框矩形（I-13）/ I-06 撤回 | ✅ 2026-11-30（§87） |
| J2b | 删除/保存后底栏回到真相（I-14） | ✅ 2026-11-30（§88） |
| J3 | 剪贴板走插件（I-02）/ 发布说明（I-09）/ 自启值分家（I-10，部分） | ✅ 2026-11-30（§89，I-10 仍欠 core 侧守卫） |
| J4 | 自启值分家（I-10 第二半：core 只在值真变时动注册表、删除只认自己的值） | ✅ 2026-11-30（§90） |
| J5 | 复查 I-04（撤回：Invoke 只在 disabled 时抛）与 I-05（小屏右沿已修） | ✅ 2026-11-30（§91） |
| S7 | core 后台行为（自动连接 / 内核退出监测 / 订阅到期 / 启动测速 / 代理回收） | ✅ 2026-11-30（§92） |
| S8 | 壳自己的四个全局热键（启停内核 / 显隐窗口 / 切模式并重启 / 测全部） | ✅ 2026-11-30（§93） |
| S9 | 内核更新检查/替换与服务模式（安装、卸载、状态） | ✅ 2026-11-30（§94） |
| S10 | 进程选择器 + 路由动作真的指向策略组（顺带修掉 process → process_name） | ✅ 2026-11-30（§96） |
| S11 | 日志筛选/复制/清空、连接搜索/聚合/排序/CSV | ✅ 2026-11-30（§97） |
| S12 | 托盘节点子菜单、关于页诊断包 | 🟡 2026-11-30（§98：代码与本机单测完成，托盘真机未验） |
| S13 | 三语正文（1757 键，硬编码中文 1368→132） | ✅ 2026-12-01（§99 本机 + §101 真机三语切换） |
| P5 切片 1 | Avalonia 版单文件安装包（NSIS，壳 + core） | ✅ 2026-12-01（§100 产物 + §101 真装/卸） |
