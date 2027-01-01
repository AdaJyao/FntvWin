# 下载构建所需的 mpv / libmpv（shinchiro 构建，20261210：mpv v0.42.0-269-gafd386480）
# 依赖：Windows 10/11 自带的 tar.exe（bsdtar，可解 .7z）与 PowerShell。
param(
    [string]$Tag = '20261210',
    [string]$Version = 'afd386480c',
    [string]$Dest = (Join-Path $PSScriptRoot '..\libs\mpv\win-x64')
)
$ErrorActionPreference = 'Stop'
$repo = 'https://github.com/shinchiro/mpv-winbuild-cmake/releases/download'
$devAsset = "mpv-dev-x86_64-$Tag-git-$Version.7z"
$relAsset = "mpv-x86_64-$Tag-git-$Version.7z"
$tmp = Join-Path $env:TEMP "fntv-mpv-$Tag"
if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $tmp 'dev'), (Join-Path $tmp 'rel') -Force | Out-Null
Write-Host "downloading $devAsset ..."
Invoke-WebRequest -Uri "$repo/$Tag/$devAsset" -OutFile (Join-Path $tmp 'dev.7z') -UseBasicParsing
Write-Host "downloading $relAsset ..."
Invoke-WebRequest -Uri "$repo/$Tag/$relAsset" -OutFile (Join-Path $tmp 'rel.7z') -UseBasicParsing
Write-Host 'extracting ...'
tar.exe -xf (Join-Path $tmp 'dev.7z') -C (Join-Path $tmp 'dev')
if ($LASTEXITCODE -ne 0) { throw 'tar 解压 dev 包失败（需要 Windows 自带 bsdtar 支持 7z）' }
tar.exe -xf (Join-Path $tmp 'rel.7z') -C (Join-Path $tmp 'rel')
if ($LASTEXITCODE -ne 0) { throw 'tar 解压 release 包失败' }
New-Item -ItemType Directory -Path $Dest -Force | Out-Null
$lib = Get-ChildItem (Join-Path $tmp 'dev') -Recurse -Filter 'libmpv-2.dll' | Select-Object -First 1
if (-not $lib) { throw 'dev 包中未找到 libmpv-2.dll' }
Copy-Item $lib.FullName (Join-Path $Dest 'libmpv-2.dll') -Force
$d3d = Get-ChildItem $tmp -Recurse -Filter 'd3dcompiler_43.dll' | Select-Object -First 1
if ($d3d) { Copy-Item $d3d.FullName (Join-Path $Dest 'd3dcompiler_43.dll') -Force }
else { Write-Warning '未找到 d3dcompiler_43.dll（部分系统自带；缺失时可从 mpv release 包手动复制）' }
Remove-Item $tmp -Recurse -Force
Write-Host "done -> $((Resolve-Path $Dest).Path)"
Get-ChildItem $Dest | Select-Object Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } } | Format-Table -AutoSize
