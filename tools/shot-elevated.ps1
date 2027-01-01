param([string]$Spec = '6|cleaner,history,settings,about')
$exe = 'C:\Users\oscar\OneDrive\Documents\WinScrub\src\WinScrub.Gui\bin\Release\net48\WinScrub.exe'
$out = "$env:TEMP\winscrub-shot-out.txt"
$err = "$env:TEMP\winscrub-shot-err.txt"
$log = 'C:\Users\oscar\OneDrive\Documents\WinScrub\tools\shot-elevated.log'
function L($m) { Add-Content -Path $log -Value ((Get-Date -Format 'HH:mm:ss') + ' ' + $m) -Encoding utf8 }
('=== start ===') | Set-Content $log -Encoding utf8
Get-Process WinScrub -ErrorAction SilentlyContinue | ForEach-Object { $_.Kill() }
Start-Sleep -Milliseconds 500
Remove-Item "$env:TEMP\winscrub-page-*.png" -ErrorAction SilentlyContinue
$env:WINSCRUB_SHOT = $Spec
L ('spec=' + $Spec)
$p = Start-Process -FilePath $exe -PassThru -RedirectStandardOutput $out -RedirectStandardError $err
L ('pid=' + $p.Id)
$exited = $p.WaitForExit(60000)
L ('exited=' + $exited)
if (-not $exited) { try { $p.Kill() } catch {} }
if (Test-Path $out) { L ('stdout=' + ((Get-Content $out -Raw) -replace "`r?`n", ' | ')) }
if (Test-Path $err) { L ('stderr=' + ((Get-Content $err -Raw) -replace "`r?`n", ' | ')) }
Get-ChildItem "$env:TEMP\winscrub-page-*.png" -ErrorAction SilentlyContinue | ForEach-Object { L ('shot ' + $_.Name + ' ' + $_.Length) }
L 'done'
