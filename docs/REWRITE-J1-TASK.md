# J1 任务书（Rust）：黑窗口根因（I-01 / I-03）+ 内核版本缓存

> 只改 `src-tauri/**`。**本机绝不许运行任何产品可执行文件**（`x-matrix.exe`、`XMatrix.Desktop.exe`、`xray.exe`、`sing-box.exe`、`cargo run`）。本机只允许 `cargo test --lib`、`cargo build --release`、`npm run check`。
> 真机由 Lead 在 cloudpc-test 验证；你只交代码 + 测试 + 报告，不 commit。

## 背景（已查实，不是猜测）

应用是 GUI 子系统程序（没有控制台）。Xray / sing-box 是**控制台子系统**程序；用 `std::process::Command` 起它们时若没有 `CREATE_NO_WINDOW`，Windows 会给子进程新分配一个控制台，屏幕上闪一个黑窗口。用户实测「以管理员身份启动闪 1–3 次」「首页 ↔ 其它页来回切再闪两次」。

现有 6 个 `Command::new` 调用点，只有 3 个设了标志（且是各自复制 `const CREATE_NO_WINDOW`）：

| 文件:行 | 用途 | 现状 |
|---|---|---|
| `src-tauri/src/engine/runtime.rs:111` | `start()` 起内核 | 已设 |
| `src-tauri/src/engine/runtime.rs:1012` | `version()` 读版本 | **漏** |
| `src-tauri/src/engine/temp.rs:135` | 临时试跑 | 已设 |
| `src-tauri/src/service.rs:624` | `icacls` | 已设 |
| `src-tauri/src/service.rs:727` | 服务里起内核 | 已设 |
| `src-tauri/src/services/kernel.rs:141` | `probe_version()` 验暂存文件 | **漏** |

## 要做的事

### 1. 一个统一的入口（必须）

在 `src-tauri/src/sysproc.rs` 里加：

```rust
/// A `Command` that must never draw a console window.
pub fn hidden(program: impl AsRef<std::ffi::OsStr>) -> std::process::Command
```

- Windows 下 `#[cfg(windows)]` 用 `std::os::windows::process::CommandExt::creation_flags(0x0800_0000)`（`CREATE_NO_WINDOW`）；非 Windows 直接 `Command::new`。
- 把上表 6 个调用点全部改成 `let mut command = sysproc::hidden(&path);`（或 `hidden("icacls")`），**删掉各自复制的 `const CREATE_NO_WINDOW`**。行为除标志外不许改（stdio 配置、参数顺序、错误文案全部保持原样）。

### 2. 版本缓存（I-03 的第二半）

`EngineRuntime`（`src-tauri/src/engine/runtime.rs`）加一个进程内缓存：

- key = 内核种类 + 二进制路径 + 文件长度 + 修改时间；命中就直接返回字符串，**不再 spawn**。
- 二进制被替换（长度或 mtime 变）自动失效；缓存不跨进程。
- `version()` 的签名、返回、错误文案不变；`/engine/engine_version` 的形状不变（不要加参数，不要动 `bindings.ts`）。
- 并发安全：`Mutex`，锁不许跨 `spawn` 持有（先查缓存、放锁、再 spawn、再放回）。

### 3. 防回归测试（必须有）

- `every_spawned_program_is_hidden()`：`include_str!` 那 6 个文件，断言每处 `Command::new(` 之后的 8 行内出现 `hidden(`。这条测试将来新增调用点漏写就红。
- 缓存键函数单测：同一路径 + 同一 mtime/长度 → 相等；mtime 或长度变 → 不等。
- 若现有测试用 `FakeSpawner`，补一条「第二次 `version()` 不再调用 spawner」的测试（把 spawner 调用次数计数）。

## 门槛（你自己跑，把原文贴进报告）

1. `cd src-tauri && cargo test --lib` —— 现在基线 **651 passed**，改完只许多不许少；新增测试要出现在列表里。
2. `cd .. && npm run check` —— 136 passed / contract up to date / architecture ok。
3. `cargo build --release` 成功，报告 `src-tauri/target/release/x-matrix.exe` 的字节数与 md5。

## 交付

`D:/tmp/shots/J1-REPORT.md`：改动的每个文件与行号、6 个调用点的改造前后对照、缓存键的设计与失效条件、三条测试的名字与断言内容、三道门槛的原始输出、以及你认为还有哪些 `spawn` 风险（例如未来若加 `netsh`/`reg` 调用）。
