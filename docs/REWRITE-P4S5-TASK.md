# P4 切片 5 任务书：真实延迟 / 带宽测速 / 内核信息

> 只改 `desktop/**`。**第一条纪律：本机绝不许运行任何产品可执行文件**（`x-matrix.exe`、`XMatrix.Desktop.exe`、`xray.exe`、`sing-box.exe`），本机只做 `dotnet build` / `dotnet publish`。真机联调由 Lead 在 cloudpc-test 做。

## 一、这一片要接的通道（都在 core，全部 POST，入参见下）

| 通道 | 入参 | 返回 | 语义 |
|---|---|---|---|
| `/engine/proxy_latency` | `{}` | 数字（毫秒） | 经**正在运行的内核**的 HTTP 入站发一次 HTTP 请求；内核没跑时 500，文案 `内核没在运行，测不到真实延迟；先启动内核` |
| `/engine/proxy_speed` | `{}` | 数字（字节/秒） | 经同一入站下载测速；没跑时文案 `内核没在运行，测不到速度；先启动内核` |
| `/engine/node_delay` | `{"id":"<nodeId>"}` | 数字（毫秒） | 用**运行中的内核**测某个节点的真实延迟。只对「当前节点」或「某个启用策略组的成员」有效，否则 400：`「X」既不是当前节点，也不在任何启用的策略组里，内核里没有它的出站可测；先用首页把它设为当前节点` |
| `/node/node_delay_offline` | `{"id":"<nodeId>"}` | 数字（毫秒） | 起一个**临时内核**单测这个节点（S2 已接，见 `NodesView` 的「离线」按钮），耗时可达数十秒 |
| `/engine/engine_kinds` | `{}` | 数组 | 内核种类列表（`xray` / `sing-box` 及其展示名） |
| `/engine/engine_binaries` | `{}` | 数组 | 每种内核的路径、是否存在、是否可执行、版本（读不到时如实为空） |
| `/engine/engine_version` | `{"kind":"xray"}` | 字符串 | 单个内核的版本 |
| `/engine/engine_config_preview` | `{"kind":"xray","node_id":"<nodeId>"}` | 字符串 | **不会落盘**的配置预览（就是将要交给内核的那份文档） |

先读 `src-tauri/src/services/engine.rs`（`:128` `engine_kinds`、`:133` `engine_binaries`、`:141` `engine_version`、`:163` `engine_config_preview`、`:188` `proxy_latency`、`:209` `proxy_speed`、`:294` `node_delay`）与 `src-tauri/src/engine/mod.rs` 里 `EngineKind` / `EngineBinary` 的字段，**按实际 JSON 拼 DTO，不要照我这行字猜**。字段名以 core 的 serde 为准（多半是 snake_case，先跑一遍确认）。

## 二、界面

### 1. 节点页（`Views/NodesView.axaml` / `.axaml.cs`）

- 卡片上现在有两个延迟按钮，改成三个、名字说清区别：
  - `连通延迟`（TCP 探测，已有，走 `test_node_latency`）——只说明"这个地址通不通"。
  - `真实延迟`（走 `/engine/node_delay`）——**需要内核在跑**，且该节点必须是当前节点或在启用策略组里；失败照抄 core 原话。
  - `离线真实延迟`（走 `/node/node_delay_offline`）——自己起临时内核，慢，但不需要先启动内核。
- 三个按钮各带 `AutomationId`：`node-tcp-<节点id>`、`node-real-<节点id>`、`node-offline-<节点id>`（照 §83 的教训，**按节点 id 生成，不要常量**）。
- 卡片上那行「未测速 / 12 ms / 测不到」要能区分来源：TCP 结果显示成 `TCP 12 ms`，真实延迟显示 `真实 34 ms`，测不到显示 `测不到` 并把 core 的原话放进 tooltip（`ToolTip.Tip`）。
- 失败时不许显示 `0 ms`，不许显示上一次的数字。

### 2. 首页（`Views/HomeView.axaml` / `.axaml.cs`）

- 内核在跑时显示两个按钮：`测延迟`（`/engine/proxy_latency`）、`测带宽`（`/engine/proxy_speed`），各带 `AutomationId`：`home-latency`、`home-speed`。
- 结果显示在状态行下方：`延迟 45 ms` / `带宽 12.3 Mbps`（字节/秒 ÷ 125000）。内核没跑时按钮禁用，并在同一行写 core 会说的那句话（`内核没在运行，测不到真实延迟；先启动内核`）——**不要自己编别的说法**。
- 测完要重新读 `/status`，不要把旧数字留在屏幕上。

### 3. 设置页内核区块（`Views/SettingsView.axaml` / `.axaml.cs`）

- 读出 `/engine/engine_kinds` 与 `/engine/engine_binaries`，每种内核一行：名称、路径、`存在/不存在`、可执行性、版本（`/engine/engine_version` 拿，失败就写 core 的原话，不许写「未知」糊过去）。
- 加一个 `预览配置` 按钮（`AutomationId="engine-preview"`）与只读弹窗（`preview-text`、`preview-close`）：选当前内核 + 当前节点，调 `/engine/engine_config_preview`，把返回的文本原样贴出来（等宽字体、可滚动），弹窗标题写清「这是将要交给内核的配置，不会写入磁盘」。
- 节点为空或内核类型未知时按钮禁用并说明原因。

## 三、判据（Lead 在 cloudpc-test 核对）

1. `dotnet build desktop/XMatrix.Desktop/XMatrix.Desktop.csproj -c Release` 0 警告 0 错误；`dotnet publish -r win-x64 --self-contained true` 成功。
2. 内核**没跑**时点 `测延迟` / `测带宽`：按钮禁用或点了给出 core 原话，屏幕上不出现任何数字。
3. 内核没跑时节点卡片点 `真实延迟` → 显示 core 原话（`内核没在运行…`），不显示 0。
4. 内核起来后（seed 节点不可达也行）：`测延迟`/`测带宽`、`真实延迟` 要么给出数字，要么给出 core 的原话（例如 `connection refused` / `timed out`），**不许出现 0 ms 或空白**。
5. 设置页内核区块显示两种内核的真实路径与版本（云电脑上 `xray 26.10.31` / `sing-box 1.14.3`），不存在的如实写不存在。
6. `预览配置` 弹窗贴出完整 YAML/JSON（含 `outbounds` 或 `inbounds`），关掉后磁盘上没有新文件（`core` 的 `configs\` 目录时间戳不变）。
7. 三个节点按钮的 `AutomationId` 各自唯一（同页 3 个节点 → 各 3 个元素）。
8. 窗口仍完整在屏内（`1255×1080 @5,26`，屏 `1266×1192`）。

## 四、边界

- 只改 `desktop/**`；不动 `src-tauri/**`、不动五份 docs、不加 NuGet、不 commit。
- 测速是长耗时调用（`proxy_speed` 可能 30 s+）。必须走已有的慢通道（`CoreClient.SlowHttp()`），并且按钮在等待期间置灰、状态栏写「正在测速…」，结束后恢复。
- 交付 `D:/tmp/shots/P4S5-REPORT.md`：改动的文件与行数、build/publish 原始输出、每个通道的调用点 `文件:行`、8 条判据的自检情况、以及所有做不到或只能近似的地方（例如"真实延迟在 Xray 下 core 会拒绝，界面照抄原话"）。不许美化。
