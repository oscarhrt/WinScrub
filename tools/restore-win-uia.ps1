Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$out = 'C:\Users\oscar\OneDrive\Documents\WinScrub\tools\uitest-out.txt'
$lines = @()
try {
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, 'WinScrub')
    $win = $root.FindFirst([System.Windows.Automation.TreeScope]::Children, $cond)
    if (-not $win) { $lines += 'WINDOW NOT FOUND'; Set-Content $out $lines; exit 1 }
    $wp = $win.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern)
    $lines += ("state=" + $wp.Current.WindowVisualState)
    $wp.SetWindowVisualState([System.Windows.Automation.WindowVisualState]::Normal)
    Start-Sleep -Milliseconds 500
    $lines += ("state after=" + $wp.Current.WindowVisualState)
    $win.SetFocus()
    Start-Sleep -Milliseconds 300
    $lines += ("rect=" + $win.Current.BoundingRectangle)
} catch { $lines += ("ERR: " + $_.Exception.Message) }
Set-Content -Path $out -Value $lines -Encoding UTF8
