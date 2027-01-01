$out = 'C:\Users\oscar\OneDrive\Documents\WinScrub\.smoke\wer.txt'
$lines = @()
try {
  $dirs = Get-ChildItem 'C:\ProgramData\Microsoft\Windows\WER\ReportArchive' -Filter *WinScrub* | Sort-Object LastWriteTime -Descending
  $lines += "DIRS: " + $dirs.Count
  foreach ($x in $dirs) {
    $lines += "DIR " + $x.Name
    try {
      $files = Get-ChildItem -LiteralPath $x.FullName -Force -ErrorAction Stop
      foreach ($f in $files) { $lines += ("  {0}  {1}" -f $f.Name, $f.Length) }
      $r = Join-Path $x.FullName 'Report.wer'
      if (Test-Path -LiteralPath $r) {
        $lines += "--- Report.wer ---"
        $lines += (Get-Content -LiteralPath $r -ErrorAction Stop | Select-Object -First 150)
      }
    } catch { $lines += "  ERR: " + $_.Exception.Message }
  }
} catch { $lines += "OUTER ERR: " + $_.Exception.Message }
Set-Content -Path $out -Value $lines -Encoding UTF8
