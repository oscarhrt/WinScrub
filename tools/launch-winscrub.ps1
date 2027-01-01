# Starts WinScrub detached: the elevated helper launches the GUI with runas and exits,
# so the GUI is not a child of the calling shell.
$exe = 'C:\Users\oscar\OneDrive\Documents\WinScrub\src\WinScrub.Gui\bin\Release\net48\WinScrub.exe'
Start-Process -FilePath $exe -Verb runas
Write-Output 'launched'
