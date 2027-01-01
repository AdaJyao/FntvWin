param(
    [Parameter(Mandatory = $true)][string]$WindowTitle,
    [string]$AutomationId,
    [string]$HelpText,
    [string]$NamePrefix,
    [string]$NameEquals,
    [string]$ControlType,
    [ValidateSet('invoke', 'select', 'none')][string]$Action = 'invoke',
    [string]$ProcessName = 'FntvWin'
)
$ErrorActionPreference = 'Stop'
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

if ($Action -eq 'none') { Write-Output ('WINDOW_OK ' + $WindowTitle); exit 0 }

$conds = New-Object 'System.Collections.Generic.List[System.Windows.Automation.Condition]'
if ($AutomationId) { $conds.Add((New-Object System.Windows.Automation.PropertyCondition($AE::AutomationIdProperty, $AutomationId))) }
elseif ($HelpText) { $conds.Add((New-Object System.Windows.Automation.PropertyCondition($AE::HelpTextProperty, $HelpText))) }
elseif ($NameEquals) { $conds.Add((New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, $NameEquals))) }
if ($ControlType) {
    $ct = $null
    switch ($ControlType) {
        'RadioButton' { $ct = [System.Windows.Automation.ControlType]::RadioButton }
        'Button' { $ct = [System.Windows.Automation.ControlType]::Button }
        'ComboBox' { $ct = [System.Windows.Automation.ControlType]::ComboBox }
        'Edit' { $ct = [System.Windows.Automation.ControlType]::Edit }
        'Text' { $ct = [System.Windows.Automation.ControlType]::Text }
    }
    if ($ct) { $conds.Add((New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, $ct))) }
}

$el = $null
if ($conds.Count -eq 1) {
    $el = $win.FindFirst($TS::Descendants, $conds[0])
}
elseif ($conds.Count -gt 1) {
    $and = New-Object System.Windows.Automation.AndCondition([System.Windows.Automation.Condition[]]$conds.ToArray())
    $el = $win.FindFirst($TS::Descendants, $and)
}
elseif ($NamePrefix) {
    $all = $win.FindAll($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    foreach ($e in $all) {
        try { if ($e.Current.Name -and $e.Current.Name.StartsWith($NamePrefix)) { $el = $e; break } } catch { }
    }
}
if (-not $el) { Write-Output 'ELEMENT_NOT_FOUND'; exit 1 }

try {
    if ($Action -eq 'select') { $el.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select() }
    else { $el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
    Write-Output ('OK ' + $el.Current.Name)
}
catch {
    Write-Output ('FAIL ' + $_.Exception.Message)
    exit 1
}
