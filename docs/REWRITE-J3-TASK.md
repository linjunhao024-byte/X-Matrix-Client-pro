# J3 任务书（Tauri 版遗留两处）：剪贴板权限气泡（I-02）+ 发布说明正文（I-09）

> 只改 `src/**`、`src-tauri/src/lib.rs`、`package.json` 里已有依赖的使用方式。不动 `desktop/**`（Avalonia 壳）、不动 `docs/ACCEPTANCE.md`。本机不许运行产品 exe；本机只 `npm run check`、`cargo test --lib`。

## 一、I-02：所有 `navigator.clipboard` 换成原生插件

**现象**：`src/components/ImportDialog.vue:62` 的 `navigator.clipboard.readText()` 触发 WebView2 的「允许/拒绝」权限气泡，用户以为这是网页。

**要做**：

1. `ImportDialog.vue` 的读剪贴板改用 `@tauri-apps/plugin-clipboard-manager` 的 `readText()`（`package.json:23` 已有该包，`src-tauri/Cargo.toml:23` 与 `src-tauri/src/lib.rs:79` 已注册插件，不要重复注册）。
2. 同一原因，把这三处的 `navigator.clipboard.writeText(...)` 一并换掉：`src/components/QrDialog.vue:59`、`src/views/AboutView.vue:128`、`src/views/LogsView.vue:121`（写入通常不弹窗，但统一走原生通道）。
3. 全仓 `grep -rn "navigator.clipboard" src/` 必须为空；若有别处，一并换。
4. 失败路径：插件调用抛错时不要静默——保留原有提示（“读不到剪贴板，手动粘贴也可以”这类现有文案），只是把 API 换掉。
5. 在 `src-tauri/src/lib.rs` 的窗口构建处，若 WebView2 支持 `with_permission_handler`，显式拒绝所有网页权限请求（本应用没有需要浏览器权限的功能）；如果当前 tauri 版本没有这个 API，就**不要**硬编，在报告里写明版本与原因。

## 二、I-09：把新版发布说明写进仓库，发版时照抄

GitHub 上 v0.1.0 的 Release 正文写于 P0 之前（还写着「TUN / PAC / 内核更新没做」），而 `check_update` 会把它原样展示。

**要做**：

1. 新建 `docs/RELEASE-NOTES.md`：写一段**新的**发布说明，内容必须与 `docs/ACCEPTANCE.md` §49–§85 的事实一致，至少覆盖：PAC 分流、HTTP/SOCKS 分离端口、强调色、进程选择器、回退/负载组、内核下载更新、WebDAV 备份、轻量模式、提权与服务模式、TUN（只 sing-box）、多配置、热键、merge 覆盖、安装包、长跑、Avalonia 新外壳与 11 个页面、三语、订阅编辑。**不许**出现「没做 / 未实现」这类与现状矛盾的句子；不确定的就不写。
2. 文件顶部写清用途：`这份正文用于替换 GitHub Release v0.1.0 的描述；发布新版本时请用本文件内容作为 Release body。`
3. 报告里给出「本地能做的都做了；GitHub 上那段正文需要发版时人工替换」的结论（本仓库没有可用的 GitHub token，不要试图调 API）。

## 三、门槛

1. `npm run check`（136 passed / contract up to date / architecture ok）。
2. `cd src-tauri && cargo test --lib`（651 passed，改动应不含 Rust 逻辑改动；若你动了 `lib.rs` 的窗口构建，测试数不许少）。

## 四、交付

`D:/tmp/shots/J3-REPORT.md`：每处替换的前后行号、`grep -rn "navigator.clipboard" src/` 的空输出、`docs/RELEASE-NOTES.md` 的行数与结构、两道门槛原文、以及「本机无法验证的部分」（例如权限气泡要真机点才看得见）。
