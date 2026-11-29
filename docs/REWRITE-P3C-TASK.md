# P3 切片 3 任务书：强调色（6 预设 + 自定义）与轻量模式

> 只改 `desktop/**`。**第一条纪律：本机绝不许运行任何产品可执行文件**（`x-matrix.exe`、`XMatrix.Desktop.exe`、`xray.exe`、`sing-box.exe`），本机只做 `dotnet build` / `dotnet publish`。真机联调由 Lead 在 cloudpc-test 上做。

## 一、背景

- 主题系统已经存在：`desktop/XMatrix.Desktop/Resources/Theme.axaml` 里浅/深两套 token（颜色取自 `src/styles/tokens.css`），`Services/ShellUi.cs` 负责 `shell-ui.json`（现在只有 `dark` 一个字段），`MainWindow.axaml.cs` 里有 `ThemeButton` 切换。
- Tauri 版（`src/services/accent.ts` + `src/styles/tokens.css`）有 **6 个预设强调色 + 自定义十六进制**：`#5b5bd6`（靛蓝，默认）、`#7c3aed`（紫）、`#0ea5e9`（天蓝）、`#10b981`（翠绿）、`#f59e0b`（琥珀）、`#ef4444`（红）。深色模式下同一个强调色会自动用更亮的变体（Tauri 版是 `#8f8ff8` 这类浅色版）。
- 轻量模式在 Tauri 版（`src-tauri/src/power.rs`）做两件事：停掉定时器 + `EmptyWorkingSet` 收缩工作集。Avalonia 版要做的对应物见下。

## 二、要做的两件事

### 1. 强调色：6 个预设 + 自定义

- `Theme.axaml` 的强调色相关 token（至少 `AccentBrush`、`AccentSoftBrush`、`AccentTextBrush`，以及悬停/选中态用到的派生笔刷）要能在运行时被替换；浅色与深色各一套取值。
- 设置页新增「外观」卡片（放在现有「系统代理」卡片之前或之后均可），内含：6 个色块按钮（每个按钮显示自己的颜色与名字）+ 「自定义」输入框（`#rrggbb` 或 `rrggbb`）+ 「恢复默认」。
- 选中的强调色写进 `shell-ui.json`（`ShellUi` 加字段，例如 `accent`），重启后仍然是它；非法输入不写盘并在输入框下给一行红字说明期望格式。
- 自定义色要能自动派生 hover/soft 两个变体（简单的亮度/透明度运算即可，不需要引入颜色库）。
- 色块按钮与自定义框都要有 `AutomationProperties.AutomationId`：`accent-indigo`、`accent-violet`、`accent-sky`、`accent-emerald`、`accent-amber`、`accent-red`、`accent-custom`、`accent-apply`、`accent-reset`、`accent-error`。

### 2. 轻量模式（`lite_mode`）

设置里已有 `LiteModeCheck`（`lite_mode` 字段，core 侧只存值）。壳这边要真的产生效果：

- 打开时：停掉窗口隐藏时的 5 秒轮询（`MainWindow.axaml.cs` 里那处）与任何周期刷新；停止日志「实时追尾」定时器；调用一次 `SetProcessWorkingSetSize(-1, -1)`（等价 `EmptyWorkingSet`，用 `[DllImport("psapi.dll")] EmptyWorkingSet` 更直接）收缩本进程工作集，并把结果写 `shell.log`（收缩前/后 MB）。
- 关闭时：恢复这些定时器。
- 壳自己也遵守：`lite_mode=true` 时启动不建 `Opened` 里的周期刷新（单次刷新仍要有）。
- 设置页那一行的 hint 要说清「轻量模式会停掉后台刷新与日志追尾，并收缩内存；代价是状态不会自动更新」。

## 三、验收判据（Lead 在 cloudpc-test 上核对）

1. `dotnet build desktop/XMatrix.Desktop -c Release` **0 警告 0 错误**；`dotnet publish -c Release -r win-x64 --self-contained true` 成功。
2. 点 `accent-emerald`：侧栏选中项/主按钮颜色变成 `#10b981` 系（截图取像素证明），`shell-ui.json` 里出现该值；重启壳后仍是绿色。
3. 自定义输入 `#0ea5e9` → 应用 → 生效且写盘；输入 `zzz` → 不写盘、`accent-error` 出现红字。
4. `accent-reset` → 回到 `#5b5bd6`，`shell-ui.json` 里的 accent 被清掉或写默认值。
5. 深色模式下同一强调色仍是可读的亮版本（截图对比）。
6. 打开 `lite_mode` 保存后：`shell.log` 出现收缩前后 MB 两个数字；关掉日志页停留 30 秒，日志行数不再增长（没有追尾）；关掉 `lite_mode` 后追尾恢复。
7. 全程 `ProxyEnable` 不被改动。

## 四、边界

- 只改 `desktop/**`；不动 `src-tauri/**`、`src/**`、`scripts/**`、`docs/ACCEPTANCE.md`、`docs/HANDOVER.md`、`docs/ISSUES.md`、`docs/REWRITE-PLAN.md`、`docs/HANDOFF-BRIEF.md`。
- 不加 NuGet 包；不要 git commit。
- 交付写 `D:/tmp/shots/P3C-REPORT.md`：改了什么（文件 + 行数）、build/publish 原始结果行、每条判据怎么自检、哪些判据只能由 Lead 在 cloudpc 上验、以及「没有 Avalonia 等价物 / 只能近似」的地方要明说，不许假装。
