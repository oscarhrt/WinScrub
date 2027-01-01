Get-Process WinScrub -ErrorAction SilentlyContinue | ForEach-Object { $_.Kill(); "killed $($_.Id)" }
