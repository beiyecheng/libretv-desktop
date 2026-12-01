<#
    编译 LibreTV 桌面客户端（WinForms + WebView2）

    用法：
        powershell -ExecutionPolicy Bypass -File scripts\build.ps1 -Dir E:\Myfile\LibreTV

    要求：目标目录里已有
        src 里的 LibreTVClient.cs 由本脚本自动定位（仓库内）
        Microsoft.Web.WebView2.Core.dll
        Microsoft.Web.WebView2.WinForms.dll
        WebView2Loader.dll
        public\favicon.ico（没有就用默认图标）
#>
param(
    [string]$Dir = 'E:\Myfile\LibreTV'
)

$ErrorActionPreference = 'Stop'

function Fail($msg) { Write-Host "[X] $msg" -ForegroundColor Red; exit 1 }

# 1. 编译器
$cscList = @(
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'),
    (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
)
$csc = $null
foreach ($c in $cscList) { if (Test-Path $c) { $csc = $c; break } }
if (-not $csc) { Fail '找不到 csc.exe（需要 .NET Framework 4.x，Win10/11 自带）' }

# 2. 源码与依赖
$src = Join-Path (Split-Path $PSScriptRoot -Parent) 'src\LibreTVClient.cs'
if (-not (Test-Path $src)) { Fail "找不到源码：$src" }
if (-not (Test-Path $Dir)) { Fail "目标目录不存在：$Dir（先跑 scripts\deploy.ps1）" }

$core = Join-Path $Dir 'Microsoft.Web.WebView2.Core.dll'
$wf   = Join-Path $Dir 'Microsoft.Web.WebView2.WinForms.dll'
$ldr  = Join-Path $Dir 'WebView2Loader.dll'
foreach ($f in @($core, $wf, $ldr)) {
    if (-not (Test-Path $f)) { Fail "缺少依赖：$f（先跑 scripts\deploy.ps1）" }
}

$icon = Join-Path $Dir 'public\favicon.ico'
$out  = Join-Path $Dir 'LibreTV.exe'

# 3. 编译
$cscArgs = @(
    '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/nowarn:0168',
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll',
    ('/r:' + $core), ('/r:' + $wf),
    ('/out:' + $out), $src
)
if (Test-Path $icon) { $cscArgs = @('/win32icon:' + $icon) + $cscArgs }
else { Write-Host '[!] 没有 public\favicon.ico，用默认图标' -ForegroundColor Yellow }

Write-Host "[*] 编译中 ..." -ForegroundColor Cyan
& $csc @cscArgs
if ($LASTEXITCODE -ne 0) { Fail "编译失败（csc 退出码 $LASTEXITCODE）" }

$size = (Get-Item $out).Length
Write-Host ("[OK] 生成 {0}（{1:N0} 字节）" -f $out, $size) -ForegroundColor Green
Write-Host '     双击即可运行；后台服务会随窗口自动启停。' -ForegroundColor Gray
