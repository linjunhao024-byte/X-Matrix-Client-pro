# P3-REPORT · 切片 1：托盘 + 单实例 + 启动/关闭行为

日期：2026-11-29 · 范围：`desktop/**`（未动 `src-tauri/**`、未动四份 Lead 文档、未加任何 NuGet 包、未改 core 路由）

---

## 0. 结论速览

| 项 | 结果 |
|---|---|
| `dotnet build desktop/XMatrix.Desktop -c Release` | **0 警告 0 错误** |
| `dotnet publish ... -r win-x64 --self-contained true` | 成功，**219 个文件 / 102 MB**，`XMatrix.Desktop.exe` 162,816 字节 |
| 本产品进程 | **0**（`XMatrix.Desktop.exe` / `x-matrix.exe` / `sing-box.exe` 都没有）；`xray.exe` 有 11 个，全部属于本机 v2rayN，不是本产品，**没杀**（见 §5.4） |
| 本机执行 | 全程没有 `dotnet run`、没有起任何 exe。只做过 `dotnet build` / `dotnet publish` / 只读查询 |

改动面（`git status --short`）：

```
 M desktop/XMatrix.Desktop/App.axaml.cs
 M desktop/XMatrix.Desktop/MainWindow.axaml.cs
 M desktop/XMatrix.Desktop/Program.cs
 M desktop/XMatrix.Desktop/Views/SettingsView.axaml.cs
?? desktop/XMatrix.Desktop/Services/AutostartService.cs
?? desktop/XMatrix.Desktop/Services/SingleInstance.cs
?? desktop/XMatrix.Desktop/Services/TrayService.cs
?? docs/REWRITE-P3-TASK.md          <- 任务书本身，不是我建的
?? P3-REPORT.md                     <- 本报告
```

`csproj` 未改 → 依赖树与基线完全一致（Avalonia 11.3.23，TrayIcon / NativeMenu 自带）。

---

## 1. 托盘图标 + 四项菜单（验收 3）

### 1.1 图标

`Services/TrayService.cs:118 BuildIcon()`：

- 32×32 `Canvas`，两块 `StreamGeometry`：
  - 圆角方底：`M8,2 H24 A6,6 0 0 1 30,8 V24 A6,6 0 0 1 24,30 H8 A6,6 0 0 1 2,24 V8 A6,6 0 0 1 8,2 Z`；
  - 白色的 X：`M11,11 L21,21 M21,11 L11,21`，`StrokeThickness=3.2`、圆头圆角。
- `Measure` + `Arrange` 后 `RenderTargetBitmap(32×32).Render(canvas)` → `WindowIcon(stream)`，**不落地任何图片文件、不加包**。
- 颜色不写死：`ResolveBrush("Accent")` / `ResolveBrush("AccentContrast")`，走 `TryFindResource` 取 `Resources/Theme.axaml:42/85`（浅 `#5B5BD6` / 深 `#8F8FF8`）与 `:44/88`（`#FFFFFF` / `#10121A`）。主题切换后新图标会在下次创建时生效（托盘只建一次，见 §6）。
- 渲染失败不拖死进程：`catch` → 写 `shell.log`，图标为 `null`（Windows 会给空图标位，菜单仍可用）。

### 1.2 菜单四项与回调（任务书验收 3 的答案）

`TrayService` 只负责"点了哪个"，动作全在 `MainWindow`，与窗口其它行为同处一地：

| 菜单项 | 事件（`TrayService.cs`） | 回调落点 | 实际动作 |
|---|---|---|---|
| 显示主窗口 | `ShowRequested` :51 | `MainWindow.axaml.cs:555 RestoreFromTray()` | `Show()`（若不可见）→ `WindowState=Normal` → `Activate()` → `ShowWindow(SW_RESTORE)` + `SetForegroundWindow` |
| 启动内核 | `StartRequested` :54 | `MainWindow.axaml.cs:1257 StartSelectedAsync()` | 取 `SelectedNode ?? 第一个节点` → `RunBusyAsync("正在启动 …")` → `client.StartAsync(node.Id, kind)` |
| 停止内核 | `StopRequested` :57 | `MainWindow.axaml.cs:1282 StopEngineAsync()` | `RunBusyAsync("正在停止内核…")` → `client.StopAsync()` |
| 退出 | `ExitRequested` :60 | `MainWindow.axaml.cs:642 ExitApplicationAsync()` | `core /shutdown`（还原系统代理）→ 停心跳 → 销毁托盘 → 关窗 → `desktop.Shutdown()` |

菜单结构：`显示主窗口 | 分隔线 | 启动内核 | 停止内核 | 分隔线 | 退出`（`NativeMenuItemSeparator`，`TrayService.cs:64-69`）。

**双击托盘图标 = 显示主窗口**：Avalonia 11.3 的 `TrayIcon` **只有 `Clicked`，没有 `DoubleClicked`**（Win32 侧实现只处理 `WM_LBUTTONUP` / `WM_RBUTTONUP`，见 `Avalonia.Win32/TrayIconImpl.cs`），所以实现是"**单击就恢复窗口**"（`TrayService.cs:82`）。双击在 Windows 上产生两次 `WM_LBUTTONUP` → 两次 `Clicked` → `RestoreFromTray` 幂等执行两次，效果就是"双击把窗口叫出来"。这是 API 允许的最接近语义，§6 里也列出。

### 1.3 菜单项的启用/禁用跟着 `/status`（任务书验收 3 的答案）

`TrayService.UpdateStatus(bool? running)`（`TrayService.cs:94`）：

| `/status` 的 `running` | 启动内核 | 停止内核 | ToolTip |
|---|---|---|---|
| `true` | 禁用 | 启用 | 启动项显示"内核已在运行" |
| `false` | 启用 | 禁用 | 停止项显示"内核未在运行" |
| `null`（core 不可达） | 禁用 | 禁用 | 两项都显示"core 未连接，读不到运行状态" |

状态从三条路进来，都是**core 的应答**，不是点击意图：

1. `RenderConnected()`（`MainWindow.axaml.cs:971`）—— 每次刷新 `/status` 成功都同步一次；
2. `ShowCoreDown()`（`:1005`）—— core 不可达 → `null`，两个都禁掉，不给会失败的动作；
3. `RefreshTrayStatusAsync()`（`:688`）—— 菜单即将打开时（`NativeMenu.Opening` → `TrayService.cs:70`）**再读一次 `/status`**；外加**窗口隐藏/最小化时每 5 秒的轮询**（`StartTrayHeartbeat`，`:491`；轮询只在 `!IsVisible || Minimized` 时真正发请求，`:501`）。

为什么需要第 3 条：core 自己的热键（`hotkeys.rs`，`Ctrl+Shift+X`）能起停内核而**不会通知壳**。只靠第 1、2 条，托盘菜单会长期显示过期状态——这正是"假托盘"。隐藏/最小化时 5 秒一次本地回环 `GET /status`，代价可忽略；`_client` 为空时改为每 30 秒尝试一次完整 `RefreshAsync()`，让"壳在托盘里、core 重启了"也能自己恢复。

---

## 2. 单实例（验收 4）

内核对象（`Services/SingleInstance.cs:31-34`）：

```
Global\XMatrixDesktop.SingleInstance   （Mutex，持有者=第一个实例）
Global\XMatrixDesktop.Wakeup           （EventWaitHandle，AutoReset）
Local\XMatrixDesktop.SingleInstance    （降级用）
Local\XMatrixDesktop.Wakeup            （降级用）
```

流程：

1. `Program.Main`（`Program.cs:18`）`SingleInstance.TryAcquire()`：
   - `new Mutex(initiallyOwned: true, name, out createdNew)` 拿到 `createdNew=true` → 本进程是第一个；
   - `createdNew=false` → 已有实例 → `TryAcquire` 返回 `false`；
2. 第二实例调 `SignalExisting()`（`Program.cs:22` → `SingleInstance.cs:118`）：`EventWaitHandle.OpenExisting("Global\XMatrixDesktop.Wakeup").Set()` 后 **直接 `return`**——**不创建 `App`、不创建窗口、无闪窗**；
3. 第一实例在 `App.OnFrameworkInitializationCompleted` 里 `Program.Instance.Listen(...)`（`App.axaml.cs:50`）：后台线程 `WaitOne(500ms)` 循环，被唤醒后 `Dispatcher.UIThread.Post(...)` → `MainWindow.RestoreFromTray()`；
4. 叫到前台（`MainWindow.axaml.cs:555`）：`Show()` → `ShowInTaskbar=true` → `WindowState=Normal` → `Activate()` → **`ShowWindow(hwnd, SW_RESTORE=9)` + `SetForegroundWindow(hwnd)`**（P/Invoke `:709-715`，句柄取 `TryGetPlatformHandle()`，`:586`）。仅靠 `Activate()` 在别的进程持有前台锁时会被拒——这正是"第二实例叫前台"的典型场景，所以必须走 Win32。

生命周期与降级：

- 互斥体在 STA 主线程获取、在 `Main` 的 `finally` 里 `Dispose()`→`ReleaseMutex()`（`SingleInstance.cs:212`，同线程，合法）；
- `Global\` 被策略/权限拒绝（`UnauthorizedAccessException`）→ 自动退到 `Local\`（同登录会话仍然单实例）；
- 两个命名空间都建不起来 → 用一个唯一名 Mutex 兜底并**照常启动**：宁可丢单实例，也不让产品起不来（这一路径写进 `shell.log`？目前只在创建时静默兜底，见 §6/§7）。

---

## 3. `start_minimized` / `close_to_tray`（验收 5）

### 3.1 `start_minimized` —— 判定点在 `App.axaml.cs`

| 位置 | 内容 |
|---|---|
| **`App.axaml.cs:66`** | `ReadStartMinimized()`：`CoreEndpoint.TryRead()` → `Task.Run(() => client.GetSettingsAsync())` → **最多等 3 秒** → `SettingsDocument.Flag(doc, "start_minimized", false)` |
| **`App.axaml.cs:38`** | `if (startMinimized)` → 只 `MainWindow.Log(...)` + `RefreshWhileHiddenAsync()`，**不 `Show()`**；`else` → `window.Show()` |

失败/超时/没有 endpoint 一律按 `false`（显示窗口）——安全默认，用户总能点 X 收进托盘。

配套的三处关键决定：

- **不设 `desktop.MainWindow`**（只放在私有字段 `_window`，`App.axaml.cs:32`）。原因：`ClassicDesktopStyleApplicationLifetime` 在 `MainWindow` 非空时会自动 `Show()`，静默启动就破了；同时 `ShutdownMode = ShutdownMode.OnExplicitShutdown`（`:27`），托盘才是进程的主人，隐藏窗口不等于退出。
- `App` 用**私有字段强引用**窗口（`_window`，`App.axaml.cs:32`），否则一个从未 `Show()` 的 `Window` 会被 GC 回收，托盘回调指向死对象。
- 从未显示 → `Opened` 事件不触发 → 原有的首次 `RefreshAsync()` 不会跑。所以 `RefreshWhileHiddenAsync()`（`MainWindow.axaml.cs:538`）在隐藏启动时补一次数据（节点列表 + `/status` + 设置），否则托盘"启动内核"没有节点可选。
- 托盘在 `Show()` **之前**建（`App.axaml.cs:36 InitializeShell()`）：静默启动时用户第一眼就该看到托盘，否则连叫回窗口的入口都没有。

### 3.2 `close_to_tray` —— 判定点在 `MainWindow.axaml.cs`

| 位置 | 内容 |
|---|---|
| **`MainWindow.axaml.cs:607`** | `private bool CloseToTray` → 读 `_settingsDocument` 的 `close_to_tray`，**缺省 `true`**（core 默认值） |
| **`MainWindow.axaml.cs:612`** | `protected override void OnClosing(WindowClosingEventArgs e)` |

三条出口：

1. `close_to_tray=true`（且不是制裁过的退出路径）→ **`e.Cancel = true` + `Hide()`**：进程活着、托盘活着、core 活着，`shell.log` 记一行"关闭：close_to_tray=true，窗口隐藏到托盘。"；
2. `close_to_tray=false` → `e.Cancel = true` 后异步 `ExitApplicationAsync()`：先 `POST /shutdown`（core 还原系统代理）→ 停心跳 → `_tray.Dispose()` → `_allowClose = true; Close()` → `desktop.Shutdown()`。**`/shutdown` 失败也照样退出**，原因写 `shell.log`（`MainWindow.axaml.cs:642`，`_exiting` 幂等，双击"退出"只跑一次）；
3. `_allowClose || _exiting` 已置位（来自 2 的收尾）→ `base.OnClosing(e)` 放行。

标题栏 X 的 `OnClose`（`:741`）仍是 `Close()`，所以走的就是 `OnClosing`。**不存在"进程还在但窗口和托盘都没了"的路径**：隐藏只发生在托盘存在时；销毁托盘的唯一地点在 `ExitApplicationAsync`，且紧随其后就是关进程。

---

## 4. `auto_start`（验收 6）

`Services/AutostartService.cs`：

| 项 | 值 |
|---|---|
| **值名** | `X-Matrix`（`:26`） |
| **路径** | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`（`:29`，`Registry.CurrentUser`，非管理员可写，不需要提权） |
| **值类型** | `REG_SZ`（`RegistryValueKind.String`，`:86`） |
| **值格式** | `"<当前 exe 全路径>"` —— **一对双引号、无参数**。例：`"D:\tmp\p3pub\XMatrix.Desktop.exe"`（`CommandLine()`，`:35`；exe 路径来自 `Environment.ProcessPath`，`:41`） |
| **开** | `key.SetValue(ValueName, CommandLine(exe), String)`（`:86`） |
| **关** | `key.DeleteValue(ValueName, throwOnMissingValue: false)`（`:90`） |

写入时机（`MainWindow.axaml.cs:1110-1116`，在 `SaveSettingsAsync` 里）：

1. `JsonObject saved = await client.SaveSettingsAsync(document, null)` —— core 已把 `auto_start` 存进设置；
2. `bool autostartWanted = SettingsDocument.Flag(saved, "auto_start", false)`；
3. `AutostartService.TrySetEnabled(autostartWanted, out error)` 写/删注册表；
4. `AutostartService.ReadValue()` 把**刚写进去的值**读回来做核对。

回读核对（两路，都显示给用户）：

- **core 的口径**：`MainWindow.axaml.cs:1136` `_autostart = await TryReadFlagAsync(() => client.GetAutostartStatusAsync())` → `_settingsView.SetAutostartHint(_autostart)` 决定设置页那行提示；
- **壳自己的口径**：读 `ReadValue()`，和 `core autostart_status` 一起拼进"已保存"提示行（`:1152-1156`）：
  `开机自启 auto_start=True，已写 HKCU\Software\Microsoft\Windows\CurrentVersion\Run\X-Matrix（值 "D:\...\XMatrix.Desktop.exe"），core autostart_status=true。`
  写失败时同一行改成 `写 ... 失败（<原因>）`，同时 `shell.log` 留一条 —— **不静默**。

两处诚实处理（都是"别留假开关"）：

- **路由修正**：任务书写的 `/system/autostart_status` 在 core 里不存在；实际是 `settings/autostart_status`（`src-tauri/src/endpoints.rs:209`）。壳用的是真实路由（`CoreClient.GetAutostartStatusAsync()`，本切片没改 core）。
- **开发启动保护**（`AutostartService.cs:80-84`）：若 `Environment.ProcessPath` 是 `dotnet.exe`（`dotnet run` / `dotnet XMatrix.Desktop.dll`），**拒绝写**并在提示里说明——否则登录时会拉起一个裸 runtime，等于写了个假自启。发布版 `XMatrix.Desktop.exe` 不受影响。

设置页文案同步改了一句（`Views/SettingsView.axaml.cs:95`）：原来写"core 会写注册表"，改成"壳会写 `HKCU\...\Run\X-Matrix`（值是壳自己的 exe 全路径）"，与实现一致。

---

## 5. 每条验收标准怎么自测的（命令 + 输出摘要）

### 5.1 验收 1：Release 构建 0 警告 0 错误

> 本机 PATH 里的 `dotnet` 只有 runtime（无 SDK），必须用全路径 `D:\CODE.config\dotnet\dotnet.exe`。

```bash
/d/CODE.config/dotnet/dotnet.exe build desktop/XMatrix.Desktop/XMatrix.Desktop.csproj -c Release -v q --nologo
```

输出摘要：

```
已成功生成。
    0 个警告
    0 个错误
已用时间 00:00:02.87
```

（第一轮曾出 1 条 `CA1416: EventWaitHandle.OpenExisting 仅支持 Windows`；在 `SignalExisting()` 入口加 `OperatingSystem.IsWindows()` 守卫后归零。）

### 5.2 验收 2：self-contained 发布

```bash
rm -rf /d/tmp/p3pub && /d/CODE.config/dotnet/dotnet.exe publish \
  desktop/XMatrix.Desktop/XMatrix.Desktop.csproj -c Release -r win-x64 --self-contained true -o /d/tmp/p3pub
ls /d/tmp/p3pub | wc -l        # 219
du -sh /d/tmp/p3pub            # 102M
ls -la /d/tmp/p3pub/XMatrix.Desktop.exe   # 162816 bytes
```

输出摘要：`XMatrix.Desktop -> D:\tmp\p3pub\`，**219 个文件 / 102 MB**（任务书写"约 220 文件"，吻合）。

### 5.3 验收 3~6：报告条目

分别对应本文件 §1（四项回调 / 双击 / 启用状态来源）、§2（互斥体与事件名 / 叫前台）、§3（两个判定点带行号）、§4（值名 / 路径格式 / 回读）。行号均为本次提交后的实际行号，可用下列命令复验：

```bash
grep -n "internal void InitializeShell\|internal void RestoreFromTray\|private bool CloseToTray\|protected override void OnClosing\|internal async Task ExitApplicationAsync\|private async Task RefreshTrayStatusAsync" desktop/XMatrix.Desktop/MainWindow.axaml.cs
grep -n "startMinimized\|ReadStartMinimized\|ShutdownMode" desktop/XMatrix.Desktop/App.axaml.cs
grep -n "ValueName\|RunKeyPath\|CommandLine(\|TrySetEnabled" desktop/XMatrix.Desktop/Services/AutostartService.cs
grep -n "MutexName\|EventName\|TryAcquire\|SignalExisting\|Listen" desktop/XMatrix.Desktop/Services/SingleInstance.cs
```

### 5.4 收工进程检查（铁律）

```bash
tasklist | grep -iE "XMatrix|x-matrix|xray|sing-box"
```

输出摘要 **（这是本机真实结果，必须解释清楚）**：

```
xray.exe   14280 ...  (共 11 个)
```

逐个查路径/父进程：

```powershell
Get-CimInstance Win32_Process -Filter "name='xray.exe'" |
  Select-Object ProcessId,ParentProcessId,CreationDate,ExecutablePath
```

```
ExecutablePath : D:\Software\v2rayN-7.25.6\bin\xray\xray.exe   (11/11)
CreationDate   : 2026/11/29 10:25:56 ~ 10:28:02
```

结论：

- **`XMatrix.Desktop.exe`：0 个；`x-matrix.exe`：0 个；`sing-box.exe`：0 个**。本产品的可执行文件一个都没在本机跑过（本会话只执行了 `dotnet build` / `dotnet publish` 与只读查询）。
- 那 11 个 `xray.exe` **全部来自本机自带的 v2rayN 7.25.6**（路径 `D:\Software\v2rayN-7.25.6\bin\xray\xray.exe`），没有一个来自本仓库或 `%APPDATA%\com.xmatrix.client`；它们是这台机器的上网代理客户端。
- **没有杀**。理由：① 它们不是本产品的进程（按路径可证）；② 按全局规则"不许乱杀进程"；③ 杀掉会切断本机网络。若 Lead 判定"任何 xray 都不许在开发机出现"，需要另发指令并说明 v2rayN 是否可以关。

另外用"路径/命令行含 `X-Matrix`"的包含式搜索扫过全进程表，只命中 DSH 自己的 bash / powershell 命令行（因为命令行里带仓库路径），无产品进程残留。

### 5.5 改动面自检

```bash
git status --short     # 见 §0，只有 desktop/** 4 改 3 新增（+ 任务书与本报告）
git diff --stat -- desktop  # 未改 csproj，未加包
```

---

## 6. 我知道但我没做

1. **托盘气泡提示 / Windows toast**：Avalonia 11.3 的 `TrayIcon` 没有 `BalloonTip` / 通知 API（成员只有 `Icon/Menu/ToolTipText/IsVisible/Command/Clicked`），做不到"启动内核成功"气泡；没做，也没用 `Shell_NotifyIcon` 自己造（超出本切片）。
2. **托盘 ToolTipText 是静态的 `"X-Matrix"`**：可以显示"内核：运行中 · 端口 7890"，但这样隐藏时每 5 秒就要改一次托盘文本（`Shell_NotifyIcon NIM_MODIFY`），没有做。
3. **真正的"双击"事件**：API 不存在（见 §1.2），只能"单击即恢复"。没有用低级钩子去模拟双击。
4. **窗口/任务栏图标**：只画了托盘图标，`Window.Icon` 仍是 Avalonia 默认（任务栏里是默认图标）。任务书只要求托盘，且不引外部图片。
5. **自启动的提权/组策略分支**：`HKCU\...\Run` 失败（组策略禁止、只读配置单元）只回报原因，没有 UAC 提权回退，也没有 `HKLM` 备份写；非管理员场景按"如实失败"处理。
6. **自启只起壳，不起 core**：壳自启后若 `x-matrix.exe --serve` 没在跑，窗口会显示"core 未运行"。没有在自启路径里顺手拉起 core（那属于 core 生命周期/单实例协商的另一块，本切片未授权改）。
7. **core 对同一 Run 值的双写冲突**没有在 core 侧消除（不能改 `src-tauri/**`），只在壳侧"后写覆盖"，见 §7.1。
8. **托盘菜单只有四项**：没有"重启内核 / 切模式 / 打开配置目录"等更多项（任务书只要四项）。
9. **隐藏刷新只覆盖"隐藏/最小化"**：窗口可见时不做 5 秒轮询（避免和用户操作抢 UI）；此时靠 `RenderConnected` 与菜单 `Opening`。若某个 core 版本热键起停后、用户立刻右键托盘，`Opening` 若未触发（Avalonia 把托盘菜单渲染成托管 flyout，`NativeMenu.Opening` 在 Win32 托盘路径上能否触发未能实机验证）仍有最多"上一次渲染"的窗口期。
10. **单实例兜底路径没有日志**：`Global\` / `Local\` 都建不起来时静默用唯一名 Mutex 启动，没有把这条降级写进 `shell.log`（只影响可诊断性）。

---

## 7. 已知风险

1. **core 也写同名 Run 值，且写的是它自己的 exe**。`src-tauri/src/autostart.rs`：`VALUE_NAME="X-Matrix"`，`services/settings.rs:150` 在 `save_settings` 内部调 `WindowsAutoStart.set(...)`，写的是 `std::env::current_exe()`（`x-matrix.exe`）。壳在 `SaveSettingsAsync` 之后用同一值名覆盖成 `XMatrix.Desktop.exe` → **登录时只会起壳**，core 需另起；`autostart_status` 只回答"值在不在"，不回答"值指向谁"，所以两边可能都显示"已开启"。已在设置页文案里避免说"core 写注册表"。
2. **`HttpClient` 5 秒超时 vs 退出体验**：`close_to_tray=false` 时点 X 要等 `/shutdown` 返回（最长 5s）窗口才关；看起来像"点了没反应"。失败也退出，只留日志。可改成"先关窗口再后台 shutdown"，但那样 `/shutdown` 可能来不及还原系统代理，权衡后选了先 shutdown。
3. **静默启动会阻塞 UI 线程最多 3 秒**读设置（`Task.Run` + `Wait(3s)`）。正常回环 <50ms；core 半死不活时会白屏 3 秒才出窗口。
4. **托盘图标是运行时渲染**：极端环境（无 Skia 渲染后端、DPI 相关异常）下 `BuildIcon()` 返回 `null` → 托盘空图标（菜单仍可点），`shell.log` 有记录。没有退化为"内置像素位图"的兜底。
5. **`Global\` 命名对象在受限会话/加固策略下可能拒绝创建** → 自动降级 `Local\`，跨会话不再单实例（同一登录会话仍然单实例）。
6. **唤醒事件可能丢一次**：第一个实例还没 `Listen()`（启动中）时第二个实例 `Set()` 会落空；第二实例照常退出，只是没把前台叫起来。没有做"重试若干次再放弃"。
7. **`App` 不设 `desktop.MainWindow`，靠私有字段**：以后谁在 `App` 里恢复 `desktop.MainWindow = ...` 会破坏 `start_minimized`（框架会自动 Show）——这条已在代码注释里写明。
8. **`TryGetPlatformHandle()` 在首次 `Show()` 之前可能为 `null`**：`RestoreFromTray` 的顺序是 `Show()` → `Activate()` → 取句柄，因此隐藏启动被第二实例唤醒时也能拿到 HWND；若某天改成"先取句柄"，会静默失效。
9. **隐藏时每 5 秒一次 `GET /status`**（仅本地回环）。长时间挂托盘会有稳定的小额 HTTP 请求；换来的是"core 热键起停内核后托盘不撒谎"。
10. **`Running` 的三态语义**：`null`（读不到）时两个引擎项都禁用。用户此时唯一能做的是"显示主窗口"——不会出现"点了启动但 core 不在"的假动作。

---

## 8. 交付物清单

- 新增：`desktop/XMatrix.Desktop/Services/TrayService.cs`、`Services/SingleInstance.cs`、`Services/AutostartService.cs`
- 修改：`Program.cs`（单实例入口）、`App.axaml.cs`（ShutdownMode / start_minimized / 托盘装配 / 唤醒监听）、`MainWindow.axaml.cs`（托盘回调、OnClosing、退出、前台化、状态同步、心跳、auto_start 写入）、`Views/SettingsView.axaml.cs`（自启提示文案）
- 本报告：`P3-REPORT.md`
- 发布产物（不进仓库）：`D:\tmp\p3pub`（219 文件，供 cloudpc-test 拷过去做真机窗口测试）