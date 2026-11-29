# P4 切片 7（S7）任务书：把「只在 Tauri 的 run() 里活着」的六件事搬进 core

> 只改 `src-tauri/**`。**第一条纪律：本机绝不许运行任何产品可执行文件**（`x-matrix.exe`、含 `--serve`、`cargo run`、`XMatrix.Desktop.exe`、`xray.exe`、`sing-box.exe`）。本机只 `cargo test` / `cargo build`。真机由 Lead 在 cloudpc-test 做。

## 背景（我盘点的结论，已写进 `D:/tmp/shots/P4-GAP.md`）

Avalonia 壳只跟 `x-matrix.exe --serve` 的 HTTP 通道说话。但今天这些行为只挂在 Tauri 的 `run()` 里，`core::serve()` 里 **零 `thread::spawn`**：

| 行为 | 现在的位置 |
| --- | --- |
| 开机/启动时自动连接（`auto_connect`） | `src-tauri/src/lib.rs:248` |
| 启动后测速（`test_on_start`） | `src-tauri/src/lib.rs:296` |
| 订阅到期扫描 | `src-tauri/src/lib.rs:320` |
| 内核异常退出监测（`watch_engine_exits`） | `src-tauri/src/lib.rs:388` |
| 全局热键注册（`install_hotkeys`） | `src-tauri/src/lib.rs:671` |
| 系统代理残留回收（`ProxyGuard::recover`） | `src-tauri/src/lib.rs:134`（`core/mod.rs:11` 注明故意没调） |

结果是：用 Avalonia 壳时，`auto_connect` 不生效、内核崩了状态不更新、订阅永远不自动刷新、代理残留没人清。这是这一片要补的。

## 硬约束

1. **不能双跑**：Tauri 版是进程内直接调命令，不走 `--serve`；所以后台行为只在 `--serve` 的 `core::serve()` 里启动。加一条测试或注释写清楚这个前提。
2. 不许改 `src/services/bindings.ts` 的命令名/参数名（这一片不加 IPC 命令，只加后台线程）。
3. 不引 axum/hyper/tokio；线程用 `std::thread`，定时用已有的 sleep 分片写法（参考 `engine/groupwatch.rs`）。
4. 所有后台线程都要能被 `/shutdown` 停下来（`CoreContext.shutdown` 已有，检查它是不是共享的原子量），不许留下 join 不掉的线程。
5. 任何后台动作失败都**只写日志，不 panic**；日志写进 `logs/core.out.log`（已有 `CoreProcess` 的日志路径）或 `stderr`，二选一并在报告里写明。
6. 不许在 `cargo test` 里真的起内核或写系统代理（沿用现有 `FakeSpawner`/`FakeProbe`/`OffProxy` 的做法）。

## 要做的事

1. `core/mod.rs` 的 `serve()` 里启动后台循环（一个 `Background` 结构也好、几个 `thread::spawn` 也好，形状自由），至少包含：
   - **启动即回收代理残留**：`ProxyGuard::recover(&own_ports)`（`own_ports` 从 settings 取 mixed/http/socks 三个端口，`src-tauri/src/lib.rs:134` 有现成写法可照抄，注意 `E0716` 那个临时值生命周期的坑）。
   - **自动连接**：`settings.auto_connect` 为真且有 `last_node_id`/`last_engine` 时，等价于 Tauri 的启动逻辑起一次内核（失败只记日志）。
   - **内核退出监测**：内核进程消失时把 `runtime` 的状态改成未运行（与 Tauri 版 `watch_engine_exits` 语义一致）。
   - **订阅到期扫描**：按 `subscription.refresh_due_sets()` 的到期集合刷新，间隔与 Tauri 版一致（去 `lib.rs:320` 附近读准确数值，写进报告）。
   - **启动测速**：`settings.test_on_start` 为真时，在内核可用之后跑一次全部节点测速（复用 `services::node` 的 `test_nodes_latency` 语义）。
2. 每个循环都要检查 `shutdown` 标志并退出；`/shutdown` 之后进程要能在 3 秒内正常结束（现有测试有类似的 drain 逻辑）。
3. 加单测：后台逻辑里凡是纯函数的部分（例如「该不该自动连接」「到期集合是否为空」）都要有测试；线程本身不测。
4. 报告 `D:/tmp/shots/S7-REPORT.md`：改了哪些文件（行号）、每个循环的间隔/触发条件、怎么保证不双跑、`/shutdown` 后线程如何退出、`cargo test --lib` 与 `cargo build --release` 原始输出、以及**没做或只能近似的部分**。

## 不在这一片里（避免摊子过大）

- 全局热键（`install_hotkeys` 四项）留 S8：它需要一条「core 收到热键 → 通知壳切窗口」的通道，单独做。
- `services/kernel.rs` 的更新、`service.rs` 的服务安装、WebDAV、进程选择器、日志/连接/托盘、关于页、三语正文，都留后面的切片。

## 判据（Lead 在 cloudpc-test 核）

1. `cargo test --lib` 全绿（报告里给数字）。
2. `cargo build --release` 成功，`x-matrix.exe` 字节数与 md5。
3. 真机：`--serve` 起 core，种子 `auto_connect=true` + 有节点 + `system_proxy=false` → **不手工点任何东西**，`/status` 在 15 秒内变 `running=true`。
4. 真机：手工 kill 掉 `xray.exe` → 3 秒内 `/status.running=false`（并带 `last_exit_code`）。
5. 真机：`/shutdown` 后进程消失、端点文件删除、`ProxyEnable=0`。