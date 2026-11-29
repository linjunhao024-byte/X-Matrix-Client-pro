# P4 切片 S1 任务书：代理模式 + 保存闭环 + 「内核还在跑旧配置」提示 + 系统代理还原

> **第一条纪律：本机绝不许运行任何产品可执行文件**（`x-matrix.exe --serve`、`dotnet run`、`XMatrix.Desktop.exe`、`xray.exe`、`sing-box.exe` 一个都不许）。本机只允许 `dotnet build` / `dotnet publish`。真机联调由 Lead 在 cloudpc-test 做。
> 只改 `desktop/**`。不动 `src-tauri/**`、`src/**`、`scripts/**`、五份 docs。不许 git commit。

## 背景（为什么先做这片）

`docs` 的只读盘点发现：设置页 43 个字段里 **唯一致命缺口是 `mode`**（规则/全局/直连），新壳根本切不了代理模式；而「保存成功但内核还跑着旧配置」这一族提示完全没做——用户改完端口、模式、DNS，界面说"已保存"，实际内核一点没变，看上去就是"保存没用"。这两件事不定，后面每一片验收都会被它绊住。

## 要做的事

### 1. 代理模式（设置页新分组，放在「端口与监听」之前）

- 三个互斥选项：`规则（rule）` / `全局（global）` / `直连（direct）`，用现有 `Classes="seg"` 的样式（`Resources/Controls.axaml` 里有）或等价控件。
- 读：`get_settings` 的 `mode` 字段；写：随「保存」一起写回（`save_settings` 的 `settings.mode`）。
- **必须修掉现在会重置 mode 的隐患**：`Views/SettingsView.axaml.cs:469` 附近用 `_base.DeepClone()` 透传旧值，`:89` 的注释自己也承认会重置 mode。改完要保证：不改模式、只改别的字段再保存，`store.json` 里的 `mode` 不变。
- 当 `mode` 与运行中内核的 `/status.mode` 不同，且内核在跑时，界面要出现下面第 2 条的提示（模式是启动时烘进配置的）。

### 2. 「已经保存，但内核还在跑旧配置」提示

- 位置：设置页顶部（保存按钮附近），一条 notice，列出**具体哪几项**不一样，不要只写"配置已更改"。
- 比较规则（照 Vue 版 `src/views/SettingsView.vue:210-260` 的语义，可以读它做参考，但**不要改它**）：
  - 保存的 `mode` vs `/status.mode`
  - 端口：`mixed_port` / `api_port` / `http_port`（store 里 0 表示跟随混合端口，比较前要先解析）/ `socks_port`
  - `log_level`、`allow_lan`
  - `mux_enabled`（开启时再比 `mux_concurrency`）
  - `fragment_enabled`（开启时再比 `fragment_length` / `fragment_interval`）
  - `dns_servers`（按列表规范化后比较）
  - `test_url`**只在内核是 sing-box 时**才比（Xray 用不到，声明它会误导）
- 内核没在跑时不显示（下次启动自然会用新配置）。
- 提示里带一个按钮：**「重启内核让设置生效」** → 调 `/engine/engine_apply`（body 用当前选中节点，字段名照 `CoreClient` 里已有方法的写法；如果它的参数形态与现有没有的方法不一致，就先读 `src-tauri/src/services/engine.rs` 的 `apply` 入参把字段名弄清楚，别猜）。点完刷新，提示应当消失。
- 文案要区分「已保存」与「已生效」，不许把两者混成一句。

### 3. 系统代理状态面 + 还原按钮

- 在「系统代理」卡里显示当前真实状态：是否接管（`/status` 的 `proxy` 块：`active`/`enabled`/`server`）、是否 PAC（`/sysproxy/system_proxy_status` 的 `pac_url` 之类字段，先读该结构再定字段名）。
- 一个按钮：**「还原系统代理」** → `/sysproxy/system_proxy_disable`，成功后刷新并如实显示结果（包括"本来就没接管"也要说清，不要假装做了事）。
- 内核没跑但系统代理仍被接管时，这个按钮要可用（这正是需要它的时候）。

## 验收判据（Lead 在 cloudpc-test 核对）

1. `dotnet build desktop/XMatrix.Desktop -c Release` 0 警告 0 错误；`dotnet publish` 成功。
2. 设置页能看到「代理模式」三个选项，当前值来自 core（种子是 `rule` 时选中"规则"）。
3. 改成「全局」→ 保存 → `store.json` 的 `settings.mode` = `global`；设置页出现提示且点名"代理模式"；点「重启内核让设置生效」→ `/status.mode` = `global`，提示消失，内核 PID 变化。
4. 只改日志级别保存、不动模式 → `store.json` 的 `mode` 仍是上一次的值（不被重置）。
5. 内核在跑且系统代理开启时，点「还原系统代理」→ `ProxyEnable` 变 `0`、`ProxyServer` 清空，界面如实显示"已还原"。
6. 任何一步失败，界面显示 core 的原话，不许只显示"操作失败"。

## 交付

- 代码（`desktop/**`，小步、清晰注释说明"为什么"而不是"做了什么"）。
- `D:/tmp/shots/P4S1-REPORT.md`：改了哪些文件（行数）、build/publish 原始结果、每条判据的自检方式、以及**所有近似与做不到**（例如某个状态字段 core 没给、某处只能轮询）。
- 回给我同样内容。
