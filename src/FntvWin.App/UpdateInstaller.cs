using System.Diagnostics;
using System.IO;
using System.Text;

namespace FntvWin.App;

/// <summary>自更新安装器：用独立 PowerShell 脚本在进程退出后替换 exe 并重启。</summary>
public static class UpdateInstaller
{
    /// <summary>当前 exe 路径；单文件发布时目录里没有 FntvWin.dll。</summary>
    public static string ExePath => Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "FntvWin.exe");

    public static bool IsSingleFileBuild
    {
        get
        {
            try
            {
                string? dir = Path.GetDirectoryName(ExePath);
                return dir is not null && !File.Exists(Path.Combine(dir, "FntvWin.dll"));
            }
            catch { return false; }
        }
    }

    /// <summary>生成并启动替换脚本，随后结束当前进程（由调用方负责退出应用）。返回日志路径。</summary>
    public static string Launch(string downloadedExe, string versionText)
    {
        string workDir = Path.Combine(Path.GetTempPath(), "FntvWin-update", "v" + versionText);
        Directory.CreateDirectory(workDir);
        string newExe = Path.Combine(workDir, "FntvWin-new.exe");
        if (File.Exists(newExe)) File.Delete(newExe);
        File.Move(downloadedExe, newExe);
        string targetExe = ExePath;
        string script = Path.Combine(workDir, "install-update.ps1");
        string log = Path.Combine(workDir, "update.log");
        string pid = Environment.ProcessId.ToString();

        // 纯 ASCII 脚本，避免 PowerShell 5.1 编码问题
        string body = string.Join("\r\n", new[]
        {
            "param([int]$WaitPid, [string]$NewExe, [string]$TargetExe, [string]$Log)",
            "$ErrorActionPreference = 'Continue'",
            "function Log([string]$m) { try { ($(Get-Date).ToString('yyyy-MM-dd HH:mm:ss') + ' ' + $m) | Out-File -LiteralPath $Log -Encoding utf8 -Append } catch {} }",
            "Log ('updater start: wait=' + $WaitPid + ' new=' + $NewExe + ' target=' + $TargetExe)",
            "try { Wait-Process -Id $WaitPid -Timeout 90 -ErrorAction SilentlyContinue } catch {}",
            "Start-Sleep -Milliseconds 600",
            "$bak = $TargetExe + '.old'",
            "$ok = $false",
            "for ($i = 0; $i -lt 40; $i++) {",
            "  try {",
            "    if (Test-Path -LiteralPath $TargetExe) {",
            "      if (Test-Path -LiteralPath $bak) { Remove-Item -LiteralPath $bak -Force -ErrorAction SilentlyContinue }",
            "      Move-Item -LiteralPath $TargetExe -Destination $bak -Force",
            "    }",
            "    Move-Item -LiteralPath $NewExe -Destination $TargetExe -Force",
            "    $ok = $true; break",
            "  } catch { Start-Sleep -Milliseconds 300 }",
            "}",
            "Log ('replaced=' + $ok)",
            "if ($ok) {",
            "  Start-Process -FilePath $TargetExe -WorkingDirectory (Split-Path -LiteralPath $TargetExe)",
            "  Start-Sleep -Milliseconds 1500",
            "  try { Remove-Item -LiteralPath $bak -Force -ErrorAction SilentlyContinue } catch {}",
            "  Log 'launched target'",
            "} else {",
            "  Log 'replace failed; launching downloaded exe'",
            "  try { Start-Process -FilePath $NewExe -WorkingDirectory (Split-Path -LiteralPath $NewExe) } catch { Log ('fallback failed: ' + $_.Exception.Message) }",
            "}",
        });
        File.WriteAllText(script, body, new UTF8Encoding(false));

        var psi = new ProcessStartInfo
        {
            FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe"),
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = workDir,
        };
        // 若 Windows PowerShell 路径不可用（极少数精简系统），退回 powershell.exe（PATH）
        if (!File.Exists(psi.FileName)) psi.FileName = "powershell.exe";
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-ExecutionPolicy");
        psi.ArgumentList.Add("Bypass");
        psi.ArgumentList.Add("-WindowStyle");
        psi.ArgumentList.Add("Hidden");
        psi.ArgumentList.Add("-File");
        psi.ArgumentList.Add(script);
        psi.ArgumentList.Add("-WaitPid");
        psi.ArgumentList.Add(pid);
        psi.ArgumentList.Add("-NewExe");
        psi.ArgumentList.Add(newExe);
        psi.ArgumentList.Add("-TargetExe");
        psi.ArgumentList.Add(targetExe);
        psi.ArgumentList.Add("-Log");
        psi.ArgumentList.Add(log);
        Process.Start(psi);
        return log;
    }
}
