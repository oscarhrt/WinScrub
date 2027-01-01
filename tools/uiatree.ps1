param()
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes

$root = [System.Windows.Automation.AutomationElement]::RootElement
$cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, 'WinScrub')
$win = $root.FindFirst([System.Windows.Automation.TreeScope]::Children, $cond)
if (-not $win) { Write-Output 'WINDOW NOT FOUND'; exit 1 }

$all = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
Write-Output ('Descendants: ' + $all.Count)

$btnCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
$btns = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, $btnCond)
Write-Output ('Buttons: ' + $btns.Count)
foreach ($b in $btns) { Write-Output ('BTN: ' + $b.Current.Name) }

$all | ForEach-Object { Write-Output ('EL: ' + $_.Current.ControlType.ProgrammaticName + ' name=' + $_.Current.Name) } | Out-File -FilePath 'C:\Users\oscar\OneDrive\Documents\WinScrub\tools\uiatree.out.txt' -Encoding utf8
Write-Output 'DONE'
