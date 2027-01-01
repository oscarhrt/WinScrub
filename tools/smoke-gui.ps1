param([string]$Action = "launch", [string]$OutFile = "C:\Users\oscar\WinScrub-main.png")
Add-Type -AssemblyName System.Drawing

function Get-WinScrub {
    Get-Process WinScrub -ErrorAction SilentlyContinue | Select-Object -First 1
}

$wshell = New-Object -ComObject WScript.Shell

switch ($Action) {
    "launch" {
        Start-Process 'C:\Users\oscar\OneDrive\Documents\WinScrub\src\WinScrub.Gui\bin\Release\net48\WinScrub.exe'
        Start-Sleep -Seconds 12
        $p = Get-WinScrub
        if (-not $p) { Write-Output 'EXITED_EARLY'; exit 1 }
        Write-Output ("ALIVE pid=" + $p.Id + " title=[" + $p.MainWindowTitle + "]")
    }
    "activate" {
        $p = Get-WinScrub
        if (-not $p) { Write-Output 'NOT_RUNNING'; exit 1 }
        $ok = $wshell.AppActivate($p.Id)
        Write-Output ("activate=" + $ok)
    }
    "keys" {
        $p = Get-WinScrub
        if (-not $p) { Write-Output 'NOT_RUNNING'; exit 1 }
        $wshell.AppActivate($p.Id) | Out-Null
        Start-Sleep -Milliseconds 600
        $wshell.SendKeys("{TAB}")
        Start-Sleep -Milliseconds 300
        $wshell.SendKeys(" ")
        Start-Sleep -Seconds 4
        $p2 = Get-WinScrub
        if ($p2) { Write-Output ("ALIVE_after title=[" + $p2.MainWindowTitle + "]") } else { Write-Output 'EXITED_after_keys' }
    }
    "shot" {
        $p = Get-WinScrub
        if (-not $p) { Write-Output 'NOT_RUNNING'; exit 1 }
        Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public class Cap4 {
  [DllImport("gdi32.dll")] public static extern bool BitBlt(IntPtr hDest, int x, int y, int w, int h, IntPtr hSrc, int x1, int y1, int rop);
  [DllImport("user32.dll")] public static extern IntPtr GetWindowDC(IntPtr h);
  [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr hdc);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  public struct RECT { public int L, T, R, B; }
}
'@
        $mh = $p.MainWindowHandle
        $rect = New-Object Cap4+RECT
        [Cap4]::GetWindowRect($mh, [ref]$rect) | Out-Null
        $w = $rect.R - $rect.L
        $hh = $rect.B - $rect.T
        Write-Output ("size=" + $w + "x" + $hh)
        if ($w -gt 0 -and $hh -gt 0) {
            $bmp = New-Object System.Drawing.Bitmap $w, $hh
            $g = [System.Drawing.Graphics]::FromImage($bmp)
            $hdcDest = $g.GetHdc()
            $hdcSrc = [Cap4]::GetWindowDC($mh)
            $ok = [Cap4]::BitBlt($hdcDest, 0, 0, $w, $hh, $hdcSrc, 0, 0, 0xCC0020)
            [Cap4]::ReleaseDC($mh, $hdcSrc) | Out-Null
            $g.ReleaseHdc($hdcDest)
            $g.Dispose()
            Write-Output ("bitblt=" + $ok)
            if ($ok) { $bmp.Save($OutFile, [System.Drawing.Imaging.ImageFormat]::Png); Write-Output ("saved " + $OutFile) }
            $bmp.Dispose()
        }
    }
    "kill" {
        if (Get-WinScrub) { (Get-WinScrub).Kill() | Out-Null; Start-Sleep 1 }
        Write-Output 'killed'
    }
}
