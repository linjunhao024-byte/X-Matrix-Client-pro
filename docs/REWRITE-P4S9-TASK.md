# P4 切片 9 任务书：内核检查/更新与服务模式（Avalonia 壳）

> 只改 `desktop/**`。**第一条纪律：本机绝不许运行任何产品可执行文件**（`x-matrix.exe`、`XMatrix.Desktop.exe`、`xray.exe`、`sing-box.exe`），本机只做 `dotnet build` / `dotnet publish` / `dotnet run --project desktop/XMatrix.Desktop.Tests`。真机由 Lead 在 cloudpc-test 跑。

## 一、要接的通道（全部 POST，JSON）

| 路由 | 入参 | 返回 |
|---|---|---|
| `/kernel/kernel_check` | `{"kind":"xray"}` 或 `"sing-box"` | `KernelRelease{kind, tag, version, url, bytes, current?, note?}` |
| `/kernel/kernel_install` | 同上 | `KernelUpdate{kind, version, bytes, sha256, verified, replaced, …}`（字段以 `src-tauri/src/services/kernel.rs:71` 为准） |
| `/service/service_state` | `{}` | `ServiceState{installed, running, engines_dir?, detail}` |
| `/service/service_install` | `{}` | `ServiceState`（失败时 core 原话，例如非管理员：「安装服务需要管理员权限：先在「权限」里点「以管理员身份重启」」） |
| `/service/service_uninstall` | `{}` | `ServiceState` |

读 `src-tauri/src/services/kernel.rs`（`check`/`check_route`/`install`、`KernelRelease`、`KernelUpdate`）与 `src-tauri/src/services/service.rs`（`service_state`/`install`/`uninstall`、`ServiceState`）确认字段，不许猜。

## 二、界面（设置页新增两张卡片）

1. **「内核更新」**（放在现有「内核与启动」卡片之后）：
   - 两个内核各一行：`Xray` / `sing-box`。行内显示「本机：<current 或 未安装>」「上游：<tag>（<bytes> 字节）」，`note` 有内容就原样显示（例如「内核没在运行，这次直接联网」）。
   - 每行两个按钮：`检查更新`、`更新到上游版本`。
   - 更新进行中：按钮置灰、行内显示「正在下载并替换…」；结束后的结果句必须区分「核对过 sha256」与「上游没给摘要，未核对」（`verified` 字段），并说明旧文件是否留成 `.old`（`replaced`）。
   - 失败：显示 core 的原话（例如自定义路径被拒：「…用的是自定义内核路径（…）；这个按钮只更新内核目录里的官方文件，先用「恢复默认」再更新」），**不要自己改写成「更新失败」了事**。
2. **「内核服务（管理员）」**（放在「权限」卡片之后）：
   - 显示 `detail` 原话、「已安装 / 未安装」「运行中 / 已停止」、`engines_dir`（有就显示）。
   - 按钮：`安装并启动服务`、`卸载服务`；未提权时按钮可点但结果必须显示 core 原话（不假装成功）。
   - 装/卸成功后用返回的 `ServiceState` 重画，不自行推断状态。

AutomationId（驱动要按名字点，必须一字不差）：
`kernel-xray-current`、`kernel-xray-upstream`、`kernel-xray-check`、`kernel-xray-install`、`kernel-singbox-current`、`kernel-singbox-upstream`、`kernel-singbox-check`、`kernel-singbox-install`、`kernel-update-notice`、`service-detail`、`service-install`、`service-uninstall`、`service-notice`。

## 三、实现约束

- 两个 `kernel_install` / `service_install` 都是慢的（下载 17 MB、等待 SCM）：网络请求走已有的 `SlowHttp()`（200 s 池），界面在等待期间不得假死（用现有 `RunBusyAsync` 之类的模式，按钮置灰 + 状态行）。
- `service_install`/`service_uninstall` 会真的写 HKLM 并起 Windows 服务；`kernel_install` 会真的替换 `engines/` 里的文件。壳只负责发起与展示，不做任何本地文件或注册表操作。
- 不许新增 NuGet 包；纯函数（例如「bytes 格式化」「version 比较」）要放进静态类并有单测，单测加在 `desktop/XMatrix.Desktop.Tests`（`dotnet run --project` 那条，别用 `dotnet test`）。
- i18n：新文案加进 `scripts/i18n-pairs.json` 并跑 `python scripts/gen_i18n.py`、`python desktop/tools/gen_i18n.py`；三语必须齐（简 / 英 / 繁），key 前缀用 `settings.kernel.` 与 `settings.service.`。

## 四、验收判据（Lead 真机核对）

1. `dotnet build desktop/XMatrix.Desktop -c Release` 0 警告 0 错误；`dotnet publish -r win-x64 --self-contained` 成功；新增单测全绿。
2. 设置页能看到两张新卡片；xray 行显示本机版本（例如 `26.10.31`）与上游 `tag`（真实 GitHub 值）。
3. 点 `检查更新` → 上游显示更新（不得把 `bytes` 显示成 0）；若内核没在跑，`note` 原样出现。
4. 把 `xray_binary` 设成自定义路径后点 `更新` → 出现 core 原话且 **`engines/xray.exe` 的字节数/mtime 不变**（没下载）。
5. `安装并启动服务` → `service_state` 变 `installed=true running=true`、`detail` 与 `engines_dir` 有值；`sc query XMatrixKernel` 能看到；`卸载服务` → `installed=false`，`sc query` 返回 1060。
6. `kernel_check` 与 `service_state` 全程不写 `store.json`（时间戳不变）。
7. 窄窗（1255×1080 物理）两张卡片不被裁，按钮都点得到。

## 五、交付

- 改的文件清单（行数）、`dotnet build` / `publish` / 单测原始输出、每条判据的自检方式。
- 报告 `D:/tmp/shots/S9-REPORT.md`，**如实写**做不到的部分（例如真机下载 17 MB 在云电脑上不可行、SCM 需要管理员等），不许美化。
- 不 commit。