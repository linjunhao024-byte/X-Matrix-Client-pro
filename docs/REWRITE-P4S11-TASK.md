# P4 切片 11 任务书：日志页与连接页补齐（筛选 / 复制 / 排序 / 导出）

> 只改 `desktop/**` 与 `scripts/i18n-pairs.json`（生成物用 `python desktop/tools/gen_i18n.py` 重生成）。
> **第一条纪律：本机绝不许运行任何产品可执行文件**（`x-matrix.exe`、`XMatrix.Desktop.exe`、`xray.exe`、`sing-box.exe`、`dotnet run` 桌面壳、`cargo run`）。本机只允许 `dotnet build` / `dotnet run --project desktop/XMatrix.Desktop.Tests` / `python desktop/tools/gen_i18n.py`。

## 背景

Avalonia 壳的「日志」与「连接」两页现在只是「能看」，Tauri 版（`src/views/LogsView.vue`、`src/views/ConnectionsView.vue`）有的日常动作缺了：
日志缺筛选、缺复制、缺来源切换；连接缺搜索、缺排序、缺导出。另外这两页里有些 `AutomationId` 是常量，落在 `ItemsControl` 里会被 UIA 折叠成一个（I-12），自动化点不到第二行。

## 要做的事

### A. 日志页（`Views/LogsView.axaml(.cs)`）

对齐 Tauri 版的行为，用 core 的两条通道（`/engine/engine_log_tail`、`/engine/engine_log_delta`、`/engine/engine_log_clear`，注意 `LogDelta.size` 是**字节游标**、`reset=true` 表示文件变短要重读）：

1. 来源切换：`xray` / `sing-box` 两个页签（`logs-kind-xray` / `logs-kind-singbox`），切换即换文件重读（游标归零）。
2. 筛选框（`logs-filter`）：只在壳侧按子串过滤（大小写不敏感），不重新请求；筛选后行数写「显示 M / 共 N 行」。
3. 「复制」（`logs-copy`）：把**当前可见**的行按原样拼起来写进剪贴板（用 `TopLevel.Clipboard`，与 `Services/Clipboard`/Tauri 版一致），完成后按钮文字临时变「已复制」。
4. 「清空」（`logs-clear`，已有则复用）：清完 `tail` 返回空串、行数归 0。
5. 「跟随」（已有则复用）：开时滚到底，关时不打扰用户滚动；筛选生效时也保持这个语义。
6. 行上限：内存里最多 3000 行（超出丢最旧的），与 Tauri 版一致；超出时在计数里说明。

### B. 连接页（`Views/TrafficPage.axaml(.cs)`，必要时改名/新建 `ConnectionsView`）

数据来自 `traffic_sample.connections`（`TrafficItem`）。要补：

1. 搜索框（`conn-search`）：按 host / process / 规则名子串过滤（壳侧，不打通道）。
2. 视图切换（`conn-mode-all` / `conn-mode-grouped`）：`全部` 逐条、`按域名` 聚合成一行（显示条数、上下行合计）。
3. 排序（`conn-sort`，ComboBox）：`开始时间` / `下载` / `上传` / `域名` 四种，默认开始时间倒序。
4. 「导出 CSV」（`conn-export`）：用 `StorageProvider.SaveFilePickerAsync` 让用户选路径，写 UTF-8（带 BOM，Excel 中文不乱码）的 `表头 + 每个可见连接一行`；成功/失败都用一句中文说清楚（失败贴异常原话）。**不允许**在没有可见行时可用。
5. 计数写「M 条连接（共 N 条）」。

### C. 顺手修 I-12 的残留与 I-13

- 这两页（以及你动到的其它 `ItemsControl`/`ListBox`）里，行内按钮/勾选控件的 `AutomationId` **必须按行主键生成**（例如 `conn-row-<id>`），不要用常量。已有的 `group-*`/`rule-*`/`sub-*`/`node-*` 已是主键式，别改它们。
- 日志行文本块加 `logs-line-<n>`（n 为显示序号），让自动化能数行。

### D. 三语

新增文案先进 `scripts/i18n-pairs.json`（四条 `[key, 简体, English, 繁體]`），再 `python desktop/tools/gen_i18n.py` 生成三份。**页面正文允许仍硬编码中文**（S13 才全量翻），但新控件必须有键。

## 验收（Lead 在 cloudpc-test 上跑）

1. `dotnet build desktop/XMatrix.Desktop/XMatrix.Desktop.csproj -c Release` 0 警告 0 错误；`dotnet run --project desktop/XMatrix.Desktop.Tests` 全绿（现有 70 条不许红）。
2. 日志页：写 5 行到 `%APPDATA%\com.xmatrix.client\logs\xray.log` → 刷新显示 5 行 → 筛选 `line` 只剩含它的行且计数「显示 M / 共 N 行」→ 「复制」后剪贴板内容与可见行一致 → 「清空」后 0 行 → 切到 sing-box 页签显示该文件（可为空）。
3. 连接页：无连接时「导出」禁用；有连接（可用种子/假数据或真实内核）时搜索、两种视图、四种排序各给出不同结果；导出后用 `type` 读回 CSV：首行表头、行数 = 可见条数、中文不乱码。

## 边界

- 不加 NuGet；不动 `src-tauri/**`；不动五份 Lead 文档（`docs/ACCEPTANCE.md`、`docs/HANDOVER.md`、`docs/HANDOFF-BRIEF.md`、`docs/REWRITE-PLAN.md`、`docs/ISSUES.md`）；不 `git commit`。
- 交付 `D:/tmp/shots/S11-REPORT.md`：改了什么（文件行数）、新增/改动 AutomationId 表、每条验收的自检方式、**做不到/只能近似的地方**（不许美化）。