# P4 切片 8（S8）任务书：Avalonia 壳自己的全局热键

> 只改 `desktop/**`。**第一条纪律：本机绝不许运行任何产品可执行文件**（`x-matrix.exe`、含 `--serve`、`cargo run`、`XMatrix.Desktop.exe`、`xray.exe`、`sing-box.exe`）。本机只 `dotnet build` / `dotnet publish`。真机由 Lead 在 cloudpc-test 做。

## 问题

`src-tauri/src/hotkeys.rs` 的热键只在 **Tauri 版**里有效：它自己起一个 `GetMessageW` 线程注册四条 `RegisterHotKey`。Avalonia 壳既不注册，也不调 `hotkeys::apply`，所以设置页那四个热键框是**假开关**——改了存进 `store.json`，按下去什么都没有。这正是 `D:/tmp/shots/P4-GAP.md` 记的「热键双重假开关」。

Avalonia 壳有消息循环、有窗口句柄，所以这一片让**壳自己**注册：

## 要做的事

### 1. `Services/Hotkeys.cs`

- 解析组合键，语法与 core 的 `src-tauri/src/hotkeys.rs` 一致（先读那个文件确认）：修饰键 `Ctrl`/`Alt`/`Shift`/`Win`（大小写不敏感、`+` 连接），主键 `A–Z`、`0–9`、`F1–F24`、`Space`/`Enter`/`Tab`/`Esc`/`Up`/`Down`/`Left`/`Right`。解析失败返回具体原因（中文，与 core 的文案风格一致，可参考 `§77` 里那句「看不懂「Nope」这个按键；可以是 A–Z、0–9、F1–F24，或 Space/Enter/Tab/Esc/方向键」）。
- 用 Win32 `RegisterHotKey(hwnd, id, modifiers, vk)` 注册到**主窗口句柄**，id 与 Tauri 对齐：`Toggle = 1`、`Window = 2`、`Mode = 3`、`TestAll = 4`。
- 空字符串 = 不注册。
- 注销：窗口关闭前 `UnregisterHotKey` 全部；重新保存设置时先全部注销再按新值注册。
- 注册失败必须**如实**报原因：`RegisterHotKey` 返回 false 时读 `Marshal.GetLastWin32Error()`，1409 = 被别的程序占用（写「这条组合键已被另一个程序占用」），其它错误写错误码。**不许**把失败当成成功。
- 写 `shell.log`：注册成功/失败各一行（带上 `Ctrl+Shift+M` 这种可读写法）。

### 2. 消息钩子

- 用 Avalonia 的 `Win32Properties.AddWndProcHook(handle, hook)`（Avalonia 11.3 可用）拦 `WM_HOTKEY = 0x0312`：`wParam` 是上面的 id，按 id 分发。
- 拿不到钩子或拿不到句柄时，必须在设置页把四条都标成「未注册（原因）」——不许静默。

### 3. 四个动作（与 Tauri 版语义一致）

1. **Toggle（启动/停止内核）**：`/status.running` 为真 → `POST /engine/engine_stop`；为假 → 用「内核正在跑的节点，否则节点页选中的，否则 `last_node_id`」+ 上次的内核 `POST /engine/engine_start`（与 `MainWindow.ApplySavedSettingsAsync` 的节点优先级一致，先读那段代码）。
2. **Window（显示/隐藏窗口）**：可见 → 隐藏（`Window.Hide()`，不要退出）；不可见 → `Show()` + `Activate()` + 若最小化则恢复。托盘图标的行为保持不变。
3. **Mode（切代理模式）**：`rule → global → direct → rule` 循环一次；改完**先保存**（`POST /settings/save_settings`，整份回写，`mode` 用新值）再 `POST /engine/engine_apply`（内核在跑时才重启，没跑就只落盘）。失败要写 `shell.log` 并在底栏显示 core 原话。
4. **TestAll（测全部节点）**：等价于节点页「全部测速」按钮（`POST /node/test_nodes_latency`，`{"ids":[]}` 表示全部，先读 `NodesView` 里按钮的实现，照抄它的请求与刷新）。

### 4. 设置页

- 四个热键框（`AutomationId` 已是 `hotkey-toggle`/`hotkey-window`/`hotkey-mode`/`hotkey-test-all`）旁边已有的 `hotkey-*-hint`：保存后显示「已注册」或真实失败原因；页面顶部若任一条没注册上，要有可见的提示（不要只在 `shell.log` 里）。
- 保存后立即按新组合键重注册，不需要重启应用。

### 5. 测试

- 解析函数（`Ctrl+Shift+M`、`ctrl+shift+m`、`F12`、`Alt+Space`、`NoSuch+Key`、空串）与「哪个 id 对应哪个动作」是可纯函数化的，**写单测**（放进 `desktop/**` 现有的测试方式；如果壳工程还没有测试项目，就新建一个 xunit 项目并让它进 `dotnet build`，在报告里写清楚命令）。

## 判据（Lead 在 cloudpc-test 核）

1. `dotnet build desktop/XMatrix.Desktop -c Release` 0 警告 0 错误；`dotnet publish -r win-x64 --self-contained` 成功。
2. 真机：`PostMessage(hwnd, 0x0312, 1, 0)`（模拟 WM_HOTKEY，不依赖真实键盘）→ 内核起来（`/status.running=true`、出现 `xray.exe`）；再发一次 → 停止。
3. 真机：`PostMessage(..., 2, 0)` → 窗口不可见（`IsWindowVisible=false`）但进程还在；再发一次 → 可见且前台。
4. 真机：`PostMessage(..., 3, 0)` → `store.json` 的 `mode` 从 `rule` 变 `global`；内核在跑时 PID 变化（重启生效）。
5. 真机：`PostMessage(..., 4, 0)` → `/node/list_nodes` 里出现新的 `latency_ms`（或界面出现「测速中」再变数字）。
6. 真机：保存一个非法组合键（如 `Nope`）→ 设置页那一条显示解析失败原话，其余三条仍注册；`shell.log` 有对应行。
7. 真机：把一个组合键设成别的程序已占用的（可选，若难造场景就跳过并在报告里说明）。

## 边界

- 只改 `desktop/**`；不动 `src-tauri/**`、`docs/**`（本任务书除外）、`scripts/**`。
- 不加 NuGet 包（Win32 用 `DllImport` 手写；Avalonia 的 `Win32Properties` 已在引用里）。
- 不 git commit。
- 报告 `D:/tmp/shots/S8-REPORT.md`：改的文件与行号、解析规则表、四条动作各自调了哪些 core 路由、注册失败的判定方式、`dotnet build`/`publish`/单测原始输出、以及**做不到或只能近似**的地方（例如「Avalonia 的 WndProc 钩子在某些版本上拿不到句柄」如果发生，如实写）。