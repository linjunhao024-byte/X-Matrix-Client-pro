# P4 切片 12 任务书：托盘节点子菜单 + 关于页诊断包

> 只改 `desktop/**` 与 `scripts/i18n-pairs.json`（字典由 `desktop/tools/gen_i18n.py` 生成）。
> **第一条纪律：本机绝不许运行任何产品可执行文件**（`x-matrix.exe`、`XMatrix.Desktop.exe`、`xray.exe`、`sing-box.exe`、`dotnet run` 起壳），本机只做 `dotnet build -c Release`、`dotnet run --project desktop/XMatrix.Desktop.Tests`、`gen_i18n.py --check`。真机由 Lead 在 cloudpc-test 做。

## 一、托盘：节点子菜单

现状：`desktop/XMatrix.Desktop/Services/TrayService.cs` 只有四项（显示 / 启动内核 / 停止内核 / 退出）。

要做：

1. 托盘菜单新增一个「节点」分组，列出 core `/node/list_nodes` 的前 10 个节点（名称；当前 `/status.node_id` 那个打勾用 `RadioMenuItem` 或 `ToggleMenuItem` 的 `IsChecked`），超过 10 个时加一项「还有 N 个…」点了打开主窗口的节点页。
2. 点某个节点 → 与节点页「启动」同样的语义：`POST /settings/save_settings`（整份设置，只改 `last_node_id`）→ 若内核在跑，再 `POST /engine/engine_apply {"kind":<当前>/"nodeId":<新>}`；完全成功才更新托盘勾选；失败要在托盘里可见（菜单项旁边显示错误，或写 `shell.log` 并在窗口可见时 `ShowLinkError` 同类提示）。
3. 节点列表来自 core，**不许**自己缓存成第二份真相：每次打开托盘菜单重新拉一次（拿不到就显示「拿不到节点列表：<core 原话>」并禁用节点分组）。
4. 托盘心跳轮询里若发现 `/status.node_id` 变了（用户在界面里切了节点），勾选要跟着变。

## 二、关于页：导出诊断包

1. 关于页新增「导出诊断包…」按钮（`AutomationId="about-diagnostics"`），点击后走 `StorageProvider.SaveFilePickerAsync` 让用户选 `.zip` 路径。
2. 包内容（小写文件名，目录结构如下）：
   - `version.txt`：`app_info` 的原文 JSON + `check_update` 的 `current/latest/has_update` + 导出时间（本地时区 ISO 8601）。
   - `settings.json`：`/settings/get_settings` 的 JSON，但把 `webdav_url`、`webdav_username`、`dns_servers` 里的私密串保留原值；**不含任何密码**（core 的 `get_settings` 本来就不返回 `webdav_password`，请核实并写进注释）。
   - `nodes.txt`：每个节点一行 `name\tprotocol\tserver:port`（不含 uuid/密码/公钥）。
   - `logs/xray.log`、`logs/sing-box.log`、`logs/core.out.log`：存在就带上各自的**末 200 行**（每条截到 500 字符），不存在就在压缩包里留一个同名空文件并写一行「没有这个文件」。
   - `shell.log`：同规则（末 200 行）。
   - `README.txt`：一句话说明这是给人排查用的，已删掉凭据；以及每项来源。
3. 生成用 `System.IO.Compression.ZipArchive`（.NET 内置，不加 NuGet），UTF-8 文件名。
4. 成功 → notice「已导出诊断包：<路径>（<字节数> 字节）」；失败 → 原话。
5. 按钮在 core 未连接时禁用（拿不到设置就没意义）。

## 三、验收判据（Lead 在 cloudpc-test）

1. `dotnet build -c Release` 0 警告 0 错误；`dotnet run --project desktop/XMatrix.Desktop.Tests` 全绿（你需要为新逻辑加单测：诊断包内容清单、密码/凭据绝不进包、托盘节点菜单上限 10 与「还有 N 个」）。
2. `gen_i18n.py --check` 干净；新文案进 `scripts/i18n-pairs.json`（中/英/繁三语）。
3. 托盘里能看到节点分组与 10 项上限；点一个节点后 `/status.node_id` 变、内核 PID 变（内核在跑时）。
4. 拿不到节点时分组显示原话并禁用。
5. 关于页导出诊断包 → 文件落地、`unzip -l` 清单与任务书一致、`grep -r "password\|uuid\|pbk" 包内容` 无命中（大小写不敏感）。
6. 全程 `ProxyEnable` 不变。

## 四、边界

- 只改 `desktop/**` 与 `scripts/i18n-pairs.json`；不动 `docs/**`、`src-tauri/**`；不加 NuGet；不 commit。
- 交付 `D:/tmp/shots/P4S12-REPORT.md`：改了哪些文件与行数、每条判据的自检方式、做不到的地方（不许美化）。