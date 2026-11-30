; X-Matrix NSIS installer -- Avalonia shell (XMatrix.Desktop.exe) + Rust core
; (x-matrix.exe) in one directory.
;
; Normal use: run desktop/installer/build.ps1. It publishes the shell, copies
; src-tauri's release binary next to it, then calls makensis with /D defines:
;   APP_VERSION, APP_VERSION4, STAGE_DIR, OUT_FILE
;
; Everything the installer writes is removed by the uninstall section. The
; install and uninstall blocks are kept adjacent and mirrored on purpose.
;
; This installer must NOT touch system-proxy registry values, register a
; service, or start either executable (it only offers "run" on the finish
; page, which the user can uncheck).

Unicode true
ManifestDPIAware true
SetCompressor /SOLID lzma
CRCCheck on
RequestExecutionLevel admin

!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"
!include "x64.nsh"

; ------------------------------------------------------------------ version -
; build.ps1 passes APP_VERSION. When the script is compiled by hand, read the
; single source of truth: the csproj (it has no <Version> today) and, failing
; that, src-tauri/tauri.conf.json (0.1.0). Never keep two hardcoded copies.
!ifndef APP_VERSION
  !if /FileExists "${__FILEDIR__}\..\XMatrix.Desktop\XMatrix.Desktop.csproj"
    !searchparse /file /noerrors "${__FILEDIR__}\..\XMatrix.Desktop\XMatrix.Desktop.csproj" "<Version>" APP_VERSION "</Version>"
  !endif
!endif
!ifndef APP_VERSION
  !if /FileExists "${__FILEDIR__}\..\..\src-tauri\tauri.conf.json"
    !searchparse /file "${__FILEDIR__}\..\..\src-tauri\tauri.conf.json" '$\"version$\": $\"' APP_VERSION '$\"'
  !endif
!endif
!ifndef APP_VERSION
  !error "APP_VERSION is not defined; pass /DAPP_VERSION=<version> or run build.ps1."
!endif
!ifndef APP_VERSION4
  !define APP_VERSION4 "${APP_VERSION}.0"
!endif

; ------------------------------------------------------------------- inputs -
!ifndef STAGE_DIR
  !error "STAGE_DIR is not defined; run build.ps1 (or pass /DSTAGE_DIR=<dir with XMatrix.Desktop.exe and x-matrix.exe>)."
!endif
!ifndef OUT_FILE
  !define OUT_FILE "out\X-Matrix-${APP_VERSION}-setup.exe"
!endif

!define PRODUCT_NAME "X-Matrix"
!define PRODUCT_PUBLISHER "X-Matrix"
!define APP_EXE "XMatrix.Desktop.exe"
!define CORE_EXE "x-matrix.exe"
!define UNINST_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\X-Matrix"

Name "${PRODUCT_NAME} ${APP_VERSION}"
OutFile "${OUT_FILE}"
InstallDir "$PROGRAMFILES64\X-Matrix"
InstallDirRegKey HKLM "${UNINST_KEY}" "InstallLocation"
BrandingText "${PRODUCT_NAME} ${APP_VERSION}"
ShowInstDetails show
ShowUninstDetails show

VIProductVersion "${APP_VERSION4}"
VIAddVersionKey "ProductName" "${PRODUCT_NAME}"
VIAddVersionKey "ProductVersion" "${APP_VERSION}"
VIAddVersionKey "FileVersion" "${APP_VERSION}"
VIAddVersionKey "FileDescription" "X-Matrix setup"
VIAddVersionKey "LegalCopyright" "${PRODUCT_PUBLISHER}"

; ------------------------------------------------------------------- look ---
!define MUI_ICON "${__FILEDIR__}\..\..\icon.ico"
!define MUI_UNICON "${__FILEDIR__}\..\..\icon.ico"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "欢迎安装 X-Matrix ${APP_VERSION}"
!define MUI_WELCOMEPAGE_TEXT "这个向导会安装 X-Matrix 桌面客户端（Avalonia 界面 + Rust core）到本机。$\r$\n$\r$\n安装包不含代理内核（xray.exe / sing-box.exe）。装好后请在应用内「设置 → 内核」检查更新，或手动把内核放进 %APPDATA%\com.xmatrix.client\engines\。$\r$\n$\r$\n安装过程不会接管系统代理、不注册服务、不启动内核。"
!define MUI_LICENSEPAGE_TEXT_TOP "请阅读下面的许可与第三方组件说明。"
!define MUI_COMPONENTSPAGE_SMALLDESC
!define MUI_FINISHPAGE_RUN "$INSTDIR\${APP_EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "立即运行 X-Matrix"
!define MUI_FINISHPAGE_TEXT "X-Matrix ${APP_VERSION} 已安装到：$\r$\n$INSTDIR$\r$\n$\r$\n首次启动不会自动下载内核；请在应用内「设置」里检查内核更新，或手动放置内核二进制。"

; ------------------------------------------------------------------ pages ---
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "${__FILEDIR__}\License.txt"
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH

!insertmacro MUI_LANGUAGE "SimpChinese"

; ------------------------------------------------------------------ onInit ---
Function .onInit
  SetShellVarContext all
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP "X-Matrix 只支持 64 位 Windows。"
    Abort
  ${EndIf}
FunctionEnd

Function un.onInit
  SetShellVarContext all
FunctionEnd

; --------------------------------------------------------------- sections ---
Section "X-Matrix 主程序（必需）" SEC_MAIN
  SectionIn RO
  SetOutPath "$INSTDIR"
  ; STAGE_DIR is the published shell directory with x-matrix.exe copied in by
  ; build.ps1. One recursive File keeps the 200+ managed dependencies honest.
  File /r "${STAGE_DIR}\*.*"

  WriteUninstaller "$INSTDIR\Uninstall.exe"

  ; Start menu shortcut (always).
  CreateDirectory "$SMPROGRAMS"
  CreateShortcut "$SMPROGRAMS\X-Matrix.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0

  ; Add/Remove Programs entry. EstimatedSize is measured from what was just
  ; written, in KB, so it cannot drift from the payload.
  WriteRegStr HKLM "${UNINST_KEY}" "DisplayName" "${PRODUCT_NAME}"
  WriteRegStr HKLM "${UNINST_KEY}" "DisplayVersion" "${APP_VERSION}"
  WriteRegStr HKLM "${UNINST_KEY}" "DisplayIcon" "$INSTDIR\${APP_EXE},0"
  WriteRegStr HKLM "${UNINST_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${UNINST_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKLM "${UNINST_KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegStr HKLM "${UNINST_KEY}" "Publisher" "${PRODUCT_PUBLISHER}"
  WriteRegDWORD HKLM "${UNINST_KEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNINST_KEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKLM "${UNINST_KEY}" "EstimatedSize" "$0"

  DetailPrint "已写入 X-Matrix 到 $INSTDIR（EstimatedSize=$0 KB）"
SectionEnd

Section "桌面快捷方式" SEC_DESKTOP
  CreateShortcut "$DESKTOP\X-Matrix.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0
SectionEnd

Section /o "开机启动（当前用户登录时自动运行）" SEC_STARTUP
  ; A startup-folder shortcut, not a Run-key: the uninstall section can remove
  ; every path we created without touching anyone else's registry values.
  CreateShortcut "$SMSTARTUP\X-Matrix.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SEC_MAIN} "X-Matrix 界面与 core（x-matrix.exe）以及全部 .NET 依赖。"
  !insertmacro MUI_DESCRIPTION_TEXT ${SEC_DESKTOP} "在桌面放一个 X-Matrix 快捷方式。"
  !insertmacro MUI_DESCRIPTION_TEXT ${SEC_STARTUP} "登录 Windows 后自动启动 X-Matrix（启动文件夹快捷方式）。"
!insertmacro MUI_FUNCTION_DESCRIPTION_END

; ---------------------------------------------------------------- uninstall -
Section "Uninstall"
  StrCpy $9 "$TEMP\X-Matrix-uninstall.log"
  ClearErrors
  FileOpen $8 "$9" a
  IfErrors 0 +2
    StrCpy $8 ""

  FileWrite $8 "=== X-Matrix ${APP_VERSION} uninstall from $INSTDIR ===$\r$\n"

  ; The shell may be running, and it may have started the core. Stop both and
  ; keep the exit codes in the log: 0 = terminated, 128 = wasn't running.
  Push "${APP_EXE}"
  Call un.KillProduct
  Push "${CORE_EXE}"
  Call un.KillProduct

  ; Delete every shortcut the install section can create (Delete is a no-op
  ; when the component was not selected).
  Delete "$SMPROGRAMS\X-Matrix.lnk"
  RMDir "$SMPROGRAMS\X-Matrix"
  Delete "$DESKTOP\X-Matrix.lnk"
  Delete "$SMSTARTUP\X-Matrix.lnk"

  ; Delete the whole Add/Remove Programs key (all ten values written above).
  DeleteRegKey HKLM "${UNINST_KEY}"
  FileWrite $8 "DeleteRegKey HKLM ${UNINST_KEY}: done$\r$\n"

  ; User data (%APPDATA%\com.xmatrix.client: store.json, kernels, logs) is
  ; deliberately preserved; see README.md.
  ;
  ; Guard before the recursive delete: InstallLocation comes from an HKLM
  ; value, so require the marker this installer always writes. A hand-edited
  ; path must not turn the uninstaller into a drive wiper.
  IfFileExists "$INSTDIR\Uninstall.exe" 0 uninstall_refuse
    RMDir /r "$INSTDIR"
    FileWrite $8 "Removed $INSTDIR$\r$\n"
    Goto uninstall_files_done
  uninstall_refuse:
    FileWrite $8 "Refusing to delete $INSTDIR: Uninstall.exe is not there (not an X-Matrix install?).$\r$\n"
    DetailPrint "跳过删除 $INSTDIR：没有 Uninstall.exe，可能不是 X-Matrix 的安装目录"
  uninstall_files_done:

  FileWrite $8 "=== done ===$\r$\n"
  FileClose $8
  DetailPrint "卸载日志：$9"
SectionEnd

; nsExec::ExecToStack keeps taskkill's own output so failures are not silent.
; $0 is pushed by the caller; $1 = exit code, $2 = output, $8 = log handle.
Function un.KillProduct
  Exch $0
  Push $1
  Push $2
  nsExec::ExecToStack 'taskkill /f /im "$0"'
  Pop $1
  Pop $2
  ${If} $1 == "0"
    FileWrite $8 "taskkill $0: terminated a running process (exit 0)$\r$\n"
    DetailPrint "已结束正在运行的 $0"
  ${ElseIf} $1 == "128"
    FileWrite $8 "taskkill $0: not running (exit 128)$\r$\n"
    DetailPrint "$0 未在运行"
  ${Else}
    FileWrite $8 "taskkill $0: FAILED (exit $1) $2$\r$\n"
    DetailPrint "结束 $0 失败（exit $1）：$2"
  ${EndIf}
  Pop $2
  Pop $1
  Pop $0
FunctionEnd