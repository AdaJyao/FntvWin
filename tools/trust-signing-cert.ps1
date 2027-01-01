# 把 FntvWin 自签名代码签名证书安装到本机受信任存储（需管理员）
# 用途：在未购买 CA 证书的情况下，让本机信任自签名 exe（不再出现“未知发布者”）
param(
    [string]$CertPath = (Join-Path $PSScriptRoot '..\signing\FntvWin-CodeSigning.cer')
)
$ErrorActionPreference = 'Stop'
$cert = (Resolve-Path $CertPath).Path
$isAdmin = ([Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { throw '需要管理员权限：请以管理员身份运行 PowerShell 后再执行本脚本' }
Import-Certificate -FilePath $cert -CertStoreLocation 'Cert:\LocalMachine\Root' | Out-Null
Import-Certificate -FilePath $cert -CertStoreLocation 'Cert:\LocalMachine\TrustedPublisher' | Out-Null
Write-Host "已安装到 LocalMachine\Root 与 LocalMachine\TrustedPublisher：$cert"
Get-AuthenticodeSignature (Join-Path $PSScriptRoot '..\dist\FntvWin\FntvWin.exe') -ErrorAction SilentlyContinue | Select-Object Status, SignerCertificate | Format-List
