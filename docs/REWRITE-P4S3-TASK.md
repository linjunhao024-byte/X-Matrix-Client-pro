# P4 切片 3 任务书：节点导入（粘贴 / 剪贴板 / 文件 → 预览 → 真的写进去）

> 只改 `desktop/**`。
> **第一条纪律：本机绝不许运行任何产品可执行文件**（`x-matrix.exe`、`XMatrix.Desktop.exe`、`xray.exe`、`sing-box.exe`），也不许 `dotnet run` 起壳联调；本机只做 `dotnet build` / `dotnet publish`。真机联调由 Lead 在 cloudpc-test 做。
> 第二条：通道都是 `POST /<module>/<command>`，响应是裸 JSON，错误是 `{"error":{"code","message"}}`——`message` 照抄显示，不许改写。

## 一、两个通道

| 通道 | 入参 | 返回 |
|---|---|---|
| `/import/import_preview` | `{"text": "<整段文本>"}` | `{"nodes":[…],"skipped":["…"],"groups":["…"],"rules":["…"]}` |
| `/import/import_nodes` | `{"text": "<同一段文本>"}` | `{"imported":N,"duplicates":N,"groups":N,"rules":N,"skipped":["…"],"nodes":[<Node>…]}` |

`text` 可以是：一行一个分享链接（`vless://`、`vmess://`、`ss://`、`trojan://`、`hysteria2://`、`tuic://`），或整份 Clash / sing-box 配置（YAML/JSON）。core 自己判断，界面**不要**猜格式。

`ImportPreview.nodes` 已经是完整 `Node`（含 `id`）；`groups` 只是组的**名字**列表；`rules` 是给人读的整行字符串。

## 二、界面要求

1. 节点页工具栏原来的「导入」按钮打开一个**导入对话框**（三层模态那套已有样式，复用它）：
   - 一个大文本框（多行，`TextBox` + `AcceptsReturn`，给 `AutomationId` = `import-text`）；
   - 「从剪贴板粘贴」（`import-paste`）：读系统剪贴板填进文本框（用 Avalonia 的 `TopLevel.Clipboard`，**不要**用浏览器 API）；
   - 「选择文件…」（`import-file`）：Avalonia `StorageProvider.OpenFilePickerAsync`，读 UTF-8 文本填进文本框；读不了就把异常原话显示出来；
   - 「预览」（`import-preview`）、「确认导入」（`import-confirm`，预览成功后才可用）、「取消」（`import-cancel`）。
2. 预览区（`import-preview-box`）显示四行：可导入 N 个节点 / 跳过 N 行（逐行列出）/ 组 N 个（列出名字）/ 规则 N 条（逐条列出）。**空的时候写「没有解析出节点」并把 skipped 的原文列出来**，不许只显示 0。
3. 确认导入后：显示一句结果，例如「导入了 3 个节点，跳过 1 个已存在的，新增 2 个策略组、5 条规则。」（按 `imported/duplicates/groups/rules` 实际值拼），关掉对话框，用返回的 `nodes` 重画节点页。
4. 失败时把 core 的 `message` 原样放在对话框里（`import-error`），不许自己编。
5. 所有控件带 `AutomationId`（前缀 `import-`，名字见上）。

## 三、验收判据（Lead 在 cloudpc-test 核对）

1. `dotnet build desktop/XMatrix.Desktop -c Release` 0 警告 0 错误；`dotnet publish` 成功。
2. 文本框贴进两条分享链接（一条 `vless://` 合法、一行 `这不是链接`）→ 预览显示「可导入 1 个节点」且跳过行里出现那行原文。
3. 确认导入 → 节点页多一个节点，`store.json` 里有它（名字来自链接里的 fragment）。
4. 再贴同一段并确认 → 结果是「导入 0 个，跳过 1 个已存在的」，节点数不再增加（这条是 `duplicates` 的真实行为）。
5. 贴一整份 Clash YAML（含 2 个 proxy、1 个 proxy-group、1 条 rules）→ 预览显示节点 2、组 1、规则 1；确认后 `store.json` 的 `groups` 与 `rules` 各多一条。
6. 贴完全无法解析的文本（如 `hello world`）→ 预览写「没有解析出节点」，且不出现「确认导入」可点状态；点确认不会写任何东西。
7. 对话框在 800 px 宽窗口下不被裁（文本框、四个按钮、预览区都可见）。

## 四、边界

- 只改 `desktop/**`；不动 `src-tauri/**`、`src/**`、`scripts/**`、五份 docs。
- 不加 NuGet 包；不要 git commit。
- 不做订阅页的「导入订阅」（那是 S6），不做二维码/导出（S4）。
- 交付 `D:/tmp/shots/P4S3-REPORT.md`：改了哪些文件（行数）、build/publish 原始行、两个通道的调用点、7 条判据的自检方式、以及所有做不到或只能近似的地方（诚实写）。
