# Starts WinScrub detached: the elevated helper launches the GUI with runas and exits,
# so the GUI is not a child of the calling shell.
$exe = (Join-Path (Split-Path -Parent $PSScriptRoot) '')
Start-Process -FilePath $exe -Verb runas
Write-Output 'launched'
