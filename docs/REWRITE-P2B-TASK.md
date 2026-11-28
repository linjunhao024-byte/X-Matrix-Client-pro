# P2 切片 2 任务书：订阅、配置（profiles）、主题持久化

> 2026-11-29。切片 1 的壳、首页、节点页已推送（`a645942`，§71）。
> 这一片把「用户资产」两页做真：订阅（订阅行 = 一条 URI，能建、能删、能立刻拉节点）与配置（多份 store，能新建/改名/删除/切换，切换会重启内核）。

## 一、范围

1. **订阅页** `Views/SubscriptionsView.axaml(.cs)`
   - 列表：名称、地址（截断）、节点数、上次更新时间/错误、启用开关。
   - 操作：新建（弹出小表单：名称 + 地址）、删除（二次确认）、刷新单个、全部刷新。
   - 新建后**立刻刷新一次**（对应 Vue 侧 §62 修的「建完就有节点」），刷新中显示「正在拉取…」，失败把这行标错误并把 core 的原话显示出来。
   - 数据走通道：`GET /subscription/list_subscriptions`、`POST /subscription/create_subscription`、`POST /subscription/delete_subscription`、`POST /subscription/refresh_subscription`、`POST /subscription/refresh_due`。
2. **配置页** `Views/ProfilesView.axaml(.cs)`
   - 列表：名称、是否当前（标记「使用中」）、节点数。
   - 操作：新建（只问名字）、改名、删除（不能删当前那份，要如实提示）、切换（会重启内核：先确认，再调 `profile_switch`，完成后刷新状态栏）。
   - 数据：`POST /profile/profiles_list`、`create`、`rename`、`delete`、`switch`。**merge 编辑这一片不做**，页面上写「合并覆盖在切片 3」。
3. **主题持久化**：深色模式写进壳自己的 `%APPDATA%\com.xmatrix.client\shell-ui.json`（壳拥有的文件，不许碰 core 的 `store.json`），启动时读回。默认浅色。

## 二、判据（我验收用）

1. `dotnet build desktop/XMatrix.Desktop -c Release` 0 警告 0 错误；`dotnet publish` 成功。
2. 云电脑上（`D:/tmp/shots/p2-accept.sh` 的驱动我会改）：
   - 订阅页建一条 `http://127.0.0.1:9/sub`（连不上）→ 行出现，状态是错误，显示 core 的原话（不是「失败」两个字）。
   - 配置页新建 `P2-B` → 列表出现且不是当前；切换到 `P2-B` → 标记换行，底部状态栏/节点数跟着变；删 `P2-B` 失败（当前档）会如实报错。
   - 深色模式 → 关掉壳 → 重开，仍是深色。
3. 全部写入都走通道，壳里不出现 `store.json` 路径、不直接读文件。
4. 没有假开关：不能做的（比如 merge 编辑）写明在哪一片做。
5. 窄屏（内容区 ~300 DIP）不横向裁切；表单弹层能滚。

## 三、边界

- 只改 `desktop/`；不动 `src-tauri/`、`src/`、`docs/ACCEPTANCE.md`、`docs/HANDOVER.md`、`docs/HANDOFF-BRIEF.md`、`docs/REWRITE-PLAN.md`、`docs/REWRITE-P1-TASK.md`、`docs/REWRITE-P2-TASK.md`。
- 不新增 NuGet 依赖。
- 本机不许起内核、不许写系统代理注册表；不许把测试订阅指向真实外网。
- 不 commit、不 push。

## 四、参考

- `src/views/SubscriptionsView.vue`、`src/views/ProfilesView.vue`（信息层级、文案、空态）
- `desktop/XMatrix.Desktop/Views/NodesView.axaml`（列表 + 卡片 + 通道调用的既有写法）
- `desktop/XMatrix.Desktop/Services/CoreClient.cs`（已有 GET/POST 封装，按需加方法，不要改已有签名语义）
- `P1-REPORT.md` §2.3/§2.4（订阅与 profile 的入参字段名：`create_subscription{name,url}`、`profile_create{name}`、`profile_rename{id,name}`、`profile_delete{id}`、`profile_switch{id}`）
