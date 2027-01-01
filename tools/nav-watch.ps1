Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$log = (Join-Path $PSScriptRoot '')
function L($m) { Add-Content -Path $log -Value ((Get-Date -Format 'HH:mm:ss') + ' ' + $m) -Encoding utf8 }
('=== start ===') | Set-Content $log -Encoding utf8
$exe = (Join-Path (Split-Path -Parent $PSScriptRoot) '')
Get-Process WinScrub -ErrorAction SilentlyContinue | ForEach-Object { $_.Kill() }
Start-Sleep -Milliseconds 500
Start-Process -FilePath $exe
Start-Sleep -Seconds 8
$p = Get-Process WinScrub -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $p) { L 'no process after launch'; exit 1 }
$script:pid_ = $p.Id
L ('pid=' + $script:pid_)
function DumpWins($tag) {
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $wins = $root.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)
    $names = @()
    foreach ($w in $wins) { if ($w.Current.ProcessId -eq $script:pid_) { $names += ('[' + $w.Current.Name + '] ' + $w.Current.ClassName) } }
    L ($tag + ' wins=' + ($names -join ' ; '))
}
DumpWins 'initial'
$cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, 'WinScrub')
$win = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Children, $cond)
if (-not $win) { L 'win not found'; exit 1 }
$rb = $win.FindFirst([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, 'Settings')))
if (-not $rb) { L 'settings nav not found'; exit 1 }
$sel = $rb.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
$sel.Select()
L 'selected Settings'
Start-Sleep -Milliseconds 500
DumpWins 'after 0.5s'
Start-Sleep -Seconds 1
DumpWins 'after 1.5s'
Start-Sleep -Seconds 2
DumpWins 'after 3.5s'
$pp = Get-Process -Id $script:pid_ -ErrorAction SilentlyContinue
if ($pp) { L ('alive responding=' + $pp.Responding + ' title=[' + $pp.MainWindowTitle + ']') } else { L 'PROCESS GONE' }
Start-Sleep -Seconds 1
DumpWins 'final'
