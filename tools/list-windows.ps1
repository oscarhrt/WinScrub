Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$log = 'C:\Users\oscar\OneDrive\Documents\WinScrub\tools\windows.log'
$root=[System.Windows.Automation.AutomationElement]::RootElement
$wins=$root.FindAll([System.Windows.Automation.TreeScope]::Children,[System.Windows.Automation.Condition]::TrueCondition)
$out = @()
$wsPid = (Get-Process WinScrub -ErrorAction SilentlyContinue | Select-Object -First 1).Id
foreach($w in $wins){ $n=$w.Current.Name; $p=$w.Current.ProcessId; $cls=$w.Current.ClassName; $out += ("WINDOW: [" + $n + "] pid=" + $p + " class=" + $cls) }
Set-Content -Path $log -Value $out -Encoding utf8
