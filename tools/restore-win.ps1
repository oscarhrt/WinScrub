Add-Type -MemberDefinition '[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int n); [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h); [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);' -Name W3 -Namespace U
$p = Get-Process WinScrub -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $p) { Write-Output 'NOT RUNNING'; exit 1 }
Write-Output ("hwnd=" + $p.MainWindowHandle + " iconic=" + [U.W3]::IsIconic($p.MainWindowHandle) + " responding=" + $p.Responding + " title=[" + $p.MainWindowTitle + "]")
if ([U.W3]::IsIconic($p.MainWindowHandle)) { [U.W3]::ShowWindow($p.MainWindowHandle, 9) | Out-Null; Start-Sleep -Milliseconds 500; Write-Output 'restored' }
[U.W3]::SetForegroundWindow($p.MainWindowHandle) | Out-Null
