# 对 FntvWin 可执行文件做 Authenticode 代码签名（SHA256 + RFC3161 时间戳）
# 证书：自签名 CN=AdaJyao（PFX 存于本机 07-密码本\certs\FntvWin-CodeSigning.pfx，不入仓库）
# 用法：
#   pwsh tools\sign.ps1 dist\FntvWin-0.5.1-win-x64.exe -FromVault
#   pwsh tools\sign.ps1 dist\FntvWin\FntvWin.exe -PfxPassword '***'
param(
    [Parameter(Mandatory = $true, Position = 0, ValueFromRemainingArguments = $true)][string[]]$Files,
    [string]$PfxPath = (Join-Path $PSScriptRoot '..\..\..\07-密码本\certs\FntvWin-CodeSigning.pfx'),
    [string]$PfxPassword = $env:FNTV_PFX_PASSWORD,
    [switch]$FromVault,
    [string]$VaultScript = (Join-Path $PSScriptRoot '..\..\..\07-密码本\vault.ps1'),
    [string]$VaultService = 'FntvWin 代码签名证书',
    [string]$TimestampUrl = 'http://timestamp.digicert.com'
)
$ErrorActionPreference = 'Stop'

if ($FromVault) {
    $out = & pwsh -NoProfile -File $VaultScript get $VaultService -Plain 2>&1
    $line = @($out) | Where-Object { $_ -match '^密码\s*:\s*' } | Select-Object -First 1
    if (-not $line) { throw '未从密码本读取到 PFX 密码' }
    $PfxPassword = ($line -split ':', 2)[1].Trim()
}
if (-not $PfxPassword) { throw '缺少 PFX 密码：用 -PfxPassword、环境变量 FNTV_PFX_PASSWORD 或 -FromVault' }
$PfxPath = (Resolve-Path $PfxPath).Path

$signtool = Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin' -Recurse -Filter 'signtool.exe' -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match '\\x64\\' } | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
if (-not $signtool) { throw '未找到 x64 signtool.exe（需要 Windows SDK）' }

foreach ($f in $Files) {
    $full = (Resolve-Path $f).Path
    Write-Host "signing $full ..."
    & $signtool sign /fd SHA256 /f $PfxPath /p $PfxPassword /tr $TimestampUrl /td SHA256 $full 2>&1 | Select-Object -Last 2
    if ($LASTEXITCODE -ne 0) {
        Write-Warning "时间戳签名失败，退回无时间戳签名：$f"
        & $signtool sign /fd SHA256 /f $PfxPath /p $PfxPassword $full 2>&1 | Select-Object -Last 2
        if ($LASTEXITCODE -ne 0) { throw "signtool 签名失败：$f" }
    }
    $sig = Get-AuthenticodeSignature $full
    Write-Host ("  status=" + $sig.Status + " signer=" + $sig.SignerCertificate.Subject + " expires=" + $sig.SignerCertificate.NotAfter.ToString('yyyy-MM-dd'))
    if ($sig.Status -ne 'Valid') { throw "签名校验未通过：$full -> $($sig.Status) $($sig.StatusMessage)" }
}
