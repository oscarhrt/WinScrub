param(
    [Parameter(Mandatory = $true)][string]$ScriptPath,
    [string]$ArgLine = ''
)
# Runs another PowerShell script elevated (Verb=runas) and waits for it to finish.
# Used for UIA verification: WinScrub runs elevated (requireAdministrator) and a
# non-elevated UI Automation client cannot see the controls inside its window.
$argList = "-NoProfile -ExecutionPolicy Bypass -File `"$ScriptPath`" $ArgLine".Trim()
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = 'powershell.exe'
$psi.Arguments = $argList
$psi.UseShellExecute = $true
$psi.Verb = 'runas'
$psi.WindowStyle = 'Hidden'
$p = [System.Diagnostics.Process]::Start($psi)
$p.WaitForExit()
Write-Output ("elevated exit=" + $p.ExitCode)
