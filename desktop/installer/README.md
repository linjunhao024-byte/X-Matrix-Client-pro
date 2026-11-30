# X-Matrix 安装包（NSIS）

Avalonia 版壳（`XMatrix.Desktop.exe`）+ Rust core（`x-matrix.exe`）的单文件安装包。
老 Tauri 版有 `tauri bundle` 出的 MSI/NSIS，这一份是给新壳用的。

```
desktop/installer/
├─ XMatrix.nsi     NSIS 3 脚本（页面、快捷方式、注册表、卸载）
├─ build.ps1       publish → 暂存 → makensis → 打印字节数/SHA256
├─ License.txt     许可页正文（仓库没有 LICENSE，见文件里第一段）
├─ README.md       本文件
└─ out/            产物（git 忽略）
```

## 构建

```powershell
# 常规：自己 dotnet publish，再从 src-tauri\target\release 取 core
powershell -File desktop\installer\build.ps1

# 只用已有产物：跳过 dotnet publish，仍会复制 core 并编译 NSIS
powershell -File desktop\installer\build.ps1 -SkipBuild

# 复用别的发布目录（例如 P2 留下的 D:\tmp\p2dpub）
powershell -File desktop\installer\build.ps1 -SkipBuild -PublishDir D:\tmp\p2dpub
```

参数（全部可选）：

| 参数 | 默认 | 说明 |
|---|---|---|
| `-OutDir` | `desktop\installer\out` | 安装包、`makensis.log`、`.sha256` 的位置 |
| `-PublishDir` | `desktop\installer\obj\publish` | `dotnet publish` 的输出；`-SkipBuild` 时是复用源 |
| `-StageDir` | `desktop\installer\obj\stage` | 真正打进包的目录（发布目录 + core） |
| `-CoreExe` | `src-tauri\target\release\x-matrix.exe` | 要打包的 core 二进制 |
| `-Makensis` | `%LOCALAPPDATA%\tauri\NSIS\makensis.exe` | 找不到时再查 `PATH` |
| `-SkipBuild` | 关 | 跳过 `dotnet publish`（不跳过复制 core） |
| `-Configuration` / `-Runtime` | `Release` / `win-x64` | 传给 `dotnet publish` |

工具链：脚本会自己把 `D:\CODE.config\dotnet` 设成 `DOTNET_ROOT` 并加进
`PATH`（若存在），不安装任何东西。`dotnet publish` 的写法是
`dotnet publish desktop\XMatrix.Desktop -c Release -r win-x64 --self-contained true -o <tmp>`。

**core 不归这个脚本构建**：`x-matrix.exe` 由 Lead 用 `cargo build --release` 产出。
文件不存在时 `build.ps1` 非零退出并打印「先跑 cargo build」的提示，不会自己调 cargo。
`build.ps1` 也不会运行任何产品 exe，不会安装产出的安装包。

产物：

```
desktop/installer/out/X-Matrix-<version>-setup.exe
desktop/installer/out/X-Matrix-<version>-setup.exe.sha256
desktop/installer/out/makensis.log
```

版本只有一个来源：优先读 `desktop/XMatrix.Desktop/XMatrix.Desktop.csproj` 的
`<Version>`（当前没有这个节点），否则读 `src-tauri/tauri.conf.json` 的
`"version"`（当前 `0.1.0`）；`build.ps1` 用 `/DAPP_VERSION=` 把它传给
`XMatrix.nsi`，脚本里没有再写死一份。

> ⚠️ `XMatrix.nsi` 与 `License.txt` 里含中文，**必须保存成 UTF-8 带 BOM**。
> makensis 靠 BOM 判断脚本编码，无 BOM 会按 ANSI 读，报
> `Bad text encoding: ...\XMatrix.nsi:81`（行号随内容变）。改这两个文件时
> 别让编辑器把 BOM 丢掉。

## 这个包不含内核

安装包里**没有** `xray.exe` / `sing-box.exe`。首次启动后请在应用内
「设置 → 内核」检查更新，或手动把内核放进：

```
%APPDATA%\com.xmatrix.client\engines\
```

`build.ps1` 暂存时会检查这两个名字，发现就直接失败，避免把内核误打进去。

## 安装时写什么

| 位置 | 内容 |
|---|---|
| `$PROGRAMFILES64\X-Matrix\` | 壳的整个自包含发布目录 + `x-matrix.exe` + `Uninstall.exe` |
| `$SMPROGRAMS\X-Matrix.lnk` | 开始菜单快捷方式（始终创建） |
| `$DESKTOP\X-Matrix.lnk` | 桌面快捷方式（组件，默认勾选） |
| `$SMSTARTUP\X-Matrix.lnk` | 开机启动快捷方式（组件，默认不勾选） |
| `HKLM\Software\Microsoft\Windows\CurrentVersion\Uninstall\X-Matrix` | `DisplayName` / `DisplayVersion` / `DisplayIcon` / `InstallLocation` / `UninstallString` / `QuietUninstallString` / `Publisher` / `EstimatedSize`(DWORD,KB) / `NoModify` / `NoRepair` |

`EstimatedSize` 是装完后用 `${GetSize}` 现量的，不是外部传进来的常数。
安装器是 `RequestExecutionLevel admin`，因为要写 `Program Files` 与 HKLM；
支持 `/S` 静默安装和 NSIS 原生 `/D=<目录>` 自定义路径。

**不写**：系统代理注册表（`Internet Settings`）、服务、`Run` 启动项、内核配置；
安装和卸载都不启动 `XMatrix.Desktop.exe` / `x-matrix.exe`（只有完成页的
「立即运行」复选框会 `Exec`，静默安装时不显示）。

## 卸载时删什么

卸载段与安装段逐项对称：

| 安装写入 | 卸载删除 |
|---|---|
| `$INSTDIR` 全部文件 | `RMDir /r "$INSTDIR"` |
| `$SMPROGRAMS\X-Matrix.lnk` | `Delete` 同名 |
| `$DESKTOP\X-Matrix.lnk` | `Delete` 同名（没勾选时是空操作） |
| `$SMSTARTUP\X-Matrix.lnk` | `Delete` 同名（没勾选时是空操作） |
| `HKLM\...\Uninstall\X-Matrix`（10 个值） | `DeleteRegKey` 整个键 |

卸载前先用 `nsExec::ExecToStack` 调 `taskkill /f /im` 结束
`XMatrix.Desktop.exe` 与 `x-matrix.exe`，退出码（0=结束了一个、128=本来没在跑、
其他=失败）和 taskkill 原话写进 `%TEMP%\X-Matrix-uninstall.log`，不静默吞掉。
删除目录前还会检查 `$INSTDIR\Uninstall.exe` 是否存在（`InstallLocation` 来自
注册表；被手改过的路径不该让卸载器变成抹盘器），不存在就只写日志不删目录。
**不删**用户数据 `%APPDATA%\com.xmatrix.client`（`store.json`、内核、日志）——
重装或换版本时这些应该还在。

## 已知边界

- 语言只有简体中文（页面不弹语言选择）；英文界面留给后续切片。
- 升级安装是"覆盖同名文件"，不会先清空旧目录，旧版本残留的依赖文件不会被删。
- 没有代码签名，SmartScreen 会拦一次。
- 真机安装/卸载由 Lead 在 cloudpc-test 上验；本仓库这一侧只保证编译产物。