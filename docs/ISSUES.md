# 实测问题记录 / Issues found in real use

> 用途：用户真人实测中发现的问题，按发现顺序登记。每条写清「现象 / 复现 / 根因 / 影响 / 修法 / 状态」。
> 状态只有三种：`未修`、`已修（待真机复核）`、`已修并复核`。
> 验收结论仍写在 `docs/ACCEPTANCE.md`；本文件只做问题台账，不替代验收章节。

---

## I-01 以管理员身份启动时，屏幕上闪 1–3 个黑窗口（cmd / PowerShell 样式）

- **报告**：2026-11-28，用户实测（第一条问题）。
- **现象**：双击（或以管理员身份运行）`X-Matrix.exe` 后，桌面/任务栏一闪而过 1～3 个黑色控制台窗口，随后主窗口正常出现。分辨不出里面是什么，但明显不是应用自己的界面。
- **复现**：启动应用即出现；数量随「这一次有哪些地方要读内核版本」变化，所以是 1～3 个而不是固定数。
- **根因**：应用是 GUI 子系统程序（没有自己的控制台）。而 Xray / sing-box 都是**控制台子系统**可执行文件；用 `std::process::Command` 启动它们时如果没有 `CREATE_NO_WINDOW`，Windows 会为子进程**新分配一个控制台**，于是一个黑窗口一闪。代码里两条路径漏了这个标志：
  - `src-tauri/src/engine/runtime.rs:1012` `Runtime::version()` —— 首页与设置页「内核版本」都靠它，两个内核各一次；
  - `src-tauri/src/commands/kernel.rs:134` `probe_version()` —— 内核安装时对暂存文件跑 `version`，再闪一次。
  - 对照：真正起内核的 `src-tauri/src/engine/runtime.rs:111`（`start()`）、`src-tauri/src/engine/temp.rs:135`（临时试跑）、`src-tauri/src/service.rs:727`（服务里起内核）、`src-tauri/src/service.rs:624`（`icacls`）**都带了** `CREATE_NO_WINDOW`，所以只有「读版本」这一路会闪。
- **影响**：不影响功能，但第一印象很差，像在偷偷起后台命令；而且以管理员身份运行时更容易被注意到（同一登录会话里窗口直接绘制在桌面上）。
- **修法**：两处 `Command::new(...)` 加 `creation_flags(CREATE_NO_WINDOW)`（做法与 `start()` 完全一致）；再抽一个 `crate::sysproc::hidden(cmd)` 之类的助手，避免以后新增调用点又漏。改完在云电脑上启动应用，用「黑窗口计数」复核：应当 0 个。
- **补充观察（2026-11-28，用户实测）**：不只是启动那一次——**从侧栏其它页面点回首页时，同样会闪两次**。这印证了根因：`HomeView` 挂载时会为两个内核各读一次版本（`engine.versions`），每次进入首页就重新探一次，于是两闪。修法同上；顺带应把版本缓存到 store（同一进程内不重复 fork），否则每来回切一次都多两次进程创建。
- **修法（已做，2026-11-29）**：新增 `src-tauri/src/sysproc.rs:25` 的 `hidden(program)`（Windows 下 `creation_flags(0x0800_0000)`），6 个 `Command::new` 调用点全部改走它（`engine/runtime.rs:112`、`engine/runtime.rs:1100`、`engine/temp.rs:139`、`service.rs:621`、`service.rs:723`、`services/kernel.rs:144`），三处重复的 `CREATE_NO_WINDOW` 常量与 `CommandExt` import 删除；再加 `sysproc::tests::every_spawned_program_is_hidden` 扫源码防回潮。
- **复核**：`docs/ACCEPTANCE.md` §86——旧 core（`C:\p4s6\x-matrix.exe`）4 次读版本采到 4 条可见控制台窗口，新 core 同样 4 次 0 条；`cargo test --lib` 654。
- **状态**：`已修并复核`

---

## I-02 「从剪贴板导入」时左上角弹出浏览器样式的「允许 / 拒绝」通知

- **报告**：2026-11-28，用户实测（第二条问题）。
- **现象**：在导入对话框点「从剪贴板」，窗口左上角出现一个 Chromium 风格的权限气泡（允许 / 拒绝），像网页在申请读剪贴板；用户因此问「我们不是桌面程序吗，怎么是浏览器 HTML」。
- **复现**：`src/components/ImportDialog.vue:62` 的 `navigator.clipboard.readText()`，每次调用都会触发 WebView2 的剪贴板读权限询问（用户选「允许」后仍可能只对本次生效）。
- **根因**：Tauri 用系统自带的 **WebView2（Edge Chromium）** 渲染界面，前端就是网页；凡走浏览器 Web API 的权限（剪贴板读、通知、地理位置等），Chromium 会按网页那套流程弹权限气泡，这是 WebView2 的默认行为，不是应用自己画的界面。
  应用其实已经装了原生通道：`tauri-plugin-clipboard-manager`（`src-tauri/Cargo.toml:23`、`src-tauri/src/lib.rs:79` 注册、`package.json:23` 有 JS 包），但 UI 里读剪贴板还在用浏览器 API。
- **影响**：每次都多一步点击，且「允许/拒绝」会让人怀疑这是个网页壳；拒绝后导入直接失败（虽然代码有回退提示，要手动粘贴）。
- **修法**：`ImportDialog.vue` 改用 `@tauri-apps/plugin-clipboard-manager` 的 `readText()`；同一原因，`QrDialog.vue:59`、`AboutView.vue:128`、`LogsView.vue:121` 的 `navigator.clipboard.writeText()` 也一并换成插件的 `writeText()`（写通常不弹，但换掉可以统一行为）。若仍希望压掉所有 WebView2 权限气泡，可在窗口构建时加 `with_permission_handler` 显式拒绝（本应用没有需要浏览器权限的功能）。
- **修法（已做，2026-11-30）**：新增 `src/services/clipboard.ts`（`readClipboardText` / `writeClipboardText` / `clipboardFailureText`，转发 `@tauri-apps/plugin-clipboard-manager`），5 处调用全部换掉：`ImportDialog.vue:64`（读）、`QrDialog.vue:61`、`AboutView.vue:129`、`LogsView.vue:122`、`NodesView.vue:284`（写）；`capabilities/default.json` 只加 `clipboard-manager:allow-read-text` / `allow-write-text`；失败时把插件原话显示出来（`QrDialog` 的布尔 `copyFailed` 改成带原因的 `copyError`）。
- **复核（`docs/ACCEPTANCE.md` §89 判据 4/5）**：cloudpc-test 上把 141 字符的 vless 链接放进剪贴板，点「导入 → 从剪贴板」，文本框里出现原文；同时枚举桌面窗口，`permission-like windows: none`（只有 `cmd` / `ego` / `explorer` / `TextInputHost` / `x-matrix`）。
- **状态**：`已修并复核`

---

## I-03 换回首页时再闪两次黑窗（与 I-01 同因，独立记录以便复核）

- **报告**：2026-11-28，用户实测。
- **现象**：从侧栏点其它页面、再点回「首页」，屏幕再闪两次黑窗。
- **根因**：同 I-01——首页每次挂载都调 `engineVersion()` 两个内核各一次，每次 `Command::output()` 都新开一个控制台。**不是启动特有**。
- **影响**：只要在首页与其它页之间来回切，就按「2 × 次数」闪。
- **修法**：① 两处 `Command::new` 加 `CREATE_NO_WINDOW`（同 I-01）；② 把内核版本缓存进 `src/stores/engine.ts`，同一次运行内不重复探测（版本不会中途变），首页只读缓存。
- **修法（已做，2026-11-29）**：① 同 I-01，全部改走 `sysproc::hidden`；② 版本缓存做在 core 的 `EngineRuntime` 里（`engine/runtime.rs:1033` 的 `version()` → `version_with`，键 = 内核种类 + 路径 + 文件长度 + mtime，`:416` 的 `version_cache`），所以 Tauri 版首页与 Avalonia 壳都吃同一份缓存——留在前端 store 里的第二份缓存反而会与 core 不一致，不做。
- **复核**：`docs/ACCEPTANCE.md` §86——新 core `xray` 第二次 43 ms（首次 832 ms）、`sing-box` 第二次 130 ms（首次 814 ms），文件长度/mtime 变才重探（单测 `a_second_version_call_does_not_spawn_again`、`a_cache_key_changes_when_the_file_changes`）。
- **状态**：`已修并复核`

---

## 待登记

（用户后续实测发现的问题按 I-03、I-04 … 继续往下写。）

## I-04 ~~Avalonia 壳里的按钮不响应 UI Automation 的 Invoke~~（2026-11-30 撤回：只在按钮 disabled 时抛异常）

- **现象**：`InvokePattern.Invoke()` 抛 `使用"0"个参数调用"Invoke"时发生异常`；`LegacyIAccessiblePattern.DoDefaultAction()` 不报错但什么也不做。按钮只能靠鼠标坐标点。
- **影响**：读屏软件与自动化点不动「启动内核 / 停止内核 / 刷新」；鼠标正常。P0 验收脚本因此必须先点一次页面再点按钮（见 §66 坑 5）。
- **出处**：`desktop/XMatrix.Desktop`（Avalonia 11.3.23），2026-11-28 在 cloudpc-test 上实测。
- **撤回（2026-11-30，§91）**：不是产品缺陷。`probe5.ps1` 实测：enabled 的 `nav-routing`/`nav-nodes` 调 `InvokePattern.Invoke()` 返回 ok **且页面真的切换**（首页文本 → `路由 / 分流规则 / 0 条规则`）；只有 `IsEnabled=false` 的按钮 Invoke 才抛 `System.Exception`。之前记的异常全部发生在「页面刚切过去、按钮还没可用」或「首点只把窗口拉到前台」的时序里，是驱动把自己的时序错误记成了产品缺陷。
- **状态**：`撤回（Avalonia 的 Button peer 实现了 IInvokeProvider；驱动规则改为调用前先读 IsEnabled，false 就等或改鼠标点）`

## I-05 ~~小屏（844×795 的注入桌面）上窗口右沿压出屏幕~~（2026-11-30 已修并复核）

- **现象**：`SettlePlacement()` 已按实测矩形收缩（`827×757`，左沿 10），右沿仍到 837–850；`801` 以右的内容被屏幕切掉。
- **影响**：人手在屏幕最右可能看不到「启动内核」；UIA 与鼠标自动化仍能点中（判据 8 的证据来自这里）。
- **原因**：Avalonia 的 `Screen.WorkingArea`（1920×1140 @1.5）、`GetSystemMetrics`（1280×800）、截图实际（844×795）三套数字不一致，收缩量按哪一套算都会差几像素到十几像素。
- **修法（已做，2026-11-29～30）**：`desktop/XMatrix.Desktop/MainWindow.axaml.cs:288` 新增 `MeasureDipFactor(handle)`（`GetWindowRect` 宽 ÷ `Bounds.Width`，落在 0.5–4 之间才采信，否则退回 `hostScale()`），`SettlePlacement()` 用小屏分支折 DIP 后不再提前 `return`，继续走「按实测矩形回算收缩」的三轮校正；同时首页/节点页的定宽卡片改用 `WrapPanel`（§74），窗口最小尺寸降到 `620×480`（§71）。
- **复核**：§74 实测 `1255×1080 @5,26`（屏 `1266×1192`），§87 实测 `1325×900 @5,139`（屏 `1336×1228`），右沿都在屏内。
- **状态**：`已修并复核（2026-11-30，§74/§87/§91 末尾）`

## I-06 ~~窄窗口下列表页（订阅 / 配置）横向溢出~~（2026-11-30 撤回：截图伪影，同 I-07）

- **现象**：cloudpc-test 上窗口 837×720 物理像素（150% 缩放，≈520 DIP）时，首页正常；订阅页的 notice 条、卡片里的错误整句、配置页的「删除配置」确认框都画到窗口右沿之外，文字被切、确认按钮点不到。
- **判据**：`p2b-b5-ui-03-subs-created.png`、`p2b-b5-ui-08-delete-current.png`（`docs/ACCEPTANCE.md` §72 判据 7 因此只验到 core 的 400 原话）。
- **原因（待查实）**：带 `ListBox` 的两页整页被按比视口更宽的宽度测量，`Border.notice` 与卡片一起溢出；首页（`WrapPanel`，无 `ListBox`）不复现。
- **撤回（2026-11-30，§87）**：与 I-07 同一原因——`837×720` 是 **DIP**（1255×1080 px ÷ 1.5），当时截图进程不 DPI-aware，只截到左上 558×480 DIP 的一块，于是 notice 右段/错误整句/居中确认框的右半「跑出」边缘。静态布局也不可能溢出：侧栏固定 208 DIP、内容区 `Margin="26,0,26,16"`，两个 `ListBox` 都 `HorizontalScrollBarVisibility="Disabled"`（行宽 = 视口宽），notice/摘要/空态全 `TextWrapping="Wrap"`，弹层只有 `MaxWidth`。**没有为 I-06 改任何布局代码**，`MeasureDipFactor()` 留作防御。
- **原状态**：未修。P2 响应式那一轮处理：先量出 `ListBox` 的实际测量宽度，再决定是限制 `ItemsPresenter` 的可用宽度还是给页面根加 `ClipToBounds` + 让文本按视口换行。修完要重跑 §72 判据 7 的 UI 那一步。

## I-07 ~~列表页在 837 px 窗口下右沿仍被裁~~（2026-11-29 撤回：不是产品缺陷）

- **现象**：cloudpc-test 上窗口 837×720（屏幕 844×795）时，规则集页的 notice 条、「还没有订阅」空态文字、卡片右圆角都被窗口右沿切掉；订阅/配置页同样。
- **判据**：`del/p2c-c3-s1-created.png`、`del/p2c-c3-n5-subs.png`（`docs/ACCEPTANCE.md` §73 判据 13 记「UIA 报越界 0 个」但截图可见裁剪）。
- **为什么 UIA 骗人**：`BoundingRectangle` 在被子元素裁剪的控件上返回裁剪后的矩形，所以「没有元素越界」不能证明「没有被裁」。
- **状态**：未修。已知首页/节点页已由 `Converters/ClampWidthConverter.cs` 修好；剩下四页要查的是「内容区实际可用宽度」与「页面根 Grid 的测量宽度」为什么不一致（窗口按 562 DIP 布局、内容却按更宽排版）。修完要重跑 §72 判据 7 与 §73 判据 13。

**撤回（2026-11-29，§74）**：窗口一直是 1255×1080 px（屏 1266×1192），完整在屏内；「被裁」是我自己的 PowerShell 截图进程不 DPI-aware，按虚拟化坐标（837×720）去截物理窗口，只截到左上角。改 `SetProcessDPIAware()` 后同一画面右沿与外边距都在。`MainWindow.axaml.cs` 的 `MeasureDipFactor()` 保留作防御（不再信 Avalonia 报的 `Scaling`）。教训已写进 §74 坑 1：所有截图/UIA 脚本第一行必须 `SetProcessDPIAware()`。

## I-08 违纪：子代理在本机运行 X-Matrix（core / 壳 / 内核）— 2026-11-29

**现象**：用户在开发机上两次看到 X-Matrix 窗口被打开；进程表里还有每 2 秒拉起一个 `xray.exe` 的循环 PowerShell（PID 5364 起于 11-23、14820、46428），共十余个 `xray.exe`/`sing-box.exe` 实例。

**原因**：我（Lead）在 `docs/REWRITE-P2-TASK.md`、`REWRITE-P2B/C/D/E-TASK.md` 的自检要求里写了「壳用 `dotnet run`」联调，把「本机编译」当成「本机联调」；且没有禁止子代理起内核。子代理照任务书做，还自己起了 `xray.exe` 验证启停。**责任在派单人，不在子代理。**

**处置**：杀掉 core、桌面壳、三个循环 PowerShell 及其子进程；系统代理未被改写（注册表无 `ProxyEnable` 值）；残留两个 02:49 起的 `xray.exe`(43604)/`sing-box.exe`(20756) 因权限拒绝未删。`AGENTS.md` §2 铁律 1 已升级：本机也不许运行任何 X-Matrix 可执行文件，本机只编译。

**今后**：任务书第一条 = 禁止在本机运行 X-Matrix 任何可执行文件；每轮验收前 `tasklist` 自查；所有窗口操作只在 cloudpc-test（`schtasks /it` 交互会话）。

## I-09 关于页引用的是 GitHub 上 v0.1.0 的旧 Release 正文（写着 TUN/PAC/内核更新「没做」）— 2026-11-29

**现象**：关于页「检查更新」后展示的 `notes` 仍是「明确没做的：TUN 模式、PAC 脚本、在线更新内核」，与 §64 已经修好的能力表自相矛盾。

**根因**：`notes` 不是本地文案，是 `src-tauri/src/update.rs:84` 把 GitHub Release 的 `body` 原样透出的；那段文字写于 P0 之前，挂在仓库 v0.1.0 的发布页上。代码没有错。

**已做**：壳把标题改成「GitHub 上这个版本的发布说明原文（写于当时，可能已过时；能力以下面的能力表为准）」，不再让人以为那是产品现状。

**待做（发下一版时）**：把 GitHub 上 v0.1.0 的 Release 正文改掉，或在发版脚本里用新正文覆盖；发布说明是发行物的一部分，不能只改代码。

**已做（2026-11-30）**：仓库里新增 `docs/RELEASE-NOTES.md`（82 行）：能力表逐项带 `docs/ACCEPTANCE.md` 章节号、明确没做清单（应用自更新 / 代码签名 / macOS-Linux / merge 不是 JS / TUN 只 sing-box / PAC 只域名层 / 无 kill switch）、安装三步与 SmartScreen 说明、已知问题抄 `docs/ISSUES.md`。GitHub 上那段历史正文仍待发版时替换。

**状态**：`部分修（说明书写好，Release 正文待发版）`

## I-10 壳不会自己拉起 core，开机自启只会起一个空壳

- **现象**：只启动 `XMatrix.Desktop.exe`（不预先跑 `x-matrix.exe --serve`）时，首页与各页显示「core 未运行 — 先启动 x-matrix.exe --serve」。开机自启写进 `HKCU\...\Run` 的是壳的路径，所以登录后用户得到一个「连不上 core」的窗口。
- **原因**：P0/P1 的验收脚本都是先手动起 core 再起壳（`run-p2e.bat` 的 `start "" x-matrix.exe --serve`），壳这边从来没有「core 不在就自己拉一个」的逻辑。
- **处置**：P3 切片 2 第一件事——壳启动时若 `core.endpoint` 缺失或 pid 不活，就用 `CREATE_NO_WINDOW` 起同目录（或 `engines` 同级）的 `x-matrix.exe --serve`，等到 endpoint 出现再联调；壳退出时若不是「复用了已有 core」就把它关掉。已有 core 在跑就复用，不重复起。
- **同时要解决**：core 的 `autostart.rs` 与壳的 `AutostartService` 都往同一个 `X-Matrix` 值写自己（`src-tauri/src/services/settings.rs:150` vs `desktop/XMatrix.Desktop/Services/AutostartService.cs:29`），现在靠壳后写压过 core。P4 收口只留一处。
- **状态（起 core 部分）**：**已修（2026-11-29，§77）**。壳现在 `Program.cs:48` 在建 UI 之前 `CoreProcess.EnsureRunningAsync`，复用/自己起/退出关停三种情形都有真机证据（`shells/cores` 计数 + `shell.log` + `core.out.log`）。
- **自启值部分（2026-11-30 处理到一半）**：壳改用自己的 `X-Matrix Desktop`（`desktop/XMatrix.Desktop/Services/AutostartService.cs:29`，`ReadEnabled()` 只读自己的值；`MainWindow.axaml.cs` 三处状态改用它），core 保持 `X-Matrix`。
- **复核（§89 判据 10，**没过**）**：cloudpc-test 上预置哨兵 `X-Matrix = C:\t2\sentinel-other-app.exe`；壳把「开机自启」拨 On 再保存后，`X-Matrix Desktop` 正确等于壳路径，但 `X-Matrix` 被 core 改写成 `"C:\t2\x-matrix.exe"`（core 自己）；再拨 Off 保存，`X-Matrix` 被**整个删掉**。也就是说壳的一次保存仍然通过 `auto_start` 字段指挥 core 改/删别人的值。
- **下一步（J4）**：core 的 `save_settings` 只在 `auto_start` **相对已存值真的变化**时才动注册表；壳的自启开关不再写 `auto_start` 字段（它只写 `X-Matrix Desktop`）。两条都做才算收口。
- **修法（已做，2026-11-30）**：`src-tauri/src/autostart.rs:74` 新增 `autostart_change(previous, next) -> Option<bool>`（相等返回 `None`），`src-tauri/src/services/settings.rs:146` 只在 `Some(next)` 时调用 `WindowsAutoStart.set`；同文件新增 `points_at(command, exe)`，`apply` 的关闭分支改成「值里写的是 `x-matrix.exe` 才删，别人的值原样留着」；壳的 `SettingsView` 不再回填/回传 `auto_start`，payload 保留 core 自己的值。
- **复核（§90）**：cloudpc-test 预置哨兵 `X-Matrix = C:\t2\sentinel-other-app.exe`，壳拨 On 保存后 `X-Matrix Desktop` 写入、哨兵原样；拨 Off 保存后 `X-Matrix Desktop` 删除、哨兵仍原样；`store.json` 的 `auto_start` 三次读取都是 `False`（壳不再改）。`del/t2-c3.txt`。
- **状态**：`已修并复核（2026-11-30，§90）`

## I-11 字典里两个不同的导航项在繁体下同名（已修 2026-11-29，§79）

- 现象：切到繁體中文后侧栏出现两个「設定」（配置档 / 设置），点哪个全靠猜。简体（配置 / 设置）与英文（Profiles / Settings）都正常。
- 原因：`scripts/i18n-pairs.json` 里 `nav.profiles` 与 `nav.settings` 的 `tw` 列都写成「設定」；Tauri 版同样受影响（同一份字典）。
- 处置：`nav.profiles.tw` 改「設定檔」；`python scripts/gen_i18n.py` + `python desktop/tools/gen_i18n.py` 重生成；`npm run check` 全绿；真机复查 `設定檔@77,436` / `設定@77,828` 分开。

## I-12 同一个 AutomationId 在列表卡片上会被 UIA 折叠成一个（部分已修 2026-11-29，§83）

- **现象**：节点页有三张卡片，每张都有「链接」「二维码」「编辑」按钮；UIA 树里 `node-link` / `node-qr` / `node-edit` 各只出现 **1** 个元素（`AllId "node-qr"` → 1），自动化只能操作第一张卡。视觉与鼠标操作都正常，读屏与自动化点不到第 2、3 张。
- **原因**：`ItemsControl` 里每张卡用同一个常量 `AutomationProperties.AutomationId`，Avalonia 把它们当成同一可访问对象处理（不是我们的驱动 bug，换 UIA 客户端也一样）。
- **处置**：`desktop/XMatrix.Desktop/Models/NodeItem.cs` 加 `LinkAutomationId => $"node-link-{Id}"`、`QrAutomationId => $"node-qr-{Id}"`，`NodesView.axaml` 两个按钮改绑定；真机 `node-qr-ss-s4tls-0`、`node-link-vless-18ea2e7eabfffa7c-0` 都能点到（§83）。
- **全部修完（2026-11-30，§87）**：`node-{select,speed,real,offline,start,move-up,move-down,edit,tag,delete,link,qr}-<id>`、`sub-{edit,toggle,refresh,delete}-<id>`、`rule-{toggle,move-up,move-down,edit,delete}-<id>`、`ruleset-{toggle,refresh,edit-body,rename,delete}-<id>`、`group-select-<groupId>-<memberId>` 与 `group-{delay,toggle,edit,delete}-<id>`、`profile-{merge,use,rename,delete}-<id>` 全部按行主键生成（模型侧算，XAML 只绑定；`ItemsControl` 里常量 id 会被折叠成同一个元素）。
- **复核（§87）**：节点 3 行 → 三类 id 各 3 个；两行勾选 `try1 -> On` ×2、`删除勾选（2）`、`已删除 2 个节点。`；订阅 4、路由 5、规则集 5、策略组 5、配置 4 个行内 id 均带主键。
- **顺带新增**：订阅行的「启用/停用」按钮（`sub-toggle-<id>`），走整行 `upsert_subscription`。
- **状态**：`已修并复核`

## I-13 勾选框的 UIA 矩形比真实方框高约 45 px（已修并复核 2026-11-30，§87）

- **现象**：`node-select-0` / `node-select-1` 的 UIA 矩形中心比画面上的方框高约 45 px；驱动连点两次只勾上一个，批量删除变成「删 1 个」（提示如实写「已删除 1 个节点。」）。
- **原因**：勾选框在卡片顶部，Avalonia 报的可访问矩形把整行标题算进去了；页面刚重排时偏差更大。
- **影响**：只影响自动化与读屏定位，鼠标点选正常（真机手点两个都勾得上）。
- **修法**：Avalonia 11.3 的 `ControlAutomationPeer.GetBoundingRectangleCore()` 返回控件**自身** Bounds，所以把 `CheckBox` 的 `Width=20 Height=32 MinHeight=0 Padding=0` 钉死（Fluent 模板的 20×20 方框在 32 高的行里竖直居中），控件矩形就等于方框那一块；不采用「外套 Border」是因为普通控件是 `NoneAutomationPeer`，UIA 的 Control/Content 视图可能枚举不到它。
- **复核（§87）**：真机 UIA 报 `node-select-*` 矩形 `25×40`（125% 缩放），三张卡各点一次即 `On`（`setselect … try1 -> On` ×2 + `checked: 2` + `已删除 2 个节点。`）。
- **状态**：`已修并复核`

## I-14 ~~批量删除完成后，状态栏仍停在「正在删除 N 个节点…」~~（已修并复核 2026-11-30，§88）

- **现象**：节点页勾两行 → 「删除勾选（2）」→ 确认后，列表与提示都对（「已删除 2 个节点。」、只剩 1 张卡），但底部状态栏仍写着「正在删除 2 个节点…」。
- **判据**：截图 `del/j2-a8-j2-nodes.png`（`docs/ACCEPTANCE.md` §87 判据 8）。
- **影响**：只影响观感与「刚才到底做完了没」的判断，数据是对的。
- **原因（已查实）**：`DeleteNodesAsync` 把「正在删除 N 个节点…」写进 `StatusText`，成功分支只调 `SyncNodeStatusAsync()`——那个函数读 `/status` 并重画节点，**不重画底栏**，于是进行时文案留在屏幕上。`SaveNodeAsync`（`正在保存「…」…`）走同一条路，同一个病。
- **修法**：`SyncNodeStatusAsync()` 末尾补 `ApplyStatusText()`（一处收口，删除与保存同时修好）；`StatusText` 加 `AutomationProperties.AutomationId="status-line"` 作自动化入口（本版 Avalonia 枚举不到，见 §88 坑 1）。
- **复核（§88）**：真机 `j2-accept.sh i15 j2`，勾两行 → `删除勾选（2）` → `已删除 2 个节点。` → `s5 status after delete: 内核：未运行 · 系统代理：已关闭`；收尾 `HKCU ProxyEnable=0x0`。
- **状态**：`已修并复核`

## I-15 测试机上 1024 端口被 Windows 的 `services.exe` 占着（2026-11-30，§95）

- **现象**：把默认 API 端口改成 1024 后，产品起内核被自己的端口预检拒掉，报「API 端口 1024 已被占用…」。
- **原因**：`Get-NetTCPConnection -State Listen -LocalPort 1024` 的 `OwningProcess=736`，进程名 `services` —— Windows 自己持有，不是别的代理客户端。
- **处置**：用户确认后 API 端口默认回到 9090；混合 2077、SOCKS 7777 保持不变（§95）。
- **今后**：真机脚本不要假设 1024 可用；测「端口被占用」分支时本来就该用这种真实占用，别自己造。

### I-16 日志页清空提示跨页签残留（已修）

- 现象：清空 xray 日志后切到 sing-box 页签，顶部仍挂着「已清空 xray 日志。」。
- 原因：`LogsView.SetKind` 只切数据源，没清 `NoticeBar`。
- 修法：切页签时先 `NoticeBar.IsVisible = false;`（`desktop/XMatrix.Desktop/Views/LogsView.axaml.cs`），
  复测 §97 `s10b notice cleared on switch: True`。

### I-17 sing-box 分端口 SOCKS 入站带 udp 字段，整份配置被拒（已修）

- 现象：默认分端口（socks 7777）下 `engine_start` 返回 500，`logs\sing-box.log` 写
  `FATAL decode config: inbounds[0].udp: json: unknown field "udp"`。
- 原因：`src-tauri/src/engine/singbox.rs` 的 socks 入站抄了 Xray 的 `"udp": true`（Xray 的
  mixed 入站接受该字段，sing-box 的 socks 不接受且不忽略未知键）。
- 修法：删掉该字段并把钉住它的单测改成 `assert!(inbounds[0].get("udp").is_none())`；
  `cargo test --lib` 669 passed，§97 上 sing-box 能起来并报 `/connections`。

### I-18 切片 12 的一项真机验证缺席（托盘菜单；§101 部分复核）

- 现象：`cloud-pc-test` 在托盘验证途中从 tailnet 掉线（`tailscale status` → `offline, last seen
  27m ago`），导致 ① 诊断包内容清单与 `grep -ri "password|uuid|pbk"` 零命中，② 托盘「节点」子菜单
  是否真的列出节点、点击是否切换内核，这两条没有真机证据。
- 现有证据：代码 + 桌面单测（`DiagnosticsPackageTests` 16 例含 zip 往返、`TrayNodeMenuTests` 13 例）
  + 真机上「诊断包按钮可点、包落地 3020 字节、成功提示出现」。见 §98 判据 7/8/9。
- 补验清单（机器回来后照做）：`s12-accept.sh` 一次干净跑 → 拉回 `C:\t9\diag.zip` 做
  `unzip -l` 与 `grep -ri` → 点托盘图标枚举 `MenuItem`，点 `S12-B` 后读 `/status.node_id` 与 PID。
- **2026-12-01 复核（§101）**：机器回来后托盘只证到「图标在溢出岛里可见」；Win11 的
  `NotifyIconOverflowWindow` 是 XAML island，`FindAll` 返回 0 个子元素，图标无 `Name`/`AutomationId`，
  左键与右键点四象限都不弹菜单。**托盘菜单与「用托盘换节点」仍未验**，不写成通过。

### I-19 切片 13 的真机语言切换未验（2026-12-01 已复核，§101 判据 1–4）

- 现象：`cloud-pc-test` 自 2026-11-30 19:47 起从 tailnet 掉线，切片 13 的「切 English / 繁體后
  首页、节点、路由、设置、关于五页正文与托盘菜单真的变」无法在真机上验；只有单测里的 Avalonia
  视图证据（`PageLanguageTests`）。
- 已知取舍（不是缺陷，但要记）：切语言会 `RepaintPages → LoadDocument`，设置页未保存的编辑会被覆盖；
  托盘 `Relocalize()` 没在真实 `TrayIcon` 上跑过；繁中 185/1757 与简中逐字相同（无母语校对）。
- 补验清单（机器回来后与 I-18 合并一次跑）：`s12-accept.sh` 同款启动 → 切 English 截图五页 →
  切繁體截图五页 → 展开托盘菜单截图 → 重启确认语言保持 → 查 `HKCU ProxyEnable=0x0`。
- **2026-12-01 复核（§101）**：`s12x-accept.sh x2` 真机切 English / 繁體 / 简体，首页正文分别变成
  `Overview / Everything at a glance / Current node`、`總覽 / 運行狀態總覽 / 目前節點`、`首页 / 运行状态总览`，
  `shell-ui.json` 三步后为 `{"dark":false,"language":"zh"}`。**已通过**；仍留的取舍：托盘 `Relocalize()`
  未在真实 `TrayIcon` 上跑过、繁中 185/1757 条与简中逐字相同（无母语校对）。

### I-20 安装包的真机安装/卸载闭环未验（2026-12-01 已复核，§101 判据 7–12）

- 现象：`X-Matrix-0.1.0-setup.exe` 已在开发机编译出来并静态核对（220 payload、core 同哈希、无内核），
  但 **没有在任何机器上真装、真卸载**；`cloud-pc-test` 自 2026-11-30 19:47 离线。
- 需要的证据：装到 `Program Files\X-Matrix`、开始菜单快捷方式可启动、`/S` 静默装、卸载后
  `$INSTDIR` 与 `HKLM\…\Uninstall\X-Matrix` 都不在、`%APPDATA%\com.xmatrix.client` 保留、
  `HKCU ProxyEnable=0`、`taskkill` 日志在 `%TEMP%\X-Matrix-uninstall.log`。
- 补验方式：机器回来后与 I-18/I-19 合并一次跑（同一次会话说里先验 S12 托盘 + S13 语言，
  再装/卸安装包）。
- **2026-12-01 复核（§101）**：`i20-accept.sh` 装到 `C:\Program Files\X-Matrix`（221 文件）、
  开始菜单 `X-Matrix.lnk`、从安装目录启动后 `core.endpoint={"port":3324,"pid":6132}`；
  `start "" /wait "…\Uninstall.exe" /S` 卸载，卸载器日志写 `DeleteRegKey … done` / `Removed …`，
  卸后 `PF_GONE`、`SM_GONE`、HKLM（含 WOW6432Node）无卸载键、`%APPDATA%` 保留、`HKCU ProxyEnable=0x0`。
  **已通过**；坑：`start /wait "C:\…"` 会把路径当窗口标题，必须写 `start "" /wait`。
