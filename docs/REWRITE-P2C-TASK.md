# P2 切片 3 任务书：修 I-06 + 路由页 + 规则集页 + 配置页的合并覆盖

> 只改 `desktop/`。不要动 `src-tauri/`、`src/`、`docs/`（`desktop/README.md` 除外）、四份 Lead 文档（`docs/ACCEPTANCE.md`、`docs/HANDOVER.md`、`docs/REWRITE-PLAN.md`、`docs/HANDOFF-BRIEF.md`）、`docs/ISSUES.md`。不要 commit。
> core 的 HTTP 通道已经齐了（91 条路由，`POST /<module>/<command>`），本片只写壳。

## 0. 先修 I-06（会影响后面每一页，必须第一件做）

`docs/ISSUES.md` 的 I-06：837×720 物理（150% 缩放，≈520 DIP）时，带 `ListBox` 的订阅/配置页整页按比视口更宽的宽度测量，notice 条、卡片、弹窗画到窗口右沿之外。

要求：
1. 用最小改动把「列表页横向溢出」修掉，让**文字按视口换行、弹窗不超出窗口**；
2. 不要靠 `ClipToBounds` 掩盖——裁掉的内容等于看不见；
3. 修完给证据：把窗口改窄到 520 DIP 宽（`Width=680` + 150% 缩放即等效），首页/订阅/配置/节点四页各截一张，notice 条与卡片文字完整可见、无横向裁切；
4. 在 `desktop/README.md` 写一段「窄窗布局约定」：页面根用 `ScrollViewer` + `Grid`（`*` 列，不写死宽度），卡片内部文字区域不用 `HorizontalAlignment="Stretch"` 配 `MaxWidth`（那会居中/溢出），工具栏用 `WrapPanel`。

## 1. 路由页（`routing`，6 条命令）

通道：
- `POST /routing/list_rules`（无参）→ `{"rules":[…]}`，顺序即优先级（index 0 最先匹配）
- `POST /routing/upsert_rule {"rule":{…}}`（body 的 `rule` 就是整条规则；新增时 `id` 为空/缺省）
- `POST /routing/delete_rule {"id":"…"}`
- `POST /routing/move_rule {"id":"…","delta":-1|1}`
- `POST /routing/toggle_rule {"id":"…"}`
- `POST /routing/test_domain {"domain":"a.example.org"}` → `{"action":{"kind":"direct"|"proxy"|…},"rule":"<命中规则名或空>","skipped":0}`

规则数据结构（serde `#[serde(rename_all="snake_case", tag="kind")]`）——**这是最容易写错的地方，照抄**：

```jsonc
// matcher（kind 用 snake_case）
{"kind":"domain","value":"example.com"}
{"kind":"domain_suffix","value":"example.com"}
{"kind":"domain_keyword","value":"ads"}
{"kind":"domain_regex","value":"^ad[0-9]+\\."}
{"kind":"ip_cidr","value":"10.0.0.0/8"}
{"kind":"geosite","value":"cn"}
{"kind":"geoip","value":"cn"}
{"kind":"process","value":"chrome.exe"}
{"kind":"port","value":443}
// action（kind 用 kebab-case）
{"kind":"direct"}
{"kind":"block"}
{"kind":"proxy"}
{"kind":"proxy-group","group":"g-load"}   // 具体字段名以 core 为准；先只暴露 direct/block/proxy 三种
```

界面要求：
- 列表：每行显示序号（优先级）、命中条件（人话，如「域名后缀 example.com」）、动作（直连/拦截/代理）、启用开关、上移/下移/编辑/删除。
- 「新建规则」：条件类型下拉（上面 9 种）+ 值输入；动作三选一。保存走 `upsert_rule`。
- 「往上一条/往下一条」走 `move_rule`（按钮在第一行为灰或点了给提示，不要静默失败）。
- 「试一个域名」：一个输入框 + 按钮，结果原话展示（命中哪条规则 / 直连 / 代理）。
- 任何失败都把 core 的 `message` 原样显示（不要自己编「操作失败」）。

## 2. 规则集页（`ruleset`，9 条命令）

通道：
- `POST /ruleset/list_rule_sets`（无参）→ `{"rule_sets":[{id,name,url,enabled,entry_count,updated_at_ms,…}]}`
- `POST /ruleset/create_rule_set {"name":"…","url":"…"}` —— **`url` 必填**，空串 = 本地集（不下载）
- `POST /ruleset/upsert_rule_set {"rule_set":{…}}`
- `POST /ruleset/toggle_rule_set {"id":"…"}`
- `POST /ruleset/delete_rule_set {"id":"…"}`
- `POST /ruleset/set_rule_set_text {"id":"…","text":"…"}`（本地集正文）
- `POST /ruleset/refresh_rule_set {"id":"…"}`（远端集重新拉取）
- `POST /ruleset/geo_assets`（无参）→ 6 条 `{name,path,exists,bytes?}`
- `POST /ruleset/update_geo_assets`（无参，**会下 MB 级数据、超时 180s**）

界面要求：列表（名字、来源「本地/URL」、条数、启用开关、刷新/编辑正文/删除）、新建（name + url，url 留空即本地集并说明）、本地集正文编辑弹窗（`set_rule_set_text`）、geosite/geoip 资产区（6 行 + `exists` 状态 + 「更新资产」按钮，**点之前明确写「会下载几十 MB，可能几分钟」**）。`update_geo_assets` 要显示进行中状态（不能点两次）。

## 3. 配置页加「合并覆盖」

`POST /profile/profile_merge_set {"id":"…","text":"<yaml 文本>"}` → 200；读回字段叫 `merge`（`profiles_list` 每条里有 `merge`）。
要求：配置卡片上「合并覆盖：无/有（N 行）」+ 一个编辑弹窗（多行文本框、等宽字体），保存后回显；明确写「这不是 JSON，是 YAML 片段，会并到内核配置顶层」。

## 验收（自检，全部给出证据）

1. `dotnet build desktop/XMatrix.Desktop -c Release` → 0 警告 0 错误；`dotnet publish … -r win-x64 --self-contained -o /d/tmp/p2cpub` 成功。
2. 窄窗四页截图（见 §0）。
3. 路由页：新建一条「域名后缀 example.com → 直连」→ 出现在列表 → 试 `a.example.com` 命中 → 上移/下移 → 停用 → 删除。
4. 规则集页：新建本地集 `C-LOCAL`（url 空）→ 编辑正文 → 删除；资产区 6 行状态为 `exists:false`（不要点更新）。
5. 配置页：给默认配置写一段 `dns:` 覆盖 → 卡片显示「有（N 行）」→ 重开仍在。
6. `desktop/README.md` 补三节：窄窗布局约定、路由页字段表、规则集页字段表。
7. 所有失败路径都显示 core 原话（抽查：删除不存在的规则集 id、给不存在的配置写覆盖）。

## 禁区

- 不引新 NuGet 包；不加 `src-tauri/` 依赖（csproj 里出现任何 `..\..\src-tauri` 引用即判失败）。
- 不真起内核、不写本机系统代理（本机禁）。
- 不改 core 的路由与字段名（发现字段名与上面不一致，先照 core 的来，并在报告里写清）。
- 不 commit、不推送。
