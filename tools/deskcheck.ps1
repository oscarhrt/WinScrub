Add-Type -MemberDefinition @'
[DllImport("user32.dll")] public static extern IntPtr OpenInputDesktop(uint f, bool i, uint a);
[DllImport("user32.dll")] public static extern IntPtr GetThreadDesktop(uint id);
[DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
[DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern bool GetUserObjectInformation(IntPtr h, int idx, System.Text.StringBuilder buf, int len, out int needed);
[DllImport("user32.dll")] public static extern bool CloseDesktop(IntPtr h);
'@ -Name D1 -Namespace W9
$h = [W9.D1]::OpenInputDesktop(0, $false, 0x0001)
$sb = New-Object System.Text.StringBuilder 256
$need = 0
if ($h -ne [IntPtr]::Zero) {
  [W9.D1]::GetUserObjectInformation($h, 2, $sb, 512, [ref]$need) | Out-Null
  Write-Output ("input desktop = " + $sb.ToString())
  [W9.D1]::CloseDesktop($h) | Out-Null
} else { Write-Output "OpenInputDesktop failed" }
$h2 = [W9.D1]::GetThreadDesktop([W9.D1]::GetCurrentThreadId())
$sb2 = New-Object System.Text.StringBuilder 256
[W9.D1]::GetUserObjectInformation($h2, 2, $sb2, 512, [ref]$need) | Out-Null
Write-Output ("thread desktop = " + $sb2.ToString())
