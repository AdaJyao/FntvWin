# 修复 FntvWin 目录树的完整性级别（Low Mandatory Level → Medium）
# 现象：从工作区目录直接运行单文件 exe 时立即退出（-2147450720），
#       报 Failed to create directory [...\.net\<name>\] for extracting bundled files。
# 原因：目录被继承标记为低完整性，exe 进程随之以 Low 完整性运行，无权在 %TEMP% 建解压目录。
param(
    [string]$Path = (Join-Path $PSScriptRoot '..')
)
$ErrorActionPreference = 'Stop'
$full = (Resolve-Path $Path).Path
Write-Host "setting integrity level Medium (recursive): $full"
& icacls $full /setintegritylevel '(OI)(CI)M' /T | Select-Object -Last 2
Write-Host ''
Write-Host 'sample labels:'
foreach ($p in @((Join-Path $full 'dist'), (Join-Path $full 'src\FntvWin.App\bin\Debug\net8.0-windows'))) {
    if (Test-Path $p) {
        & icacls $p 2>&1 | Select-String -Pattern 'Mandatory Label' | ForEach-Object { $_.Line.Trim() }
    }
}
