param(
    [string]$WindowTitle = '播放控件',
    [string[]]$Ids = @('PlayerTitle', 'PlayerStatus', 'DecodeBadge', 'PrevBtn', 'NextBtn', 'PlayPauseBtn', 'SpeedBtn', 'AudioBtn', 'SubBtn'),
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
foreach ($id in $Ids) {
    $c = New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, $id)
    $e = $win.FindFirst($TS::Descendants, $c)
    if ($e) {
        $name = $e.Current.Name
        $tip = $e.Current.HelpText
        Write-Output ("$id | enabled=" + $e.Current.IsEnabled + " | name=" + $name + " | help=" + $tip)
    }
    else { Write-Output ("$id | (not found)") }
}
