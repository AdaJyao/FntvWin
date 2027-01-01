#requires -Version 7
<#
.SYNOPSIS
    M0 探测：登录 trim.media → 取原画直链 → 用 mpv 播放并读取真实硬解状态。
.DESCRIPTION
    仅用于本地验证协议与 mpv 能力，不属于产品运行时代码。
    凭据请用参数传入或在调用方从密码本读取，不要把密码写进本文件。
#>
param(
    [string]$Base = 'http://192.168.31.97:8005',
    [Parameter(Mandatory = $true)][string]$User,
    [Parameter(Mandatory = $true)][string]$Pass,
    [string]$ItemGuid = '17c138c558a24815aa83d01160f3c215',
    [string]$MediaGuid = '',
    [string]$Hwdec = 'auto-safe',
    [string]$Vo = 'gpu-next',
    [int]$PlaySeconds = 10,
    [switch]$Record
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$mpv = Join-Path $root 'libs\mpv\win-x64\mpv.exe'
if (-not (Test-Path $mpv)) { throw "mpv.exe not found: $mpv" }

$md5 = [System.Security.Cryptography.MD5]::Create()
$sha = [System.Security.Cryptography.SHA256]::Create()
$apiKey = 'NDzZTVxnRKP8Z0jXg1VAMonaG8akvh'
$appKey = '16CCEB3D-AB42-077D-36A1-F355324E4237'

function Get-Md5Hex([string]$s) {
    (($md5.ComputeHash([Text.Encoding]::UTF8.GetBytes($s)) | ForEach-Object { $_.ToString('x2') }) -join '')
}
function Get-Sha256Hex([string]$s) {
    (($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($s)) | ForEach-Object { $_.ToString('x2') }) -join '')
}

function Invoke-FnApi {
    param([string]$Method, [string]$Path, [string]$BodyJson = '', [string]$Token = '')
    $nonce = (Get-Random -Minimum 100000 -Maximum 999999).ToString()
    $ts = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds().ToString()
    $dataMd5 = Get-Md5Hex $BodyJson
    $sign = Get-Md5Hex ((@($apiKey, $Path, $nonce, $ts, $dataMd5, $appKey)) -join '_')
    $headers = @{ 'authx' = "nonce=$nonce&timestamp=$ts&sign=$sign"; 'Accept' = 'application/json' }
    if ($Token) { $headers['Authorization'] = $Token }
    $p = @{ Uri = ($Base + $Path); Method = $Method; Headers = $headers; TimeoutSec = 30; UseBasicParsing = $true }
    if ($BodyJson) {
        $p['Body'] = [Text.Encoding]::UTF8.GetBytes($BodyJson)
        $p['ContentType'] = 'application/json'
    }
    try {
        return (Invoke-WebRequest @p).Content
    }
    catch {
        $r = $_.Exception.Response
        if ($r) { $sr = New-Object IO.StreamReader($r.GetResponseStream()); return ('HTTP' + [int]$r.StatusCode + ' ' + $sr.ReadToEnd()) }
        return ('ERR ' + $_.Exception.Message)
    }
}

# 1. 登录
$loginBody = @{ username = $User; password = (Get-Sha256Hex $Pass); app_name = 'trimemedia-web' } | ConvertTo-Json -Compress
$login = Invoke-FnApi 'POST' '/v/api/v2/user/loginByPassword' $loginBody
$loginObj = $login | ConvertFrom-Json
if ($loginObj.code -ne 0) { throw "login failed: $login" }
$token = $loginObj.data.token
Write-Host ("[1] login ok, token len=" + $token.Length)

# 2. play/info
$piRaw = Invoke-FnApi 'POST' '/v/api/v1/play/info' (@{ item_guid = $ItemGuid } | ConvertTo-Json -Compress) $token
$pi = ($piRaw | ConvertFrom-Json)
if ($pi.code -ne 0) { throw "play/info failed: $piRaw" }
$pi = $pi.data
if (-not $MediaGuid) { $MediaGuid = $pi.media_guid }
Write-Host ("[2] play/info ok: title=" + $pi.item.title + " media_guid=" + $MediaGuid + " ts=" + $pi.ts + " duration=" + $pi.item.duration)

# 3. stream
$streamBody = @{ media_guid = $MediaGuid; ip = (Get-Md5Hex $User); header = @{ 'User-Agent' = @('trim_player') }; level = 1 } | ConvertTo-Json -Depth 5 -Compress
$streamRaw = Invoke-FnApi 'POST' '/v/api/v1/stream' $streamBody $token
$stream = ($streamRaw | ConvertFrom-Json)
if ($stream.code -ne 0) { throw "stream failed: $streamRaw" }
$sd = $stream.data
$vs = $sd.video_stream
Write-Host ("[3] stream ok: codec=" + $vs.codec_name + " " + $vs.width + "x" + $vs.height + " pix_fmt=" + $vs.pix_fmt + " bit_depth=" + $vs.bit_depth + " profile=" + $vs.profile + " | audio=" + ($sd.audio_streams | ForEach-Object { $_.codec_name } ) + " | subs=" + $sd.subtitle_streams.Count)
Write-Host ("    direct_link_qualities=" + $sd.direct_link_qualities.Count + " cloud=" + ($null -ne $sd.cloud_storage_info))

# 4. 选源：本地文件走 media/range；云盘走 direct_link
$url = $null
$headerFields = @()
if ($sd.cloud_storage_info -and $sd.direct_link_qualities.Count -gt 0) {
    $url = $sd.direct_link_qualities[0].url
    $cookie = ($sd.header.Cookie -join '; ')
    if ($cookie) { $headerFields += "Cookie:$cookie" }
    if ($sd.header.'User-Agent') { $headerFields += "User-Agent:$($sd.header.'User-Agent'[0])" }
    Write-Host '[4] source = cloud direct link (302/直连)'
}
else {
    $url = "$Base/v/api/v1/media/range/$MediaGuid"
    $headerFields += "Authorization:$token"
    $headerFields += 'User-Agent:trim_player'
    Write-Host ("[4] source = LAN original: " + $url)
}
$headerFields += 'Accept-Encoding:identity'

# 5. 启动 mpv
$pipeName = 'fntvprobe' + (Get-Random -Minimum 10000 -Maximum 99999)
$logDir = Join-Path $root 'logs'
New-Item -ItemType Directory -Force -Path $logDir | Out-Null
$log = Join-Path $logDir ("mpv-probe-" + (Get-Random) + '.log')
$psi = [System.Diagnostics.ProcessStartInfo]::new()
$psi.FileName = $mpv
$psi.UseShellExecute = $false
$mpvArgs = @(
    $url,
    '--no-config',
    "--vo=$Vo",
    '--gpu-api=d3d11',
    "--hwdec=$Hwdec",
    '--ao=null',
    "--length=$PlaySeconds",
    '--start=0',
    '--force-window=yes',
    '--save-position-on-quit=no',
    '--keep-open=no',
    "--input-ipc-server=\\.\pipe\$pipeName",
    "--log-file=$log",
    '--msg-level=all=info,vd=v,vo=v'
)
foreach ($hf in $headerFields) { $mpvArgs += "--http-header-fields-add=$hf" }
foreach ($a in $mpvArgs) { $psi.ArgumentList.Add($a) }
$p = [System.Diagnostics.Process]::Start($psi)
Write-Host ("[5] mpv started pid=" + $p.Id + " vo=$Vo hwdec=$Hwdec length=${PlaySeconds}s log=$log")

# 6. IPC 查询
$client = [System.IO.Pipes.NamedPipeClientStream]::new('.', $pipeName, [System.IO.Pipes.PipeDirection]::InOut)
$connected = $false
for ($i = 0; $i -lt 150 -and -not $p.HasExited; $i++) {
    try { $client.Connect(100); $connected = $true; break } catch { Start-Sleep -Milliseconds 100 }
}
if (-not $connected) {
    Write-Host '[6] IPC connect failed; process exited=' + $p.HasExited
}
else {
    $writer = [System.IO.StreamWriter]::new($client, [Text.UTF8Encoding]::new($false))
    $writer.AutoFlush = $true
    $reader = [System.IO.StreamReader]::new($client, [Text.Encoding]::UTF8)
    $script:reqId = 0
    function Ask-Mpv([string[]]$Command) {
        $script:reqId++
        $id = $script:reqId
        $writer.WriteLine((@{ command = $Command; request_id = $id } | ConvertTo-Json -Compress -Depth 5))
        $deadline = [DateTime]::UtcNow.AddSeconds(5)
        while ([DateTime]::UtcNow -lt $deadline) {
            $lineTask = $reader.ReadLineAsync()
            if ($lineTask.Wait(250)) {
                $line = $lineTask.Result
                if ($null -eq $line) { return $null }
                try { $j = $line | ConvertFrom-Json } catch { continue }
                if ($j.request_id -eq $id) { return $j }
            }
        }
        return $null
    }
    function Get-MpvProp([string]$Name) {
        $r = Ask-Mpv @('get_property', $Name)
        if ($r) { return $r.data } else { return $null }
    }
    Start-Sleep -Seconds 2
    $hw = Get-MpvProp 'hwdec-current'
    $codec = Get-MpvProp 'video-codec'
    $voNow = Get-MpvProp 'current-vo'
    $w = Get-MpvProp 'width'; $h = Get-MpvProp 'height'
    $pf = Get-MpvProp 'video-params/pixelformat'
    $gpuApi = Get-MpvProp 'gpu-api'
    $fps = Get-MpvProp 'estimated-vf-fps'
    $drops = Get-MpvProp 'frame-drop-count'
    $tdrops = Get-MpvProp 'decoder-frame-drop-count'
    $tpos = Get-MpvProp 'time-pos'
    Write-Host ("[6] mpv state: hwdec-current=$hw vo=$voNow codec=$codec ${w}x${h} pix_fmt=$pf gpu-api=$gpuApi fps=$fps drops=$drops decoder-drops=$tdrops time-pos=$tpos")
    $null = Ask-Mpv @('quit')
    Start-Sleep -Milliseconds 500
}
if (-not $p.WaitForExit(8000)) { try { $p.Kill() } catch {} }
Write-Host ("[7] mpv exited=" + $p.HasExited + " code=" + $p.ExitCode)

# 7. 日志里的关键行
if (Test-Path $log) {
    Write-Host '--- mpv log key lines ---'
    Select-String -Path $log -Pattern 'Using hardware decoding|hwdec|Hardware|Failed|error|D3D11|d3d11|GPU|vo/gpu|VO:' -CaseSensitive:$false |
        Select-Object -First 25 | ForEach-Object { Write-Host ('  ' + $_.Line.Trim()) }
}

# 8. 可选：进度写入验证（回写当前 ts，不改变观看位置）
if ($Record) {
    $recBody = @{
        item_guid = $pi.guid; media_guid = $pi.media_guid; video_guid = $pi.video_guid
        audio_guid = $pi.audio_guid; subtitle_guid = $pi.subtitle_guid
        play_link = ([Uri]$Base).Host
        ts = $pi.ts; duration = $pi.item.duration
    } | ConvertTo-Json -Compress
    $recRaw = Invoke-FnApi 'POST' '/v/api/v1/play/record' $recBody $token
    Write-Host ("[8] play/record (ts=" + $pi.ts + ") -> " + $recRaw)
}
