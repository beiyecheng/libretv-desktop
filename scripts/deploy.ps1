<#
    LibreTV 桌面客户端 —— 一键部署

    用法：
        powershell -ExecutionPolicy Bypass -File scripts\deploy.ps1 -Dest E:\Myfile\LibreTV

    做的事：
        1. 下载官方便携包并校验 SHA256
        2. 解压到目标目录
        3. 从 NuGet 取 WebView2 SDK，放好三个 dll
        4. 可选：给 bundle 打「本机免登录」补丁（-KeepLogin 跳过）
        5. 编译出 LibreTV.exe
        6. 桌面建快捷方式
#>
param(
    [string]$Dest = 'E:\Myfile\LibreTV',
    [string]$Version = '2.24.0',
    [switch]$KeepLogin,
    [switch]$SkipBuild,
    [switch]$NoShortcut,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # 让 Invoke-WebRequest 快一些

function Step($msg) { Write-Host "`n[*] $msg" -ForegroundColor Cyan }
function Ok($msg)   { Write-Host "    [OK] $msg" -ForegroundColor Green }
function Warn($msg) { Write-Host "    [!] $msg" -ForegroundColor Yellow }
function Fail($msg) { Write-Host "`n[X] $msg" -ForegroundColor Red; exit 1 }

$root     = Split-Path $PSScriptRoot -Parent
$sdkVer   = '1.0.4370.26'
$sha256   = 'c9f18873616beeed4829a7f10d6ace22ae65be7969e00dc87107676cc54a5b79'
$tarball  = "libretv-$Version-standalone.tar.gz"
$urls     = @(
    "https://github.com/LibreSpark/LibreTV/releases/download/v$Version/$tarball",
    "https://ghfast.top/https://github.com/LibreSpark/LibreTV/releases/download/v$Version/$tarball"
)

# ---------- 0. 前置检查 ----------
Step '检查环境'
$node = Get-Command node -ErrorAction SilentlyContinue
if ($node) { Ok "Node.js $(& node -v)（$($node.Source)）" }
else {
    $cand = @('C:\Program Files\nodejs\node.exe', (Join-Path $env:LOCALAPPDATA 'Programs\nodejs\node.exe'))
    $hit = $null
    foreach ($c in $cand) { if (Test-Path $c) { $hit = $c; break } }
    if ($hit) { Ok "Node.js $(& $hit -v)（$hit）" }
    else { Warn '没找到 Node.js，客户端启动会失败；装好 Node.js 18+ 后重跑本脚本' }
}
$tarExe = (Get-Command tar -ErrorAction SilentlyContinue).Source
if (-not $tarExe) { $tarExe = Join-Path $env:WINDIR 'System32\tar.exe' }
if (-not (Test-Path -LiteralPath $tarExe)) { Fail '系统缺少 tar（Win10 1803+ 自带），无法解压' }
New-Item -ItemType Directory -Force -Path $Dest | Out-Null
Ok "目标目录：$Dest"

$needExtract = (-not (Test-Path (Join-Path $Dest 'server.js'))) -or $Force
if ($needExtract) {
    # ---------- 1. 下载 ----------
    Step "下载 LibreTV v$Version"
    $tmp = Join-Path $env:TEMP $tarball
    Remove-Item $tmp -Force -ErrorAction SilentlyContinue
    $got = $false
    foreach ($u in $urls) {
        try {
            Write-Host "    -> $u" -ForegroundColor Gray
            Invoke-WebRequest -Uri $u -OutFile $tmp -UseBasicParsing -TimeoutSec 90
            if ((Test-Path $tmp) -and (Get-Item $tmp).Length -gt 1MB) { $got = $true; break }
            Warn '下载不完整，换下一个地址'
        } catch { Warn "失败：$($_.Exception.Message)" }
    }
    if (-not $got) {
        Remove-Item $tmp -Force -ErrorAction SilentlyContinue
        Fail "下载失败，请检查网络；也可手动下载 $tarball 放到 $Dest 后重跑"
    }
    Ok ("已下载 {0:N1} MB" -f ((Get-Item $tmp).Length / 1MB))

    # ---------- 2. 校验 ----------
    Step '校验 SHA256'
    if ($Version -eq '2.24.0') {
        $h = (Get-FileHash $tmp -Algorithm SHA256).Hash.ToLower()
        if ($h -ne $sha256) { Fail "校验不一致：$h`n（包被改动或下载不完整，已中止）" }
        Ok 'SHA256 一致'
    } else {
        Warn "没有 $Version 的校验值，跳过校验"
    }

    # ---------- 3. 解压 ----------
    Step '解压到目标目录'
    & $tarExe -xzf $tmp -C $Dest
    if ($LASTEXITCODE -ne 0) { Fail "解压失败（tar 退出码 $LASTEXITCODE）" }
    Remove-Item $tmp -Force -ErrorAction SilentlyContinue
    foreach ($p in @('server.js', '.next', 'node_modules', 'public')) {
        if (-not (Test-Path (Join-Path $Dest $p))) { Fail "解压后缺少 $p" }
    }
    Ok '.next / node_modules / public / server.js 就位'
} else {
    Warn '目标目录已有 server.js，跳过下载解压（要重装加 -Force）'
}

# ---------- 4. WebView2 SDK ----------
Step '准备 WebView2 SDK'
$needDll = @('Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.WinForms.dll', 'WebView2Loader.dll')
$missing = @()
foreach ($d in $needDll) { if (-not (Test-Path (Join-Path $Dest $d))) { $missing += $d } }
if ($missing.Count -eq 0 -and -not $Force) {
    Ok '三个 dll 已在，跳过'
} else {
    $nupkg = Join-Path $env:TEMP "webview2-$sdkVer.zip"
    $nuUrl = "https://www.nuget.org/api/v2/package/Microsoft.Web.WebView2/$sdkVer"
    try {
        Write-Host "    -> $nuUrl" -ForegroundColor Gray
        Invoke-WebRequest -Uri $nuUrl -OutFile $nupkg -UseBasicParsing -TimeoutSec 300
    } catch { Fail "下载 WebView2 SDK 失败：$($_.Exception.Message)" }

    $sdkDir = Join-Path $env:TEMP "webview2-sdk-$sdkVer"
    if (Test-Path $sdkDir) { Remove-Item $sdkDir -Recurse -Force }
    Expand-Archive -Path $nupkg -DestinationPath $sdkDir -Force
    Remove-Item $nupkg -Force -ErrorAction SilentlyContinue

    # 包内相对路径（新版 SDK 用 lib\net462，老版用 lib\net45）
    $want = @(
        @{ dll = 'Microsoft.Web.WebView2.Core.dll';     rel = 'lib\net462\Microsoft.Web.WebView2.Core.dll' },
        @{ dll = 'Microsoft.Web.WebView2.WinForms.dll'; rel = 'lib\net462\Microsoft.Web.WebView2.WinForms.dll' },
        @{ dll = 'WebView2Loader.dll';                  rel = 'runtimes\win-x64\native\WebView2Loader.dll' }
    )
    foreach ($w in $want) {
        $src = Join-Path $sdkDir $w.rel
        if (-not (Test-Path -LiteralPath $src)) {
            $src = (Get-ChildItem $sdkDir -Recurse -Filter $w.dll -File -ErrorAction SilentlyContinue |
                    Where-Object { $_.FullName -match 'net462|net45|netcoreapp|win-x64' } |
                    Sort-Object Length -Descending | Select-Object -First 1).FullName
        }
        if (-not $src -or -not (Test-Path -LiteralPath $src)) { Fail "SDK 包里找不到 $($w.dll)" }
        Copy-Item -LiteralPath $src (Join-Path $Dest $w.dll) -Force
    }
    Remove-Item $sdkDir -Recurse -Force -ErrorAction SilentlyContinue
    Ok "三个 dll 已放入（SDK $sdkVer，x64）"
}

# ---------- 5. config.ini ----------
$cfgPath = Join-Path $Dest 'config.ini'
if (-not (Test-Path $cfgPath)) {
    $example = Join-Path $root 'config.ini.example'
    if (Test-Path $example) {
        Step '生成 config.ini（GBK）'
        $text = [IO.File]::ReadAllText($example, (New-Object Text.UTF8Encoding($false)))
        [IO.File]::WriteAllText($cfgPath, $text, [Text.Encoding]::Default)
        Ok '已按模板写入 PORT / HOST / 预置直播源'
    }
}

# ---------- 6. 本地免登录补丁 ----------
if ($KeepLogin) {
    Warn '按 -KeepLogin 跳过免登录补丁，保留登录框'
} else {
    Step '打本机免登录补丁'
    $pairs = @(
        @{ From = 'function h(){return g().length>0}'; To = 'function h(){return!0}' },
        @{ From = 'function l(a){if(!a)return!1;';    To = 'function l(a){return!0;if(!a)return!1;' }
    )
    $serverDir = Join-Path $Dest '.next\server'
    $files = @()
    if (Test-Path $serverDir) { $files = Get-ChildItem $serverDir -Recurse -Filter *.js -File }
    if ($files.Count -eq 0) { Warn '没找到 .next\server，跳过补丁' }
    else {
        $enc = New-Object Text.UTF8Encoding($false)
        $changed = 0
        foreach ($f in $files) {
            $orig = [IO.File]::ReadAllText($f.FullName, [Text.Encoding]::UTF8)
            $text = $orig
            foreach ($p in $pairs) { $text = $text.Replace($p.From, $p.To) }
            if ($text -ne $orig) {
                $bak = Join-Path $Dest ('.backup\' + $f.FullName.Substring($Dest.Length).TrimStart('\').Replace('\', '_'))
                New-Item -ItemType Directory -Force -Path (Split-Path $bak) | Out-Null
                [IO.File]::WriteAllText($bak, $orig, $enc)
                [IO.File]::WriteAllText($f.FullName, $text, $enc)
                $changed++
            }
        }
        if ($changed -eq 0) { Warn '没有匹配到可替换的片段（可能版本结构变了），保持原样' }
        else { Ok "已修改 $changed 个文件，原件备份在 .backup\" }
    }
}

# ---------- 7. 编译 ----------
if ($SkipBuild) { Warn '按 -SkipBuild 跳过编译' }
else {
    Step '编译客户端'
    & (Join-Path $PSScriptRoot 'build.ps1') -Dir $Dest
    if (-not (Test-Path (Join-Path $Dest 'LibreTV.exe'))) { Fail '编译失败' }
}

# ---------- 8. 桌面快捷方式 ----------
if ($NoShortcut) { Warn '按 -NoShortcut 跳过快捷方式' }
else {
    Step '创建桌面快捷方式'
    $exe = Join-Path $Dest 'LibreTV.exe'
    if (-not (Test-Path $exe)) { Warn '还没有 LibreTV.exe，跳过' }
    else {
        $desktop = [Environment]::GetFolderPath('Desktop')
        $lnkPath = Join-Path $desktop 'LibreTV.lnk'
        $ws = New-Object -ComObject WScript.Shell
        $lnk = $ws.CreateShortcut($lnkPath)
        $lnk.TargetPath = $exe
        $lnk.WorkingDirectory = $Dest
        $lnk.IconLocation = $exe + ',0'
        $lnk.Description = 'LibreTV 桌面客户端'
        $lnk.Save()
        Ok $lnkPath
    }
}

Write-Host "`n[完成] 打开桌面「LibreTV」即可；后台服务会随窗口自动启停。" -ForegroundColor Green
Write-Host "       第一次启动大约 1~3 秒出画面。" -ForegroundColor Gray
