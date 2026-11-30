# P4 切片 10 任务书：进程匹配的选择器 + 让路由动作真的指向策略组

> 只改 `desktop/**`（含 `desktop/XMatrix.Desktop.Tests/**`）。**第一条纪律：本机绝不许运行任何产品可执行文件**（`x-matrix.exe`、`XMatrix.Desktop.exe`、`xray.exe`、`sing-box.exe`、`cargo run`），本机只做 `dotnet build` / `dotnet publish` / `dotnet run --project desktop/XMatrix.Desktop.Tests`。真机联调由 Lead 在 cloud-pc-test 做。

## 一、要接的两个通道（core 侧已实现，全部 POST，响应是裸 JSON）

### 1. 进程表

```
POST /process/list_processes   正文 {}
→ [{"name":"chrome.exe","pids":[1204,3310]}, …]   按名字排序，同一 exe 的多个 pid 合并成一行
```

### 2. 策略组列表

```
POST /group/list_groups        正文 {}
→ [{"id":"group-…","name":"…","kind":"fallback","enabled":true,"members":[…],"selected":"…"}, …]
```

## 二、要做的界面

### A. 规则编辑里「进程名」这一类匹配要能选进程

- 先修一个既有缺陷：`desktop/XMatrix.Desktop/Models/RoutingRuleItem.cs` 的 `RoutingMatchers.All` 把这一类的 wire kind 写成了 `"process"`，而 core 的 `RuleMatcher::ProcessName` 在 `#[serde(rename_all = "snake_case")]` 下是 **`process_name`**（Tauri 版 `src/components/RuleEditor.vue:181` 也是 `process_name`）。照现在的写法，壳发出去的进程规则会被 core 当未知类型拒掉。改成 `("process_name", "进程", "chrome.exe")`。
- `matcher.kind = "process_name"`（wire 形状 `{"kind":"process_name","value":"chrome.exe"}`）时，编辑框右侧出现「选择进程」按钮（`AutomationId="rule-pick-process"`）。
- 点开是一个模态列表（`AutomationId="process-picker"`）：顶部一个搜索框（`process-filter`），下面每行「`chrome.exe` · 3 个进程」（`process-row-<序号>`），最多显示 200 行；底部「取消」（`process-cancel`）。
- 点一行就把它的 `name` 写进 `value` 并关窗。**列表读不到（core 返回错误）时要把 core 的原话显示出来，不许空列表假装「没有进程」。**
- 搜索按名字做大小写不敏感的子串匹配，纯本地过滤，不再打通道。

### B. 路由动作「策略组」不再是空

`RoutingRuleItem` 里 `group_id` 已经在（`Models/RoutingRuleItem.cs:69`），但界面从来不填它（`:61-62` 自己写着「本切片不动」）。要做：

- 动作下拉里选「策略组」时，出现一个组选择下拉（`AutomationId="rule-group"`），选项是 `/group/list_groups` 的 `name`（值用 `id`）。
- 保存时真发 `{"kind":"group","group_id":"<id>"}`；没有可选组时这条动作禁用，并写一句「还没有策略组，先去『策略组』页建一个」。
- 规则列表里显示动作时，把 `group_id` 翻成组名；组已经不存在了就显示 `组 <id>（已不存在）`，**不要静默显示「策略组」**。
- 组列表在页面打开时读一次；读失败就在动作区写 core 原话，并记住「这次没读到」不要拿空列表冒充。

### C. 别退步

- 现有 10 种 matcher 的类型/标签/提示不要改；已有 `upsert_rule`/`delete_rule`/`move_rule`/`toggle_rule`/`test_domain` 的行为不要变。
- 新控件全部用 `AutomationProperties.AutomationId`，名字按上面给的写死（列表行用序号）。
- 三语文案加进 `scripts/i18n-pairs.json` 与 `desktop/XMatrix.Desktop/Resources/i18n/*.json`（用 `desktop/tools/gen_i18n.py` 重新生成，不许手改生成物）。

## 三、验收判据（Lead 在真机核对）

1. `dotnet build desktop/XMatrix.Desktop/XMatrix.Desktop.csproj -c Release` **0 警告 0 错误**；`dotnet run --project desktop/XMatrix.Desktop.Tests` 全绿（现有 47 条 + 你新增的）。
2. 真机：`matcher=process_name` 时点「选择进程」→ 列表里能搜到 `explorer.exe` 这一行，点它之后 `value` 变成 `explorer.exe`。
3. 真机：建一条规则 `P10-PROC`（`process_name` = `explorer.exe`，动作直连）→ core `routing/list_rules` 里 `value` 一致。
4. 真机：先建一个策略组（`P10-GROUP`），再建一条规则动作为该组 → core 里 `{"kind":"group","group_id":"group-…"}`；列表界面显示组名。
5. 真机：把那个策略组删掉，刷新路由页 → 该规则显示 `组 group-…（已不存在）`，不崩、不改写数据。
6. 真机：非「进程名」的 matcher 不出现「选择进程」按钮；「策略组」动作在组列表为空时禁用并给提示。

## 四、边界

- 只改 `desktop/**`；不动 `src-tauri/**`、`scripts/**`（`i18n-pairs.json` 允许追加键）、五份 Lead 文档。
- 不加 NuGet 包；不做 `git commit`。
- 交付 `D:/tmp/shots/S10-REPORT.md`：改了哪些文件（行数）、新增/改了哪些 AutomationId、两条 build/test 原始行、每条判据的自检方式、所有做不到或只能近似的地方（不许美化）。