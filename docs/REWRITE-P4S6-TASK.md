# P4 切片 6 任务书：订阅编辑（名称 / 地址 / 改名前缀 / 包含排除 / 启用 / 间隔 / 流量）

> 只改 `desktop/**`。**第一条纪律：本机绝不许运行任何产品可执行文件**（`x-matrix.exe`、`XMatrix.Desktop.exe`、`xray.exe`、`sing-box.exe`、`dotnet run`），本机只做 `dotnet build` / `dotnet publish`。真机联调由 Lead 在 cloudpc-test 做。

## 一、通道

| 通道 | 入参 | 返回 |
|---|---|---|
| `/subscription/upsert_subscription` | `{"subscription": { …整个 Subscription… }}` | 订阅数组 |
| `/subscription/refresh_due` | `{}` | 到期源的刷新结果数组（可能是空数组） |

`Subscription` 的字段（`src-tauri/src/domain/subscription.rs:18`，serde 用 snake_case）：
`id`、`name`、`url`、`rename_prefix`、`include`、`exclude`、`enabled`、`update_interval_minutes`（0 = 只在手动时刷新）、`updated_at_ms`、`node_count`、`last_error`、`traffic_used`、`traffic_total`、`expires_at_ms`。

**`upsert_subscription` 是整条替换**：不认识的字段不许丢。做法是先拿列表里的原对象、只改用户改的那几项、再整条发回去。`id` 必须原样带回。

## 二、界面（`Views/SubscriptionsView.axaml` / `.axaml.cs`）

1. 每行加「编辑」按钮（`AutomationId="sub-edit-<订阅id>"`，按 id 生成），打开与「新建」共用的模态：
   - 名称 `sub-name`、地址 `sub-url`（新建时必填）；
   - 改名前缀 `sub-rename-prefix`（空 = 不改名，说明文字写清"只在名字前面加一次，不会叠加"）；
   - 包含正则 `sub-include`、排除正则 `sub-exclude`（空 = 不过滤；说明"排除优先于包含"）；
   - 更新间隔（分钟）`sub-interval`（0 = 只在手动时刷新）；
   - 启用开关 `sub-enabled`。
   - 保存 `sub-save` / 取消 `sub-cancel` / 错误行 `sub-error`。
2. 每行显示：名称、地址（截断显示、完整放 tooltip）、节点数、上次更新（`updated_at_ms` 有则显示相对时间如"3 分钟前"，没有显示"从未更新"）、最近错误（`last_error` 非空则红字原话）。
3. 流量与到期：`traffic_total` 有值就显示「已用 X / 共 Y · 到期 Z」（字节按 GB/MB 换算、时间按本地日期）；三个字段都没有就写「这个源没报流量信息」，**不许编造或显示 0**。
4. 工具栏加「检查到期」按钮 `sub-refresh-due`：调 `/subscription/refresh_due`，把返回数组逐条写成 `「名字」更新了 N 个节点` / `「名字」失败：<core 原话>`；返回空数组时写「没有到期的订阅」。
5. 停用的订阅在行上要有明显标识（`已停用` 徽章），且说明"停用后不再自动刷新，也不进内核"。

## 三、判据（Lead 在 cloudpc-test 核对）

1. `dotnet build -c Release` 0 警告 0 错误；`dotnet publish -r win-x64 --self-contained` 成功。
2. 种子里的订阅改名 + 改间隔（改 `update_interval_minutes` 到 60）→ 保存后 `store.json` 里这两个字段变了，其它字段（id/url/rename_prefix/include/exclude/enabled/node_count）**一个没丢**。
3. 改 `rename_prefix` 为 `机场A · ` → 保存 → store 里是 `机场A · `（前缀原样，包括那个中点与空格）。
4. 填一个非法正则（如 `[`）→ 前端拦住或 core 原话显示，**不写盘**（store 不变）。
5. 停用开关 → store `enabled:false`，行上出现「已停用」。
6. 「检查到期」：没有到期源时写「没有到期的订阅」；有到期源时逐条写结果（失败写 core 原话）。
7. 流量行：`traffic_total` 为 null 时写「这个源没报流量信息」，不出现 `0 GB`。
8. 窗口仍完整在屏内（`1255×1080 @5,26`）。

## 四、边界

- 只改 `desktop/**`；不动 `src-tauri/**`、`docs/**`、`scripts/**`；不加 NuGet；不 commit。
- 不许自己发 HTTP（订阅地址由 core 去拉），壳只调通道。
- 交付 `D:/tmp/shots/P4S6-REPORT.md`：改动文件与行数、build/publish 原文、每个通道调用点 `文件:行`、8 条判据的自检情况、以及所有做不到的地方（例如"整条 replacement 会让 core 重新校验 url"这种）。不许美化。
