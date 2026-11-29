# P2 切片 4 任务书：I-07 收口 + 策略组页 + 连接页 + 日志页

> 只改 `desktop/`。不动 `src-tauri/`、`src/`、四份 Lead 文档、`docs/ISSUES.md`（`desktop/README.md` 可改）。不要 commit。
> 通道形状**以 core 为准**：先读 `src-tauri/src/services/{group,engine}.rs` 的入参结构和 `src/services/bindings.ts` 的返回类型，别信本任务书的字段名（上一片任务书就错了三处）。

## 0. 先修 I-07（会影响所有页面，必须第一件做，且要给出「为什么」）

现象：837×720 窗口（屏幕 844×795）下，订阅/配置/路由/规则集四页的 notice 条、空态文字、卡片右圆角被窗口右沿切掉；首页与节点页已由 `Converters/ClampWidthConverter.cs` 修好。UIA 的 `BoundingRectangle` 在被裁剪的控件上报裁剪后的矩形，所以**「没有元素越界」不能证明没被裁**——必须用肉眼截图 + 「页面根控件的实际宽度 vs 窗口客户区宽度」两个量对齐来判断。

要求：
1. 找出根因（怀疑方向：窗口按 562 DIP 布局，而页面根 Grid 的测量宽度更宽；`PageHost` 在 `MainWindow.axaml:172`）。给出你实测的数字（`Bounds.Width`、`PageHost.Bounds.Width`、窗口 `GetWindowRect`、`GetSystemMetrics`）。
2. 用最小改动让四页都按真实客户区宽度排版；不许 `ClipToBounds` 掩盖。
3. 证据：四页各一张 837×720 截图，notice 条与空态文字完整、卡片右圆角可见；并打印上述四个数字证明「页面宽度 = 客户区宽度」。
4. 把结论与四条数字写进 `desktop/README.md` 的「窄窗布局约定」一节。

## 1. 策略组页（`/group/*`）

通道（形状以 `src-tauri/src/services/group.rs` 为准）：
- `POST /group/list_groups` → 组列表（含成员、策略、当前选中）
- `POST /group/upsert_group`（新建/改名/改成员）
- `POST /group/toggle_group {id}`
- `POST /group/delete_group {id}`
- `POST /group/select_group_member {id, nodeId}`
- `POST /engine/group_delay {id}`（探活该组所有成员的延迟；单条失败要显示哪一条失败）

界面：组卡片（名字、策略「回退 fallback / 负载 balance」、启用开关、成员列表带「当前」标记与延迟、点成员即切换、改名/删除、刷新延迟）。没有组时给空态并说明「策略组只在 sing-box 内核下生效；Xray 下显示为静态副本」（这句是产品事实，见 `docs/ACCEPTANCE.md` §52）。

## 2. 连接页（`/engine/traffic_*` 与 `/engine/close_connection(s)`）

- `POST /engine/traffic_sample`（一次采样：上行/下行速率、活跃连接）
- `POST /engine/traffic_history`（历史点，画一条简单折线或至少给最近 N 条数值）
- `POST /engine/traffic_clear_history`
- `POST /engine/close_connection {id}` / `POST /engine/close_connections`
- 内核没跑时这些会返回 500 `engine`——**照原话显示**，不要显示「0 字节」冒充正常。
- 界面：顶部上行/下行速率与总量；连接表（主机/目标/规则/链/时长/上/下）；「断开这条」；「清空历史」；每 2 秒轮询一次，页面不可见时停表（学 `src/stores/lite.ts` 的停表思路）。

## 3. 日志页（`/engine/engine_log_*`）

- `POST /engine/engine_log_tail`（读尾部 N 行）/ `engine_log_delta`（增量）/ `engine_log_clear`
- 界面：等宽字体文本区、自动滚到底（用户往上翻时暂停跟随并显示「已暂停跟随」按钮）、`清空日志` 走确认框、顶部显示日志文件路径（服务模式下是 `%ProgramData%\X-Matrix\xray.log`，见 §61）。
- 轮询 1–2 秒；内核与服务都没跑时说明「还没有日志」。

## 验收（自检，给证据）

1. `dotnet build desktop/XMatrix.Desktop -c Release` 0 警告 0 错误；`dotnet publish … -r win-x64 --self-contained -o /d/tmp/p2dpub` 成功。
2. I-07：四页 837×720 截图 + 四个宽度数字。
3. 策略组：建一个回退组、切成员、停用、删除（各给界面文本 + core JSON）。
4. 连接页：内核没跑时显示 core 原话；`traffic_sample` 的真实返回也打印出来。
5. 日志页：点「刷新」能看到行数变化；`清空日志` 后为 0 行。
6. `desktop/README.md` 补四节（窄窗结论、策略组字段表、连接字段表、日志字段表）。

## 禁区

- 不引新 NuGet；csproj 不出现 `..\..\src-tauri`。
- 本机不起内核、不写系统代理。
- 不改 core 路由与字段名；发现与任务书不符，照 core 实现并在报告里列出。
- 不 commit、不推送。
