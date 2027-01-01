[Console]::OutputEncoding = [Text.Encoding]::UTF8
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
$root = [System.Windows.Automation.AutomationElement]::RootElement
$cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, 'WinScrub')
$w = $root.FindFirst([System.Windows.Automation.TreeScope]::Children, $cond)
if (-not $w) { 'WINDOW NOT FOUND'; exit 1 }
$all = $w.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
'count=' + $all.Count
foreach ($e in $all) {
    $n = $e.Current.Name
    if ($n -and ($e.Current.ControlType.ProgrammaticName -match 'Button|CheckBox|Text')) {
        $ct = $e.Current.ControlType.ProgrammaticName -replace 'ControlType\.', ''
        $ts = ''
        $tp = $null
        if ($e.TryGetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern, [ref]$tp)) { $ts = $tp.Current.ToggleState }
        ($ct + ' | ' + $n + ' | ' + $ts)
    }
}
