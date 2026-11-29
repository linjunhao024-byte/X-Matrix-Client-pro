# J3 任务书：剪贴板走插件（I-02）、Release 说明（I-09）、自启值只留一个主人（I-10 收尾）

> **第一条纪律：本机绝不许运行任何产品可执行文件**（`x-matrix.exe`（含 `--serve`）、`XMatrix.Desktop.exe`、`xray.exe`、`sing-box.exe`；也不许 `cargo run` 或任何会拉起它们的脚本）。本机只允许 `npm run check`、`cargo test --lib`、`cargo build`、`dotnet build/publish`。真机联调由 Lead 在 `cloudpc-test` 做。

范围：`src/**`、`src-tauri/**`、`desktop/**`、新建 `docs/RELEASE-NOTES.md`。**不许动** `docs/ACCEPTANCE.md`、`docs/HANDOVER.md`、`docs/HANDOFF-BRIEF.md`、`docs/ISSUES.md`、`docs/REWRITE-PLAN.md`（Lead 写）。不加依赖、不 commit。

## 一、I-02：导入对话框弹出的「允许/拒绝」是浏览器气泡，不是桌面程序该有的

现状：`src/components/ImportDialog.vue:62` 用 `await navigator.clipboard.readText()` 从剪贴板取文本。WebView2 把这条 Web API 当成网页权限请求，于是窗口左上角出现 Chrome 式的「允许 / 拒绝」气泡（用户原话：「为什么我们的软件不是程序吗，怎么是浏览器 html？」）。

插件其实已经装了：`src-tauri/Cargo.toml:23` `tauri-plugin-clipboard-manager = "2"`、`src-tauri/src/lib.rs:81` `.plugin(tauri_plugin_clipboard_manager::init())`、`package.json` 有 `@tauri-apps/plugin-clipboard-manager`。

要做：

1. `src/components/ImportDialog.vue` 的读取改用插件 `readText()`（`import { readText } from '@tauri-apps/plugin-clipboard-manager'`）。
2. 同一类问题一起清：`src/components/QrDialog.vue:59`、`src/views/AboutView.vue:128`、`src/views/LogsView.vue:121`、`src/views/NodesView.vue:283` 的 `navigator.clipboard.writeText(...)` 也改用插件 `writeText()`——桌面程序不该用浏览器 API 写剪贴板。
3. 权限：`src-tauri/capabilities/default.json` 里加最小权限（`clipboard-manager:allow-read-text`、`clipboard-manager:allow-write-text`），不要用 `clipboard-manager:default`。
4. **不许** 用 `document.execCommand('copy')` 或隐藏 textarea 之类替代品。
5. 插件抛错时（剪贴板为空、系统拒绝）要在对话框里如实显示原话，不能静默失败。
6. 加一条 vitest：`vi.mock('@tauri-apps/plugin-clipboard-manager')` 后确认读剪贴板走插件、且 `navigator.clipboard` 没被调用（按现有测试目录与命名习惯放）。

## 二、I-09：仓库里 v0.1.0 的发布说明是过时的假话

GitHub 上 v0.1.0 的正文写着「明确没做的：TUN 模式、PAC 脚本、在线更新内核」，而 §64 已真机证明这三样都能用（TUN 只对 sing-box；PAC 只表达域名层；内核更新有 sha256 就核、没有就明说未核对）。历史正文改不了，但我们要有一份**当前准确**的说明，下次发版直接贴。

新建 `docs/RELEASE-NOTES.md`，写清：

1. 「这个版本是什么」一句话 + 平台（Windows only）+ 两个内核（Xray / sing-box）各自做什么。
2. **能力表**（照 `docs/ACCEPTANCE.md` §64 口径，不许多说也不许少说）：节点/订阅/路由/策略组/规则集/连接/日志/多配置/主题/三语/托盘/热键/PAC/分离端口/TUN（只 sing-box，且与系统代理互斥、非管理员要先装服务）/内核在线更新（digest 有则核、无则明说）/WebDAV 备份/轻量模式/进程选择器/回退与负载组/多配置 merge 覆盖。
3. **明确没做**：应用自更新、代码签名、macOS/Linux、merge 覆盖不是 JS、TUN 不支持 Xray、PAC 只表达域名层、无 kill switch。
4. 安装与首次使用三步（装 MSI → 放内核或点「检查更新」→ 节点页启动）+ 未签名会被 SmartScreen 拦的正常说明。
5. 「已知问题」抄 `docs/ISSUES.md` 里当前仍未修/部分修的条目（I-04、I-05、I-09、I-10 的收尾项）。
6. 文末写明：「本文只对人类读者负责：每条能力都能在 `docs/ACCEPTANCE.md` 找到对应章节号」。

## 三、I-10 收尾：自启值只能有一个主人

现状：core 的 `src-tauri/src/services/settings.rs:150` 附近往 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 写 `X-Matrix`（指向 `x-matrix.exe`），Avalonia 壳的 `desktop/XMatrix.Desktop/Services/AutostartService.cs:29` 也写同一个名字（指向 `XMatrix.Desktop.exe`）。谁后写谁生效。

按这个决定做，不要另起方案：

1. **壳**改用**自己的**值名 `X-Matrix Desktop`（不读、不删、不覆盖 `X-Matrix`），开关回读只认自己的值。
2. **core 保持现状**（Tauri 版仍用 `X-Matrix`），在那个函数上方加注释：`// X-Matrix 归 Tauri 版；Avalonia 壳用 X-Matrix Desktop，两者互不覆盖。`
3. 壳的 `autostart_status` 判断（若壳用它显示开关）改成只看自己的值。
4. 单测：core 侧补一条断言「设置 autostart 只动 `X-Matrix`」；壳侧无测试工程，在报告里写清哪些逻辑只能真机验。

## 四、交付

- 代码全部落盘、`npm run check`（typecheck + arch + contract + vitest）全绿、`cargo test --lib` 全绿（从 654 起）。
- `D:/tmp/shots/J3-REPORT.md`：改了什么（文件:行）、五处 `navigator.clipboard` 各自的替换方式、权限文件 diff、新增测试名、两道门槛原始最后几行、**「只能真机验的部分」清单**。
- 报告里要有一节「我不同意或做不到的地方」，没有就写「无」。