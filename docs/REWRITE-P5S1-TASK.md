# P5 切片 1 任务书：Avalonia 版的单文件安装包（NSIS）

> 目标：给人一个「双击 → 装好 → 能从开始菜单打开」的安装包，里面同时带壳（Avalonia）与 core（Rust）。
> **第一条纪律：本机绝不许运行任何产品可执行文件**（`x-matrix.exe`、`XMatrix.Desktop.exe`、`xray.exe`、`sing-box.exe`）。
> 可以做的事：`dotnet publish`、`makensis`（编译器）、读文件、写脚本。**不要**在本机跑安装包、不要安装它。

## 一、现状

- 壳：`desktop/XMatrix.Desktop/`（.NET 10，Avalonia 11.3），`dotnet publish -c Release -r win-x64 --self-contained true` 产出 219 个文件、约 101 MB。
- core：`src-tauri/` 构建出的 `x-matrix.exe`（`cargo build --release`，约 11 MB），壳会自己拉起同目录的它（`Services/CoreProcess.cs`，进程名 `x-matrix.exe`）。
- 旧 Tauri 版有 `tauri bundle` 出的 MSI/NSIS（§62 验过），但**新壳没有安装包**，用户现在只能解压目录再双击 exe。

## 二、要做的事

在 `desktop/installer/` 下新建：

1. `XMatrix.nsi`（NSIS 3，脚本必须能在这台机器的 `C:\Users\83611\AppData\Local\tauri\NSIS\makensis.exe` 上编译通过）：
   - 产品名 `X-Matrix`、版本从 `desktop/XMatrix.Desktop/XMatrix.Desktop.csproj` 的 `<Version>` 读（用 `!define` 或编译期 `!searchparse`，不要写死两份）。
   - 默认安装到 `$PROGRAMFILES64\X-Matrix`，`RequestExecutionLevel admin`（写 Program Files 需要），支持 `/S` 静默安装与 `/D=` 自定义目录。
   - 安装内容：壳的自包含发布目录（`XMatrix.Desktop.exe` + 全部依赖）**加** `x-matrix.exe`（core），两者同目录。
   - 开始菜单快捷方式（`$SMPROGRAMS\X-Matrix.lnk`）；桌面快捷方式做成可选组件（默认勾选）。
   - 卸载项：写 `HKLM\...\Uninstall\X-Matrix` 的 `DisplayName`/`DisplayVersion`/`DisplayIcon`/`InstallLocation`/`UninstallString`/`Publisher`/`EstimatedSize`；卸载时删快捷方式、删安装目录、删注册表项。
   - 页面：欢迎 → 许可（`License.txt` 由你放在 `desktop/installer/`，内容诚实：MIT/自有许可按仓库 `LICENSE` 抄，不要编）→ 目录 → 组件（桌面快捷方式 / 开机启动）→ 安装 → 完成（勾「立即运行」就 `Exec`）。
   - **不许**在安装或卸载时改任何系统代理注册表、不许注册服务、不许起内核。
   - 卸载前若发现 `XMatrix.Desktop.exe` / `x-matrix.exe` 在跑，用 `nsExec::Exec` 调 `taskkill /f /im` 并写进卸载日志（不要静默吞掉失败）。
2. `build.ps1`（PowerShell 脚本，可重复运行）：
   - 参数 `-OutDir`（默认 `desktop/installer/out`）、`-SkipBuild`（跳过 publish/cargo，复用已有产物）。
   - 步骤：`dotnet publish desktop/XMatrix.Desktop -c Release -r win-x64 --self-contained true -o <tmp>`；
     从 `src-tauri/target/release/x-matrix.exe` 复制 core（**若不存在就报错并提示先跑 cargo build，不要自己构建**——本机 `cargo` 需要特定 PATH，由 Lead 负责）；
     调 `makensis /DAPP_VERSION=<版本> /DOUT_FILE=<输出> XMatrix.nsi`；
     最后打印安装包路径、字节数、SHA256。
   - 失败必须非零退出，并把 makensis 的原话打出来。
3. `README.md`：怎么构建、产物在哪、安装/卸载会写哪些东西（路径、注册表项、快捷方式）、明确「不含内核，首次启动让用户在设置页检查更新或手放 `%APPDATA%\com.xmatrix.client\engines\`」。

## 三、验收判据（你交付前必须给出证据）

1. `powershell -File desktop/installer/build.ps1 -SkipBuild` 用现有产物能编译成功，输出安装包与实际字节数/SHA256（贴原始输出尾部）。
   - 如果 `src-tauri/target/release/x-matrix.exe` 不存在，就先把 `build.ps1 -SkipBuild` 的**报错路径**演示一遍（证明它会非零退出并提示），然后告诉我，不要自己 cargo build。
2. `makensis` 编译 0 error 0 warning（warning 允许但要在报告里列出）。
3. 安装包内文件清单与预期一致：壳的可执行 + core 的 `x-matrix.exe` + 依赖；把清单（前 30 行 + 总数）贴进报告。
4. 安装包不含内核二进制（`xray.exe`/`sing-box.exe`），`grep` 证明。
5. 卸载段与安装段对称（写了的注册表项/快捷方式都在卸载段被删）——在报告里列一张「写/删」对照表。

**真机安装/卸载由 Lead 在 cloudpc-test 做**（机器当前离线，等它回来），你只负责编译产物。

## 四、边界

- 只新增/修改 `desktop/installer/**`；不动 `desktop/XMatrix.Desktop/**`、`src-tauri/**`、`docs/**`、`scripts/**`；不加 NuGet；不 commit；不在本机运行安装包或产品 exe。
- 交付 `D:/tmp/shots/P5S1-REPORT.md`：改了哪些文件、编译原始输出、产物字节数/SHA256、清单与「写/删」对照表、做不到的地方。