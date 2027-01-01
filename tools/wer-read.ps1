$log = 'C:\Users\oscar\OneDrive\Documents\WinScrub\tools\wer-read.log'
("=== " + (Get-Date)) | Set-Content $log
$ev = Get-WinEvent -FilterHashtable @{LogName='Application'; StartTime=(Get-Date).AddHours(-3)} -ErrorAction SilentlyContinue | Where-Object { $_.ProviderName -match 'Application Error|\.NET Runtime|Windows Error Reporting' }
foreach ($e in ($ev | Select-Object -First 12)) {
    ("--- " + $e.TimeCreated + " " + $e.ProviderName + " id=" + $e.Id) | Add-Content $log
    $e.Message.Substring(0, [Math]::Min(1500, $e.Message.Length)) | Add-Content $log
}
$dirs = Get-ChildItem 'C:\ProgramData\Microsoft\Windows\WER\ReportArchive' -ErrorAction SilentlyContinue | Where-Object { $_.Name -match 'WinScrub' } | Sort-Object LastWriteTime -Descending | Select-Object -First 3
foreach ($d in $dirs) {
    ("=== DIR " + $d.FullName) | Add-Content $log
    $wer = Join-Path $d.FullName 'Report.wer'
    if (Test-Path $wer) { Get-Content $wer -TotalCount 60 | Add-Content $log }
}
