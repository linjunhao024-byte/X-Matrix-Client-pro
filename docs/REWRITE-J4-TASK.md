# J4 任务书：自启值收口（I-10 的第二半）

> **第一条纪律：本机绝不许运行任何产品可执行文件**（`x-matrix.exe`（含 `--serve`）、`XMatrix.Desktop.exe`、`xray.exe`、`sing-box.exe`，也不许 `cargo run`）。本机只允许 `npm run check`、`cargo test --lib`、`cargo build`、`dotnet build`/`dotnet publish`。真机由 Lead 在 `cloudpc-test` 验。

## 背景（真机证据，先看 §89 判据 10）

`docs/ACCEPTANCE.md` §89 记录了 2026-11-30 在 cloudpc-test 上的实测：预置 `HKCU\…\Run\X-Matrix = C:\t2\sentinel-other-app.exe`，然后在 Avalonia 壳里把「开机自启」拨到 On 并保存设置，结果：

- `X-Matrix Desktop`（壳自己的值）正确 = 壳路径 ✅
- `X-Matrix` 被 **core 改写成** `"C:\t2\x-matrix.exe"`（core 自己）❌ ——把原来那个值覆盖了
- 再把开关拨回 Off 保存：`X-Matrix` 被 **core 整个删掉** ❌

原因链条：壳的设置页把开关状态写进了 `auto_start` 字段 → 设置整份发给 core 的 `save_settings` → core 的 `services/settings.rs`（约 `:150`）按 `auto_start` 调 `autostart::apply`，写/删 `X-Matrix`。

## 要做的事

### 1. core 侧：只有值真的变化才动注册表

`src-tauri/src/services/settings.rs` 保存设置时，**先读盘上当前的 `auto_start`**（同一个函数里已有读取旧设置的机会，别为此多读整个文件两次），只有当「新值 ≠ 旧值」时才调用 `autostart::apply`；值没变就一次注册表都不碰（既不写也不删）。

- 抽出纯函数便于单测，例如 `pub fn autostart_change(previous: bool, next: bool) -> Option<bool>`（`Some(next)` 表示要动，`None` 表示别碰），放在 `src-tauri/src/autostart.rs`，`save_settings` 调它。
- 新增单测：`true→true` 与 `false→false` 返回 `None`；`false→true` 返回 `Some(true)`；`true→false` 返回 `Some(false)`。
- 再加一条更硬的测试：用一个内存版 `RunValue`（`autostart.rs` 里已有 `MemoryRunValue` 测试替身）预置 `X-Matrix = 别人`，`apply` 不被调用时那个值必须原样在——证明「值没变就不碰」这条规则在代码路径上成立（能过 `apply` 的测试也行，但必须有一条针对 `autostart_change` 的断言）。
- **不许**改动 IPC 命令名/参数名，`npm run check:contract` 要能过。

### 2. 壳侧：开关不再写 `auto_start`

`desktop/XMatrix.Desktop` 的设置页里，「开机自启」这个开关只负责**壳自己的** `HKCU\…\Run\X-Matrix Desktop`。它不得再影响发给 core 的 `auto_start` 字段。

- 找到壳构造保存负载的地方（`SettingsView.axaml.cs` 的 `TryBuildPayload` 一类），让发出去的 `auto_start` **保持从 core 读回来的原值**（也就是用户没在壳里动过 core 的那个字段）。
- 开关的 On/Off 只调 `AutostartService`（`SetEnabled`），保存提示里说清「壳自启 = X-Matrix Desktop」；core 的自启状态不再是壳的开关显示内容（J3 已把三处读状态改成 `AutostartService.ReadEnabled()`，确认没有残留读 core 的地方）。
- 若设置页同时显示 core 的 `auto_start` 状态（例如提示文案里提到「core 自启」），要明确写成「Tauri 版的自启（X-Matrix）」，不要让用户以为那是壳的开关。
- 不加 Sqlite/NuGet 依赖，不改 XAML 结构（只改行为与文案）。

### 3. 交付

- `D:/tmp/shots/J4-REPORT.md`：改了哪些文件（文件:行）、`autostart_change` 的签名与单测名、壳侧改的是哪一段、以及**「我不同意或做不到」**一节（没有就写「无」）。
- 门槛：`cargo test --lib`（从 656 起）、`npm run check`（typecheck + arch + contract + vitest）、`dotnet build desktop/XMatrix.Desktop -c Release`（本机 SDK 在 `D:\CODE.config\dotnet`，用 `DOTNET_ROOT=D:\CODE.config\dotnet D:\CODE.config\dotnet\dotnet.exe build …`）。
- 不许 commit，不许动 `docs/ACCEPTANCE.md`、`HANDOVER.md`、`HANDOFF-BRIEF.md`、`ISSUES.md`、`REWRITE-PLAN.md`。

## 验收（Lead 会做，你不用做）

Lead 会在 cloudpc-test 上重跑 `t2-autostart.sh`：预置哨兵 `X-Matrix = C:\t2\sentinel-other-app.exe` → 壳拨 On 保存 → 期望 `X-Matrix Desktop` = 壳路径且 `X-Matrix` **仍是哨兵原文**；再拨 Off 保存 → 期望 `X-Matrix Desktop` 被删且 `X-Matrix` **仍是哨兵原文**。