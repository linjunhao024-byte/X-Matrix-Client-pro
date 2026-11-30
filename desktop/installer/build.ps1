#Requires -Version 5.1
<#
.SYNOPSIS
    Builds the X-Matrix NSIS installer (Avalonia shell + Rust core).

.DESCRIPTION
    1. dotnet publish desktop/XMatrix.Desktop (Release / win-x64 / self-contained)
       into desktop/installer/obj/publish               (skipped with -SkipBuild)
    2. stage that directory plus src-tauri\target\release\x-matrix.exe
    3. run makensis on XMatrix.nsi
    4. print the installer path, byte count and SHA256

    This script never runs cargo, never starts the product executables and never
    installs the produced package.

.PARAMETER OutDir
    Where the setup .exe (and makensis.log / .sha256) go.
    Default: desktop/installer/out

.PARAMETER SkipBuild
    Reuse an existing publish directory (default desktop/installer/obj/publish)
    instead of running dotnet publish. The core binary is still copied, and a
    missing core binary is a hard error.

.PARAMETER PublishDir
    Publish output to reuse or to create. Default: desktop/installer/obj/publish

.PARAMETER StageDir
    Scratch directory holding exactly what the installer packs.
    Default: desktop/installer/obj/stage

.PARAMETER CoreExe
    x-matrix.exe to bundle. Default: src-tauri/target/release/x-matrix.exe

.PARAMETER Makensis
    makensis.exe path. Default: %LOCALAPPDATA%\tauri\NSIS\makensis.exe, then PATH.

.PARAMETER Configuration
    dotnet build configuration. Default: Release

.PARAMETER Runtime
    dotnet RID. Default: win-x64

.EXAMPLE
    powershell -File desktop\installer\build.ps1

.EXAMPLE
    powershell -File desktop\installer\build.ps1 -SkipBuild -PublishDir D:\tmp\p2dpub
#>
[CmdletBinding()]
param(
    [string]$OutDir,
    [string]$PublishDir,
    [string]$StageDir,
    [string]$CoreExe,
    [string]$Makensis,
    [switch]$SkipBuild,
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2.0

$scriptDir = $PSScriptRoot
$repoRoot = (Resolve-Path (Join-Path $scriptDir '..\..')).Path
if (-not $OutDir) { $OutDir = Join-Path $scriptDir 'out' }
if (-not $PublishDir) { $PublishDir = Join-Path $scriptDir 'obj\publish' }
if (-not $StageDir) { $StageDir = Join-Path $scriptDir 'obj\stage' }
if (-not $CoreExe) { $CoreExe = Join-Path $repoRoot 'src-tauri\target\release\x-matrix.exe' }

function Write-Step([string]$Text) {
    Write-Host ''
    Write-Host "== $Text ==" -ForegroundColor Cyan
}

function Fail([string]$Text) {
    Write-Host ''
    Write-Host "ERROR: $Text" -ForegroundColor Red
    exit 1
}

# --- toolchain ---------------------------------------------------------------
# Never widen the sandbox or install anything: just make the SDK that is already
# on this machine visible to the child process.
if (-not $env:DOTNET_ROOT -and (Test-Path -LiteralPath 'D:\CODE.config\dotnet')) {
    $env:DOTNET_ROOT = 'D:\CODE.config\dotnet'
}
if ($env:DOTNET_ROOT) {
    $dotnetExe = Join-Path $env:DOTNET_ROOT 'dotnet.exe'
    if ((Test-Path -LiteralPath $dotnetExe) -and ($env:PATH -notlike "*$env:DOTNET_ROOT*")) {
        $env:PATH = "$env:DOTNET_ROOT;$env:PATH"
    }
}

function Resolve-Makensis {
    if ($Makensis) {
        if (-not (Test-Path -LiteralPath $Makensis)) { Fail "makensis not found at -Makensis '$Makensis'." }
        return $Makensis
    }
    if ($env:MAKENSIS -and (Test-Path -LiteralPath $env:MAKENSIS)) { return $env:MAKENSIS }
    $tauriCopy = Join-Path $env:LOCALAPPDATA 'tauri\NSIS\makensis.exe'
    if (Test-Path -LiteralPath $tauriCopy) { return $tauriCopy }
    $onPath = Get-Command makensis.exe -ErrorAction SilentlyContinue
    if ($onPath) { return $onPath.Source }
    Fail 'makensis.exe not found. Pass -Makensis <path>; the Tauri copy is %LOCALAPPDATA%\tauri\NSIS\makensis.exe.'
}

# --- version: one source of truth -------------------------------------------
# build.ps1 forwards the version to the script with /D, so the .nsi does not
# hardcode a second copy. Order mirrors XMatrix.nsi: csproj <Version> first.
function Get-AppVersion {
    $csproj = Join-Path $repoRoot 'desktop\XMatrix.Desktop\XMatrix.Desktop.csproj'
    if (Test-Path -LiteralPath $csproj) {
        $m = [regex]::Match((Get-Content -LiteralPath $csproj -Raw), '<Version>\s*([^<]+?)\s*</Version>')
        if ($m.Success) { return @($m.Groups[1].Value.Trim(), 'desktop/XMatrix.Desktop/XMatrix.Desktop.csproj <Version>') }
    }
    $tauriConf = Join-Path $repoRoot 'src-tauri\tauri.conf.json'
    if (Test-Path -LiteralPath $tauriConf) {
        $m = [regex]::Match((Get-Content -LiteralPath $tauriConf -Raw), '"version"\s*:\s*"([^"]+)"')
        if ($m.Success) { return @($m.Groups[1].Value, 'src-tauri/tauri.conf.json "version"') }
    }
    $pkg = Join-Path $repoRoot 'package.json'
    if (Test-Path -LiteralPath $pkg) {
        $m = [regex]::Match((Get-Content -LiteralPath $pkg -Raw), '"version"\s*:\s*"([^"]+)"')
        if ($m.Success) { return @($m.Groups[1].Value, 'package.json "version"') }
    }
    Fail 'Could not determine the product version (looked for <Version> in the csproj, then tauri.conf.json and package.json).'
}

$versionInfo = Get-AppVersion
$version = $versionInfo[0]
$versionSource = $versionInfo[1]
$versionParts = @($version.Split('.'))
if ($versionParts.Count -gt 4) { Fail "Version '$version' has more than four numeric parts." }
foreach ($part in $versionParts) {
    if ($part -notmatch '^\d+$') { Fail "Version '$version' is not purely numeric; VIProductVersion needs x.y.z.w." }
}
while ($versionParts.Count -lt 4) { $versionParts += '0' }
$version4 = $versionParts -join '.'

Write-Step "X-Matrix installer build"
Write-Host "repo       : $repoRoot"
Write-Host "version    : $version  (from $versionSource)"
Write-Host "out dir    : $OutDir"
Write-Host "stage dir  : $StageDir"
Write-Host "core exe   : $CoreExe"

# --- publish -----------------------------------------------------------------
if ($SkipBuild) {
    Write-Step "SkipBuild: reusing publish output at $PublishDir"
} else {
    Write-Step 'dotnet publish'
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        Fail 'dotnet not found on PATH. Set DOTNET_ROOT or pass -SkipBuild with an existing -PublishDir.'
    }
    if (Test-Path -LiteralPath $PublishDir) { Remove-Item -LiteralPath $PublishDir -Recurse -Force }
    New-Item -ItemType Directory -Path $PublishDir -Force | Out-Null
    & dotnet publish (Join-Path $repoRoot 'desktop\XMatrix.Desktop') -c $Configuration -r $Runtime --self-contained true -o $PublishDir
    if ($LASTEXITCODE -ne 0) { Fail "dotnet publish failed with exit code $LASTEXITCODE" }
}

$shellExe = Join-Path $PublishDir 'XMatrix.Desktop.exe'
if (-not (Test-Path -LiteralPath $shellExe)) {
    Fail "publish output is missing XMatrix.Desktop.exe: $shellExe. Run without -SkipBuild, or pass -PublishDir <existing publish dir>."
}

# --- core binary (Lead owns the cargo build; never run it here) --------------
if (-not (Test-Path -LiteralPath $CoreExe)) {
    Write-Host ''
    Write-Host "core binary not found: $CoreExe" -ForegroundColor Red
    Write-Host 'The installer must ship the Rust core next to the shell (the shell launches x-matrix.exe from its own directory).' -ForegroundColor Yellow
    Write-Host 'Build it first -- this script does not run cargo:' -ForegroundColor Yellow
    Write-Host '    cargo build --release --manifest-path src-tauri\Cargo.toml' -ForegroundColor Yellow
    Write-Host 'or pass -CoreExe <path to an existing x-matrix.exe>.' -ForegroundColor Yellow
    exit 1
}

# --- stage exactly what the installer packs ---------------------------------
Write-Step 'Staging payload'
if (Test-Path -LiteralPath $StageDir) { Remove-Item -LiteralPath $StageDir -Recurse -Force }
New-Item -ItemType Directory -Path $StageDir -Force | Out-Null
Copy-Item -Path (Join-Path $PublishDir '*') -Destination $StageDir -Recurse -Force
Copy-Item -LiteralPath $CoreExe -Destination (Join-Path $StageDir 'x-matrix.exe') -Force

foreach ($kernel in @('xray.exe', 'sing-box.exe')) {
    if (Test-Path -LiteralPath (Join-Path $StageDir $kernel)) {
        Fail "refusing to package a proxy kernel: $kernel is present in $StageDir"
    }
}
if (-not (Test-Path -LiteralPath (Join-Path $StageDir 'x-matrix.exe'))) { Fail 'core binary did not land in the stage directory.' }

$stagedFiles = @(Get-ChildItem -LiteralPath $StageDir -Recurse -File)
$stagedBytes = ($stagedFiles | Measure-Object -Property Length -Sum).Sum
Write-Host ("staged     : {0} files, {1:N0} bytes" -f $stagedFiles.Count, $stagedBytes)

# --- makensis ----------------------------------------------------------------
$makensisExe = Resolve-Makensis
Write-Step "makensis ($makensisExe)"
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
$outFile = Join-Path $OutDir ("X-Matrix-{0}-setup.exe" -f $version)
if (Test-Path -LiteralPath $outFile) { Remove-Item -LiteralPath $outFile -Force }
$nsi = Join-Path $scriptDir 'XMatrix.nsi'
$makensisLog = Join-Path $OutDir 'makensis.log'

$makensisArgs = @(
    '/V3',
    "/DAPP_VERSION=$version",
    "/DAPP_VERSION4=$version4",
    "/DSTAGE_DIR=$StageDir",
    "/DOUT_FILE=$outFile",
    $nsi
)
$makensisOutput = & $makensisExe @makensisArgs 2>&1
$makensisExit = $LASTEXITCODE
$makensisOutput | ForEach-Object { Write-Host $_ }
# Tee-Object writes UTF-16LE in Windows PowerShell 5.1; keep the log readable.
$makensisOutput | Out-File -FilePath $makensisLog -Encoding utf8
if ($makensisExit -ne 0) {
    Write-Host "makensis output is above and in $makensisLog" -ForegroundColor Yellow
    Fail "makensis failed with exit code $makensisExit"
}
if (-not (Test-Path -LiteralPath $outFile)) { Fail "makensis reported success but produced no file at $outFile" }

# --- result ------------------------------------------------------------------
$item = Get-Item -LiteralPath $outFile
$hash = (Get-FileHash -LiteralPath $outFile -Algorithm SHA256).Hash.ToLowerInvariant()
$shaFile = "$outFile.sha256"
Set-Content -LiteralPath $shaFile -Value ("{0}  {1}" -f $hash, $item.Name) -Encoding ASCII

Write-Step 'Done'
Write-Host ("Installer : {0}" -f $outFile)
Write-Host ("Bytes     : {0}" -f $item.Length)
Write-Host ("SHA256    : {0}" -f $hash)
Write-Host ("SHA256 file: {0}" -f $shaFile)
Write-Host ("Payload   : {0} files staged (shell + core)" -f $stagedFiles.Count)