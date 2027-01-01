$log = 'C:\Users\oscar\OneDrive\Documents\WinScrub\tools\uia-probe.log'
function L($m) { Add-Content -Path $log -Value ((Get-Date -Format 'HH:mm:ss') + ' ' + $m) -Encoding utf8 }
('=== start ===') | Set-Content $log
L 'before Add-Type'
try { Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes; L 'Add-Type ok' } catch { L ('Add-Type FAIL ' + $_.Exception.Message); exit 1 }
try { $root = [System.Windows.Automation.AutomationElement]::RootElement; L 'RootElement ok' } catch { L ('Root FAIL ' + $_.Exception.Message); exit 1 }
try { $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, 'WinScrub'); L 'cond ok' } catch { L ('Cond FAIL ' + $_.Exception.Message); exit 1 }
try { $win = $root.FindFirst([System.Windows.Automation.TreeScope]::Children, $cond); L ('FindFirst done, win=' + ($null -ne $win)) } catch { L ('FindFirst FAIL ' + $_.Exception.Message); exit 1 }
L 'end'
