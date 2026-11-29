# P4 切片 4 任务书：导出链接 / 二维码（Avalonia 壳）

> 只改 `desktop/**`（允许新增 `desktop/tools/**` 里的 Python 工具）。
> **第一条纪律：本机绝不许运行任何产品可执行文件**（`x-matrix.exe`、`XMatrix.Desktop.exe`、`xray.exe`、`sing-box.exe`），也不许 `dotnet run`；本机只做 `dotnet build` / `dotnet publish`（用 `D:\CODE.config\dotnet\dotnet.exe`）。真机由 Lead 在 cloudpc-test 做。
> 第二条：通道都是 `POST /<module>/<command>`，错误 `{"error":{"code","message"}}`，`message` 原话照抄显示。

## 一、通道

| 通道 | 入参 | 返回 |
|---|---|---|
| `/node/export_node_links` | `{"ids":["<id>", …]}` | **纯文本**，一行一个分享链接（`vless://…`），`\n` 分隔 |

空数组 → 400 `没有选中任何节点`；某个 id 不存在 → 404 `节点 <id> 不存在`。两种情况都原话显示。

## 二、界面要求

### 1. 导出链接

- 节点页卡片行内加「链接」（`AutomationId` = `node-link`，第 N 张卡片就是第 N 个同名元素）；工具栏在已有勾选时启用「导出勾选」（`node-export`，调用时把勾选的 id 传过去）。
- 弹出对话框（复用三层模态样式）：
  - 只读多行文本框显示返回的全部链接（`link-text`）；
  - 「复制」（`link-copy`）把整段放进剪贴板（Avalonia `TopLevel.Clipboard.SetTextAsync`），成功给一句「已复制 N 条链接。」；
  - 「关闭」（`link-close`）。
- 失败：把 core 的 `message` 原话显示（`link-error`）。

### 2. 二维码

- 卡片行内「二维码」（`AutomationId` = `node-qr`）。
- 单节点导出链接 → 用**自己实现的** QR 编码器把这条链接画成二维码（见第三节），弹窗显示：二维码图形（边长按窗口自适应，不小于 180 px）、下面一行链接文本（可选复制）、「关闭」（`qr-close`）。
- 节点是 QUIC（`hysteria2`/`tuic`）等 core 明确拒绝导出的情况：**照抄 core 原话**，不要画二维码。

### 3. QR 编码器（重点）

- 新文件 `desktop/XMatrix.Desktop/Services/QrCode.cs`：**字节模式**（UTF-8），**纠错等级 M**，版本自适应（1–40 取能装下的最小版本），**掩码按规范用罚分选**（四条 penalty 规则都要实现），输出 `bool[,]` 或 `byte[,]` 模块矩阵（含 quiet zone 由界面加 4 模块）。
- 允许参考公开的算法描述（Nayuki / ISO 18004 摘要），**但代码要自己写清楚、要有注释说明每一步在算什么**；不许引 NuGet 包。
- 为了能核对：给 `Program.cs` 加一个开发用开关 `--qr-dump "<文本>"`：不走 UI、不起 core，把矩阵按行打印成 `0`/`1` 字符串（每行一个 `\n`），然后退出（返回码 0）。**这个开关只是打印，不许做任何别的动作。**

## 三、验收判据（Lead 核对）

1. `dotnet build desktop/XMatrix.Desktop -c Release` 0 警告 0 错误；`dotnet publish` 成功。
2. `XMatrix.Desktop.exe --qr-dump "<文本>"` 的输出与参考实现**逐位相同**（Lead 用 Python `segno` 生成同样的矩阵来比；三组文本：一条真实 vless 链接、一段 200 字中文、一段 800 字符长串）。
3. 真机：节点卡片点「二维码」→ 弹窗出现二维码与链接，截图可辨；QUIC 节点（种子里的 `hysteria2`）点二维码 → 显示 core 原话、不画码。
4. 真机：点「链接」→ 弹窗里正好 N 行链接，首行以 `vless://` 开头。
5. 真机：勾选两个节点点「导出勾选」→ 两行链接。
6. 真机：点「复制」→ 剪贴板内容与文本框一致（用 `Get-Clipboard` 读回核对），并出现「已复制 N 条链接。」。
7. 空勾选时「导出勾选」是禁用的（`IsEnabled=false`）。

## 四、边界

- 只改 `desktop/**`；不动 `src-tauri/**`、`src/**`、`scripts/**`、`docs/**`；不加 NuGet 包；不要 git commit。
- 不做「扫码导入」（P4 之外）、不做批量二维码网格、不做二维码图片保存。
- 交付 `D:/tmp/shots/P4S4-REPORT.md`：改了哪些文件（行数）、build/publish 原始行、QR 编码器的实现要点（版本选择、纠错、掩码罚分）、`--qr-dump` 用法、7 条判据自检方式、以及做不到或只能近似的地方（诚实写，包括「二维码没有被真实设备扫过」这类事实）。
