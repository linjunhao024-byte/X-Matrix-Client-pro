# P3 切片 4 任务书：三语（简体 / English / 繁體）基础设施 + 外壳文案落地

> 只改 `desktop/**`。**第一条纪律：本机绝不许运行任何产品可执行文件**（`x-matrix.exe`、`XMatrix.Desktop.exe`、`xray.exe`、`sing-box.exe`），本机只做 `dotnet build` / `dotnet publish`。真机联调由 Lead 在 cloudpc-test 做。

## 一、数据源

仓库根 `scripts/i18n-pairs.json` 是一个**只读**的 JSON 数组，873 条，每条 `[key, 简体, English, 繁體]`。这是 Tauri 版的字典，Avalonia 版必须用同一套 key，不许另造。

## 二、要做的事

### 1. 生成资源文件（脚本产物进仓库）

- 写一个小工具（可以放在 `desktop/tools/gen_i18n.py`，Python 3 标准库即可），从 `scripts/i18n-pairs.json` 生成三份：
  `desktop/XMatrix.Desktop/Resources/i18n/zh.json`、`en.json`、`tw.json`，内容都是 `{"key": "文案"}` 平铺对象（UTF-8，无 BOM，键按字母序）。
- 三份文件都加进 csproj 的 `EmbeddedResource`（或 `AvaloniaResource`，你选一个并在 README 说明）。
- 工具要能被重复运行、输出稳定（同样的输入产出字节相同的文件）。

### 2. `Services/Loc.cs`

- `static Language Current { get; }`，取值 `zh | en | tw`（默认 `zh`）。
- `static string T(string key)`：按当前语言查；查不到回退 `zh`；再查不到返回 `key` 本身（**不许抛异常，不许返回空串**）。
- `static event Action? Changed;`：语言切换后触发，界面据此刷新。
- `static void SetLanguage(string lang)`：非法值忽略；合法则更新、写 `shell-ui.json`（`ShellUi` 加 `Language` 字段）、触发 `Changed`。
- 启动时从 `shell-ui.json` 读回语言（`Services/ShellUi.cs` 现在只有 `dark` 与可选 `accent`）。

### 3. 界面落地（这一片的范围，不要贪多）

必须改成走 `Loc.T(...)` 并随语言切换即时刷新的：

- 侧栏 11 个导航项（首页/节点/路由/策略组/配置/规则集/订阅/连接/日志/设置/关于）与窗口标题 `X-Matrix` 后面的副标题。
- 页面标题与副标题（每个页面的主标题 + 那一行说明）。
- 底部状态栏：「内核：未运行/正在运行」「系统代理：开/关」「已连接/未连接」这类状态词。
- 常用按钮：`保存`、`重新读取`、`恢复默认`、`刷新`、`启动`、`停止内核`、`检查更新`、`知道了`。
- 设置页「外观」「端口与监听」「系统代理」「内核与启动」四张卡片的标题与已有说明文字。
- 设置页的 `LanguageCombo`（已存在）：选项显示「简体中文 / English / 繁體中文」，选中即 `Loc.SetLanguage`。

**其余页面内部的大量文案这一片不要求全改**，但要在报告里给出「已本地化 / 仍写死」的清单（按页面统计条数），不许含糊。

### 4. 持久化

- 语言写进 `shell-ui.json`，重启后仍是它；非法值不写盘。

## 三、验收判据（Lead 在 cloudpc-test 核对）

1. `dotnet build desktop/XMatrix.Desktop -c Release` 0 警告 0 错误；`dotnet publish` 成功。
2. 切到 `English`：侧栏显示 `Home / Nodes / Routing / Groups / Profiles / Rule Sets / Subscriptions / Connections / Logs / Settings / About`，底部状态栏英文，`shell-ui.json` 出现 `"language":"en"`；截图。
3. 切到 `繁體中文`：侧栏显示 `首頁 / 節點 / …`，`shell-ui.json` 的 `language` 变 `tw`；截图。
4. 重启壳后仍是上次选的语言（截图 + 文件）。
5. 切回 `简体中文` 正常。
6. `Loc.T("不存在的键")` 返回键名本身（可在报告里用单测说明，不必真机）。
7. 全程 `ProxyEnable` 不变。

## 四、边界

- 只改 `desktop/**` 与 `scripts/` **不许动**（只读）；不动五份 docs。
- 不加 NuGet 包；不要 git commit。
- 交付 `D:/tmp/shots/P3D-REPORT.md`：生成的三份 json 的行数与字节数、改了哪些文件（行数）、build/publish 原始行、每条判据的自检方式、**「已本地化 / 仍写死」清单**、以及所有做不到或只能近似的地方（不许美化）。
