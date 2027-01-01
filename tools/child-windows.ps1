Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$log = 'C:\Users\oscar\OneDrive\Documents\WinScrub\tools\windows.log'
$root=[System.Windows.Automation.AutomationElement]::RootElement
$cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, 'WinScrub')
$win = $root.FindFirst([System.Windows.Automation.TreeScope]::Children, $cond)
if (-not $win) { Set-Content -Path $log -Value 'NO WINSCRUB' -Encoding utf8; exit 1 }
$out = @()
$all = $win.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)
foreach($c in $all){ $out += ("CHILD: [" + $c.Current.Name + "] type=" + $c.Current.ControlType.ProgrammaticName + " class=" + $c.Current.ClassName) }
$txts = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)))
foreach($t in $txts){ if ($t.Current.Name -match 'finish|Ready|[0-9]+(\.[0-9]+)? (B|KB|MB|GB)|Cleaned|reclaim|failed|Failed') { $out += ('TXT: ' + $t.Current.Name) } }
$btns = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)))
foreach($b in $btns){ $out += ('BTN: ' + $b.Current.Name + ' enabled=' + $b.Current.IsEnabled) }
Set-Content -Path $log -Value $out -Encoding utf8
