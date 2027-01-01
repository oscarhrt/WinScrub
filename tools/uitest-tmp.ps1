Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$out = 'C:\Users\oscar\OneDrive\Documents\WinScrub\tools\uitest-out.txt'
function Log($m) { Add-Content -Path $out -Value $m -Encoding UTF8 }
Set-Content -Path $out -Value '' -Encoding UTF8
try {
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, 'WinScrub')
    $win = $root.FindFirst([System.Windows.Automation.TreeScope]::Children, $cond)
    if (-not $win) { Log 'WINDOW NOT FOUND'; exit 1 }
    Log 'got window'
    $cbCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::CheckBox)
    $cbs = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cbCond)
    Log ("cbs=" + $cbs.Count)
    $tp = $cbs[2].GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
    Log ("initial cb2=" + $tp.Current.ToggleState)
    Log 'about to toggle cb2'
    $tp.Toggle()
    Log 'toggled cb2'
    Start-Sleep -Milliseconds 500
    Log ("after cb2=" + $cbs[2].GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState)
} catch { Log ("ERR: " + $_.Exception.Message) }
Log 'DONE'
