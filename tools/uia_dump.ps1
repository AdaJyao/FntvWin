param(
    [string]$WindowTitle = '播放控件',
    [string]$ControlType = 'Button',
    [string]$NameContains = '',
    [string]$ProcessName = 'FntvWin'
)
$ErrorActionPreference = 'Continue'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
if (-not ('UiaWinFind' -as [type])) {
    Add-Type @'
using System; using System.Text; using System.Runtime.InteropServices;
public static class UiaWinFind {
  public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);
  [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder sb, int max);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
  public static IntPtr Find(uint target, string title) {
    IntPtr found = IntPtr.Zero;
    EnumWindows((h, l) => {
      uint pid; GetWindowThreadProcessId(h, out pid);
      if (pid == target && IsWindowVisible(h)) {
        var t = new StringBuilder(256); GetWindowText(h, t, 256);
        if (t.ToString() == title) { found = h; return false; }
      }
      return true;
    }, IntPtr.Zero);
    return found;
  }
}
'@
}
$AE = [System.Windows.Automation.AutomationElement]
$TS = [System.Windows.Automation.TreeScope]
$p = Get-Process $ProcessName -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $p) { Write-Output 'NO_PROCESS'; exit 1 }
$hwnd = [UiaWinFind]::Find([uint32]$p.Id, $WindowTitle)
if ($hwnd -eq [IntPtr]::Zero) { Write-Output 'WINDOW_NOT_FOUND'; exit 1 }
$win = $AE::FromHandle($hwnd)
$all = $win.FindAll($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
foreach ($e in $all) {
    try {
        if ($e.Current.ControlType.ProgrammaticName -eq ('ControlType.' + $ControlType)) {
            $n = $e.Current.Name
            if ($NameContains -eq '' -or ($n -and $n.Contains($NameContains))) {
                Write-Output ("[" + $n + "] enabled=" + $e.Current.IsEnabled + " help=" + $e.Current.HelpText)
            }
        }
    }
    catch { }
}
