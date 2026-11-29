# P3 切片 2 任务书：壳自己管 core 的生死 + 提权提示 + 热键设置的真实反馈

> 只改 `desktop/**`。**第一条纪律：本机绝不许运行任何产品可执行文件**（`x-matrix.exe`、`XMatrix.Desktop.exe`、`xray.exe`、`sing-box.exe`），本机只做 `dotnet build` / `dotnet publish`。要联调就去 cloudpc-test。违者按 I-08 处理。

## 一、要做的三件事

### 1. 修 I-10：壳负责拉起、复用、关闭 core

现状：`XMatrix.Desktop.exe` 单独启动会显示「core 未运行」，开机自启只起一个空壳（`docs/ISSUES.md` 的 I-10）。

要求：

- 启动时若 `%APPDATA%\com.xmatrix.client\core.endpoint` **不存在**，或文件里的 `pid` 进程已死、端口连不上，就用 `dotnet` 之外的 Win32 方式起子进程：**同目录的 `x-matrix.exe --serve`**（找不到同目录时找 `..\x-matrix.exe`），创建标志必须含 `CREATE_NO_WINDOW`（0x08000000），`UseShellExecute=false`，`CreateNoWindow=true`，stdout/stderr 重定向到 `%APPDATA%\com.xmatrix.client\logs\core.out.log`（追加）。
- 起完**轮询 endpoint 文件 + `/health`**，最多 15 秒、每 200ms 一次；成功才算连上；超时要在界面上说清「core 起不来」以及日志路径，不许静默。
- **已有 core 在跑就复用**，绝不重复起第二个（用 endpoint 的 pid + `/health` 双重判断）。
- 壳退出时：**只有自己起的那个 core 才关**（向 `/shutdown` 发一次，等 endpoint 消失最多 5 秒；失败就 `Process.Kill()` 兜底，并在 `shell.log` 写一行说明）。
- 托盘菜单「退出」、`close_to_tray=false` 的 ×、`OnExplicitShutdown` 三条路径都要走同一个关停函数。

### 2. 提权提示（沿用 core 已有的判断）

- `POST /elevate/app_elevated` 返回布尔。设置页「内核与启动」卡片里显示一行：已提权 → 「已以管理员身份运行」；未提权 → 「当前不是管理员：TUN 需要内核服务，系统代理不受影响」+ 一个「以管理员身份重启」按钮。
- 按钮行为：`ProcessStartInfo` + `UseShellExecute=true` + `Verb="runas"` 重启**自己**（`Environment.ProcessPath`），带参数 `--relaunch-wait=<当前pid>`；先 `Close()` 当前窗口再退（顺序：请求提权成功后再退，被 UAC 拒绝要显示失败原因且**不退出**）。
- 已提权时按钮禁用并显示原因。

### 3. 热键设置的真实反馈

设置页已有四个热键输入框（`hotkey_toggle` / `hotkey_window` / `hotkey_mode` / `hotkey_test_all`）。要求：

- 保存时若某个值 core 拒绝（返回 400 且 message 说明解析失败），把这个 message **原样**显示在对应输入框下方，不许吞掉、不许改写。
- 留空表示「不注册这个动作」，保存后该行下方显示「未注册」。
- 不要另写一套热键实现——注册在 core 里（`src-tauri/src/hotkeys.rs`，隐藏窗口类名 `XMatrixHotkeys`），壳只负责编辑与显示结果。

## 二、验收判据（我会在 cloudpc-test 上逐条核对）

1. `dotnet build desktop/XMatrix.Desktop -c Release` **0 警告 0 错误**；`dotnet publish -c Release -r win-x64 --self-contained true` 成功。
2. **只起壳**（不起 core）：15 秒内界面显示 `core 已连接`，`tasklist` 里出现且只出现一个 `x-matrix.exe --serve`，`core.endpoint` 存在。
3. 关掉壳（`close_to_tray=false` 的 ×）：`x-matrix.exe` 也退出，`core.endpoint` 消失。
4. **先手动起 core 再起壳**：壳复用它，`tasklist` 里仍然只有一个 core；此时关壳，core **不**退出（复用不杀）。
5. 提权行文本正确（cloudpc `EnableLUA=0`，应显示「已以管理员身份运行」且按钮禁用）。
6. 热键：`hotkey_mode` 填 `Ctrl+Shift+Nope` → 保存后该行下方出现 core 原话错误；改回 `Ctrl+Shift+M` → 错误消失。
7. 全程 `ProxyEnable` 不被改动（这些操作都不该碰系统代理）；结束时 `0x0`。

## 三、边界

- 只改 `desktop/**`（允许新增 `desktop/XMatrix.Desktop/Services/CoreProcess.cs` 之类文件）。
- 不许改 `src-tauri/**`、`src/**`、`scripts/**`，不许动 `docs/ACCEPTANCE.md`、`docs/HANDOVER.md`、`docs/ISSUES.md`、`docs/REWRITE-PLAN.md`、`docs/HANDOFF-BRIEF.md`（这五份是我的）。
- 不许加 NuGet 包。
- 交付时写 `D:/tmp/shots/P3B-REPORT.md`（做了什么 / 改了哪些文件 / 你怎么自检的 / 还剩什么没验），并在报告第一行写 `dotnet build` 与 `dotnet publish` 的原始输出摘要。
