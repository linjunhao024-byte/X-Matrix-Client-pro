# P2 切片 5 任务书：设置页 + 关于页（11 个页面就齐了）

> 只改 `desktop/`。不动 `src-tauri/`、`src/`、四份 Lead 文档（`docs/ACCEPTANCE.md`/`HANDOVER.md`/`REWRITE-PLAN.md`/`HANDOFF-BRIEF.md`）、`docs/ISSUES.md`；`desktop/README.md` 可改。不 commit。
> **通道以 core 为准**：读 `src-tauri/src/services/settings.rs`、`src-tauri/src/commands/settings.rs`、`src-tauri/src/domain/settings.rs`（`Settings` 全字段与默认值）、`src-tauri/src/commands/system.rs`、`src/services/bindings.ts` 的返回类型。上一片任务书写错了七处字段，这次先读代码。

## 1. 设置页（`/settings/*`）

两条通道：`POST /settings/get_settings`（无参，回整个 `Settings`）、`POST /settings/save_settings`（回 `{"settings": …}` 的形状请照 core 实现读，**整份回写**，不是增量）。另有 `POST /settings/autostart_status`、`POST /settings/set_language`。

界面要求（分组用侧边小节或分区卡片，不要一长条）：

1. **端口**：`mixed_port`、`http_port`、`socks_port`（0 = 与 mixed 相同）、`api_port`、`allow_lan`。给「生效值」提示：填 0 时说明实际用哪个端口。
2. **系统代理**：`system_proxy` 开关、`pac_enabled`（仅系统代理开启时可用）、`proxy_bypass`（多行文本，一行一个或用逗号，照 core 原样存）。
3. **TUN**：`tun_enabled`、`tun_stack`（system / gvisor / mixed）。必须显示三条硬约束（照 §58 的产品事实）：只对 sing-box 生效（Xray 会在启动前被拒）、与系统代理互斥、非管理员要先装内核服务。
4. **内核与启动**：`xray_binary`、`singbox_binary`（空 = 用 `engines/` 里的）、`auto_start`、`auto_connect`、`start_minimized`、`close_to_tray`、`log_level`。
5. **测速**：`test_url`、`test_timeout_ms`、`test_concurrency`、`auto_test_minutes`、`test_on_start`。
6. **网络细节**：`dns_servers`、`mux_enabled` + `mux_concurrency`、`fragment_enabled` + `fragment_length` + `fragment_interval`（后三个注明「Xray 专用」）、`subscription_user_agent`、`subscription_via_proxy`。
7. **WebDAV 备份**：`webdav_url`、`webdav_username`、`webdav_via_proxy`；**密码不在这里**（在 Windows 凭据管理器），页面上写一句「密码不在这个文件里，保存时单独处理」并链到备份页（占位说明即可）。
8. **热键**：`hotkey_toggle`、`hotkey_window`、`hotkey_mode`、`hotkey_test_all`，说明「空 = 关闭」。
9. **其它**：`prompt_elevation`、`lite_mode`、`language`。
10. 底部：`保存`（整份回写 + 成功后重读一次并显示「已保存」与生效端口）、`重新读取`、`恢复默认`（把 core 默认值读回来显示，**不自动保存**，用户再点保存才写）。

判据要点：
- 保存后 `get_settings` 读回的值与界面一致（至少验 mixed_port、system_proxy、log_level、test_timeout_ms、dns_servers 五项）。
- 非法值（如 mixed_port 填 0 或 70000）**先在前端拦**并说明，别把 core 的 400 当唯一提示；core 真返回 400 时把原话显示出来。
- `system_proxy` 打开后必须核对 HKLM `ProxyEnable`（真机脚本里查），关掉后必须回 0；**不许在壳里自己写注册表**，只能走 `save_settings`。

## 2. 关于页（`/system/*`）

通道：`POST /system/app_info`、`POST /system/check_update`、`POST /system/exit_ip`，另 `POST /elevate/app_elevated`。
- `app_info`：版本、构建时间（core 有什么显示什么）。
- `check_update`：当前版本 / 最新版本 / 是否有更新，**没有更新就说没有**，不假装。
- `exit_ip`：出口 IP + 通道（direct / proxy），内核没跑时显示 core 的原话。
- **能力表**照 `docs/ACCEPTANCE.md` §64 那条产品事实写：TUN「支持，但只对 sing-box」、在线更新内核「支持：查 GitHub Release → 有 sha256 就核对、没有就明说未核对」、PAC「只表达域名层」、TUI 无、macOS/Linux 无、merge 是 YAML 不是 JS。**不要写“未实现”**（§64 就是修这个）。
- 目录：显示 `%APPDATA%\com.xmatrix.client` 实际路径与日志路径（服务模式是 `%ProgramData%\X-Matrix\xray.log`），用壳的 `Environment.GetFolderPath` 算，core 没有这条通道。

## 验收（自检，给证据）

1. `dotnet build desktop/XMatrix.Desktop -c Release` 0 警告 0 错误；`dotnet publish … -o /d/tmp/p2epub` 成功。
2. 设置页：改 mixed_port 7890→7891 保存 → `get_settings` 读回 7891；勾系统代理保存 → core 状态 `system_proxy:true`；再关 → false；日志级别 Warn→Debug 保存读回 debug；非法端口被前端拦住（给截图或日志）。
3. 关于页：版本号显示、`check_update` 真实返回、`exit_ip` 在无内核时的原话；能力表文本与 §64 一致。
4. `desktop/README.md` 补「设置页字段表」「关于页能力表来源」。

## 禁区

- 不引 NuGet；csproj 不出现 `..\..\src-tauri`；本机不起内核、不写系统代理注册表。
- 不改 core 路由与字段名；发现与任务书不符，照 core 实现并列出。
- 不 commit、不推送。
