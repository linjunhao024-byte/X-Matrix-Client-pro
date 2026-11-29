# P3 任务书 · 切片 1：托盘 + 单实例 + 启动/关闭行为

> 交给一个子代理执行。**第一条铁律：本机（开发机）不许运行任何 X-Matrix 可执行文件**——
> 不许 `dotnet run`、不许起 `XMatrix.Desktop.exe`、不许起 `x-matrix.exe --serve`、不许起
> `xray.exe`/`sing-box.exe`。本机只允许 `dotnet build` / `dotnet publish`。要在窗口里点，
> 一律去 cloudpc-test。收工前 `tasklist | findstr /i "XMatrix x-matrix xray sing-box"` 必须为空
> （你自己的进程不算）。

## 目标（三件事，都要能用）

1. **托盘图标 + 菜单**：`TrayIcon`，图标用内置几何 `StreamGeometry`（不引外部图片、不加 NuGet）。
   菜单项：显示主窗口 / 启动内核 / 停止内核 / 退出。双击托盘图标 = 显示主窗口。
   托盘必须跟着内核真实状态变（菜单「启动内核」在内核运行时禁用、「停止内核」在没跑时禁用）。
2. **单实例**：第二个 `XMatrix.Desktop.exe` 不许起第二个窗口；它要把已经运行的那个窗口叫到前台
   然后自己退出。用命名 `Mutex`（`Global\XMatrixDesktop.SingleInstance`）+ 一个本地 IPC
   唤醒通道（命名 `EventWaitHandle` 即可，不需要网络）。
3. **启动/关闭行为**接 core 的真字段：
   - `start_minimized`：为真时启动后只显示托盘，不显示窗口。
   - `close_to_tray`：为真时点窗口关闭按钮 = 隐藏到托盘（不退出）；为假 = 真的退出（调 `/shutdown`
     让 core 还原代理，然后退出进程）。
   - `auto_start`：设置页那个开关要在保存设置时同时写注册表 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`
     的 `X-Matrix` 值（值为当前 exe 全路径，带引号）；关闭时删除该值。**这个动作由壳做**
     （core 的 `autostart.rs` 也在，但壳要保证 UI 与注册表一致：保存后回读一次 `autostart_status` 并显示）。

## 可改范围

- 只改 `desktop/**`。
- 需要新增的文件用英文名：`Services/TrayService.cs`、`Services/SingleInstance.cs`、`Services/AutostartService.cs`（可合并）。
- 不许改 `src-tauri/**`（core 已有 `autostart` 通道，壳直接调 `/system/autostart_status`、`/system/autostart_set`）。
- 不许改四份 Lead 文档（`docs/ACCEPTANCE.md`、`docs/HANDOVER.md`、`docs/REWRITE-PLAN.md`、`docs/HANDOFF-BRIEF.md`）。
- 不加 NuGet 包。图标用 `StreamGeometry`。

## 验收标准（你自测，我复验）

1. `dotnet build desktop/XMatrix.Desktop -c Release` 0 警告 0 错误。
2. `dotnet publish desktop/XMatrix.Desktop -c Release -r win-x64 --self-contained true -o /d/tmp/p3pub` 成功（约 220 文件）。
3. 你在**报告**里写清：托盘菜单四项各自的回调、双击行为、以及内核运行/停止时菜单项的启用状态怎么取自 `/status`。
4. 单实例：说明互斥体名字、第二个实例怎么唤醒第一个（事件名）、第一个实例怎么把自己叫到前台
   （`ShowWindow(SW_RESTORE)` + `SetForegroundWindow`）。
5. `start_minimized` / `close_to_tray` 的判定点写清在哪个文件的哪一行（`App.axaml.cs` 或 `MainWindow.axaml.cs`）。
6. `auto_start` 写/删注册表的值名与路径格式写清，并说明保存后如何回读核对。
7. 报告里必须有一条「我知道但我没做」的清单（例如托盘气泡提示、开机自启在非管理员下的行为）。

## 禁区

- 不许在开发机运行任何本产品可执行文件（见铁律）。
- 不许把 `close_to_tray` 实现成「进程还在但窗口没了、托盘也没了」——那是最常见的假实现。
- 不许忽略 `apply` 失败：`/shutdown` 失败也要退出，但要在日志里留原因。
- 不许改 core 的路由或签名。

## 交付

- 代码（`desktop/**`）
- `P3-REPORT.md`（根目录）：做了什么 / 每个验收标准怎么自测的（命令 + 输出摘要）/ 没做什么 / 已知风险
