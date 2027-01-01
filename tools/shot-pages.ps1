param([string]$Spec = '6|cleaner,history,settings,about')
$exe = 'C:\Users\oscar\OneDrive\Documents\WinScrub\src\WinScrub.Gui\bin\Release\net48\WinScrub.exe'
Get-Process WinScrub -ErrorAction SilentlyContinue | ForEach-Object { $_.Kill() }
Start-Sleep -Milliseconds 800
Get-ChildItem "$env:TEMP\winscrub-page-*.png" -ErrorAction SilentlyContinue | Remove-Item -Force
$cmd = "$env:TEMP\winscrub-shot.cmd"
Set-Content -Path $cmd -Encoding ascii -Value @(
  "@echo off",
  "set `"WINSCRUB_SHOT=$Spec`"",
  "`"$exe`" > `"$env:TEMP\winscrub-shot-out.txt`" 2>&1"
)
Start-Process -FilePath $cmd -WindowStyle Hidden
Start-Sleep -Seconds 25
$alive = Get-Process WinScrub -ErrorAction SilentlyContinue
if ($alive) { Write-Output ('STILL ALIVE pid=' + $alive.Id); $alive.Kill() } else { Write-Output 'exited' }
Get-ChildItem "$env:TEMP\winscrub-page-*.png" -ErrorAction SilentlyContinue | ForEach-Object { Write-Output ('shot ' + $_.Name + ' ' + $_.Length) }
if (Test-Path "$env:TEMP\winscrub-shot-out.txt") { Write-Output ('stdout: ' + (Get-Content "$env:TEMP\winscrub-shot-out.txt" -Raw)) }
