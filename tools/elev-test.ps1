$log = (Join-Path $PSScriptRoot '')
Add-Content -Path $log -Value ("ran at " + (Get-Date -Format o) + " user=" + [Environment]::UserName + " admin=" + (New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) -Encoding utf8
