param(
    [string]$Phase = 'inspect',
    [string]$Nav = ''
)
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes

$log = 'C:\Users\oscar\OneDrive\Documents\WinScrub\tools\uia-run.log'
function Log($m) { Add-Content -Path $log -Value $m -Encoding utf8 }

$root = [System.Windows.Automation.AutomationElement]::RootElement
$cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, 'WinScrub')
$win = $root.FindFirst([System.Windows.Automation.TreeScope]::Children, $cond)
if (-not $win) { Log 'WINDOW NOT FOUND'; exit 1 }

$ts = [System.Windows.Automation.TreeScope]::Descendants
$btnCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Button)
$cbCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::CheckBox)
$txtCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)

function FindFirstByName($name) {
    $c1 = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    return $win.FindFirst($ts, $c1)
}

function FindBtn($name) {
    $c1 = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $and = New-Object System.Windows.Automation.AndCondition($c1, $btnCond)
    return $win.FindFirst($ts, $and)
}
function FindCb($namePart) {
    $cbs = $win.FindAll($ts, $cbCond)
    foreach ($c in $cbs) {
        if ($c.Current.Name -like "*$namePart*") { return $c }
    }
    return $null
}
function Click($el) {
    $inv = $el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
    $inv.Invoke()
}
function Toggle($el, $want) {
    $tg = $el.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
    if ($tg.ToggleState -ne $want) { $tg.Toggle() ; Start-Sleep -Milliseconds 400 }
}
function ClickPoint($el) {
    $r = $el.Current.BoundingRectangle
    Add-Type -MemberDefinition '[DllImport("user32.dll")] public static extern void SetCursorPos(int x, int y); [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint dx, uint dy, uint d, UIntPtr e);' -Name M -Namespace W2
    [W2.M]::SetCursorPos([int]($r.X + $r.Width/2), [int]($r.Y + $r.Height/2))
    Start-Sleep -Milliseconds 150
    [W2.M]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero)
    [W2.M]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero)
}

Log ("=== PHASE " + $Phase + " ===")

if ($Phase -eq 'inspect') {
    $btns = $win.FindAll($ts, $btnCond)
    foreach ($b in $btns) { Log ('BTN: ' + $b.Current.Name) }
    $cbs = $win.FindAll($ts, $cbCond)
    foreach ($c in $cbs) {
        $tg = $c.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
        Log ('CB: state=' + $tg.ToggleState + ' name=' + $c.Current.Name)
    }
    $txtCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $txts = $win.FindAll($ts, $txtCond)
    foreach ($t in $txts) { if ($t.Current.Name -match 'Scan|Clean|Start|categories|items selected|Estimate|selected') { Log ('TXT: ' + $t.Current.Name) } }
    exit 0
}

if ($Phase -eq 'select') {
    # Uncheck all item checkboxes first, then select a small deterministic set
    $cbs = $win.FindAll($ts, $cbCond)
    $itemCbs = @()
    foreach ($c in $cbs) { if (-not $c.Current.Name) { $itemCbs += $c } }
    foreach ($c in $itemCbs) { Toggle $c ([System.Windows.Automation.ToggleState]::Off) }
    Log ('Item checkboxes found: ' + $itemCbs.Count)
    # Select the first two item rows (row checkbox is the unnamed one inside each row)
    if ($itemCbs.Count -ge 2) {
        Toggle $itemCbs[0] ([System.Windows.Automation.ToggleState]::On)
        Toggle $itemCbs[1] ([System.Windows.Automation.ToggleState]::On)
        Log 'Selected first two items'
    }
    exit 0
}

if ($Phase -eq 'run') {
    $scan = FindBtn 'Scan'
    if (-not $scan) { $scan = FindBtn 'Start Scan' }
    if (-not $scan) { Log 'Scan button NOT FOUND'; exit 1 }
    Click $scan
    Log 'Clicked Scan'
    exit 0
}

if ($Phase -eq 'clearsel') {
    $b = FindBtn 'Clear selection'
    if (-not $b) { Log 'Clear selection NOT FOUND'; exit 1 }
    Click $b
    Log 'Clicked Clear selection'
    Start-Sleep -Milliseconds 800
    $cbs = $win.FindAll($ts, $cbCond)
    $n = 0
    foreach ($c in $cbs) { if (-not $c.Current.Name) { ClickPoint $c; Start-Sleep -Milliseconds 250; $n++ } }
    Log ('Clicked ' + $n + ' item checkboxes to clear')
    exit 0
}

if ($Phase -eq 'pick2') {
    $cbs = $win.FindAll($ts, $cbCond)
    $items = @()
    foreach ($c in $cbs) { if (-not $c.Current.Name) { $items += $c } }
    if ($items.Count -lt 2) { Log ('only ' + $items.Count + ' item checkboxes'); exit 1 }
    ClickPoint $items[0]; Start-Sleep -Milliseconds 400
    ClickPoint $items[1]; Start-Sleep -Milliseconds 400
    Log 'Picked first two item checkboxes by click'
    # read footer
    $txtCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $txts = $win.FindAll($ts, $txtCond)
    foreach ($t in $txts) { if ($t.Current.Name -match 'Selected') { Log ('FOOTER: ' + $t.Current.Name) } }
    exit 0
}

if ($Phase -eq 'snapshot') {
    $txtCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $txts = $win.FindAll($ts, $txtCond)
    foreach ($t in $txts) { Log ('TXT: ' + $t.Current.Name) }
    $btns = $win.FindAll($ts, $btnCond)
    foreach ($b in $btns) { Log ('BTN: ' + $b.Current.Name) }
    exit 0
}

if ($Phase -eq 'clean') {
    $b = FindBtn 'Clean'
    if (-not $b) {
        # Clean button name is 'Clean (932.13 MB)' etc. — match by prefix
        $btns = $win.FindAll($ts, $btnCond)
        foreach ($x in $btns) { if ($x.Current.Name -like 'Clean *') { $b = $x } }
    }
    if (-not $b) { Log 'Clean button NOT FOUND'; exit 1 }
    Click $b
    Log 'Clicked Clean'
    Start-Sleep -Seconds 3
    # Look for a dialog window (child window of WinScrub)
    $dlgCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window)
    $dlgs = $win.FindAll([System.Windows.Automation.TreeScope]::Children, $dlgCond)
    Log ('Dialogs found: ' + $dlgs.Count)
    foreach ($d in $dlgs) {
        Log ('DLG: ' + $d.Current.Name)
        $dts = $d.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
        foreach ($e in $dts) {
            $n = $e.Current.Name
            if ($n) { Log ('  EL: ' + $e.Current.ControlType.ProgrammaticName + ' name=' + $n) }
        }
    }
    exit 0
}

if ($Phase -eq 'scanwait') {
    $scan = FindBtn 'Scan'
    if (-not $scan) { Log 'Scan button NOT FOUND'; exit 1 }
    Click $scan
    Log 'Clicked Scan (scanwait)'
    $becameBusy = $false
    for ($i = 0; $i -lt 90; $i++) {
        Start-Sleep -Milliseconds 700
        $scan = FindBtn 'Scan'
        if (-not $scan) { Log 'Scan button vanished'; break }
        $en = $scan.Current.IsEnabled
        if (-not $en) { $becameBusy = $true }
        if ($becameBusy -and $en) { break }
        if (-not $becameBusy -and $i -ge 6) { break }
    }
    Log ('busy observed: ' + $becameBusy + ' after ' + $i + ' ticks')
    Start-Sleep -Milliseconds 800
    $txts = $win.FindAll($ts, $txtCond)
    foreach ($t in $txts) { if ($t.Current.Name -match 'Ready|Scan|Failed|Selected|selected') { Log ('AFTER-SCAN TXT: ' + $t.Current.Name) } }
    exit 0
}

if ($Phase -eq 'dialogcancel') {
    $dlgCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window)
    $dlgs = $win.FindAll([System.Windows.Automation.TreeScope]::Children, $dlgCond)
    Log ('Dialogs: ' + $dlgs.Count)
    foreach ($d in $dlgs) {
        Log ('DLG: ' + $d.Current.Name)
        $dts = $d.FindAll([System.Windows.Automation.TreeScope]::Descendants, $btnCond)
        foreach ($bb in $dts) {
            Log ('  DBTN: [' + $bb.Current.Name + ']')
            if ($bb.Current.Name -eq 'Cancel') {
                $inv = $bb.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
                $inv.Invoke()
                Log 'Clicked Cancel in dialog'
                break
            }
        }
    }
    Start-Sleep -Milliseconds 800
    exit 0
}

if ($Phase -eq 'cleanaccept') {
    $b = FindBtn 'Clean'
    if (-not $b) {
        $btns = $win.FindAll($ts, $btnCond)
        foreach ($x in $btns) { if ($x.Current.Name -like 'Clean (*') { $b = $x } }
    }
    if (-not $b) { Log 'Clean button NOT FOUND'; exit 1 }
    $inv = $b.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
    $inv.Invoke()
    Log 'Clicked Clean'
    Start-Sleep -Seconds 2
    $dlgCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window)
    $dlgs = $win.FindAll([System.Windows.Automation.TreeScope]::Children, $dlgCond)
    Log ('Dialogs: ' + $dlgs.Count)
    foreach ($d in $dlgs) {
        Log ('DLG: ' + $d.Current.Name)
        $dbtns = $d.FindAll([System.Windows.Automation.TreeScope]::Descendants, $btnCond)
        foreach ($bb in $dbtns) {
            Log ('  DBTN: [' + $bb.Current.Name + ']')
            if ($bb.Current.Name -eq 'Clean') {
                $inv2 = $bb.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
                $inv2.Invoke()
                Log 'Invoked Clean in confirm dialog'
                break
            }
        }
    }
    exit 0
}

if ($Phase -eq 'waitclean') {
    for ($i = 0; $i -lt 60; $i++) {
        Start-Sleep -Seconds 1
        $dlgCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window)
        $dlgs = $win.FindAll([System.Windows.Automation.TreeScope]::Children, $dlgCond)
        if ($dlgs.Count -gt 0) {
            $names = @()
            foreach ($d in $dlgs) { $names += $d.Current.Name }
            Log ('T+' + $i + 's dialogs: ' + ($names -join ', '))
        }
        $txts = $win.FindAll($ts, $txtCond)
        foreach ($t in $txts) { if ($t.Current.Name -match 'Ready|Scan finished|Cleaning|Clean finished|Failed|Restoring') { Log ('T+' + $i + 's TXT: ' + $t.Current.Name) } }
    }
    exit 0
}

if ($Phase -eq 'continue') {
    $dlgCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window)
    $dlgs = $win.FindAll([System.Windows.Automation.TreeScope]::Children, $dlgCond)
    Log ('Dialogs: ' + $dlgs.Count)
    foreach ($d in $dlgs) {
        Log ('DLG: ' + $d.Current.Name)
        $dbtns = $d.FindAll([System.Windows.Automation.TreeScope]::Descendants, $btnCond)
        foreach ($bb in $dbtns) {
            Log ('  DBTN: [' + $bb.Current.Name + ']')
            if ($bb.Current.Name -eq 'Continue') {
                $inv = $bb.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
                $inv.Invoke()
                Log 'Invoked Continue'
                break
            }
        }
    }
    exit 0
}

if ($Phase -eq 'dialogdump') {
    $dlgCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window)
    $dlgs = $win.FindAll([System.Windows.Automation.TreeScope]::Children, $dlgCond)
    Log ('Dialogs found: ' + $dlgs.Count)
    foreach ($d in $dlgs) {
        Log ('DLG: ' + $d.Current.Name)
        $dts = $d.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
        foreach ($e in $dts) {
            $n = $e.Current.Name
            if ($n) { Log ('  EL: ' + $e.Current.ControlType.ProgrammaticName + ' name=' + $n) }
        }
    }
    exit 0
}

if ($Phase -eq 'acceptdialog') {
    $dlgCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window)
    $dlgs = $win.FindAll([System.Windows.Automation.TreeScope]::Children, $dlgCond)
    Log ('Dialogs: ' + $dlgs.Count)
    foreach ($d in $dlgs) {
        Log ('DLG: ' + $d.Current.Name)
        $dts = $d.FindAll([System.Windows.Automation.TreeScope]::Descendants, $btnCond)
        Log ('Dialog buttons: ' + $dts.Count)
        foreach ($bb in $dts) { Log ('  DBTN: name=[' + $bb.Current.Name + '] auto=' + $bb.Current.AutomationId + ' rect=' + $bb.Current.BoundingRectangle.ToString()) }
        # click any button whose name contains Clean (case-insensitive), else press Enter on dialog
        $clicked = $false
        foreach ($bb in $dts) {
            if ($bb.Current.Name -match 'Clean' -and $bb.Current.Name -notmatch 'Cancel') {
                # real mouse click at button center — InvokePattern was unreliable on this dialog
                ClickPoint $bb
                Log ('ClickPoint dialog button: [' + $bb.Current.Name + '] at ' + $bb.Current.BoundingRectangle.ToString())
                $clicked = $true
                break
            }
        }
        if (-not $clicked) {
            # fallback: focus dialog, send Enter
            $h2 = [IntPtr]$d.Current.NativeWindowHandle
            [W.U32]::SetForegroundWindow($h2) | Out-Null
            Start-Sleep -Milliseconds 500
            Add-Type -AssemblyName System.Windows.Forms
            [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
            Log 'Sent ENTER to dialog (fallback)'
        }
    }
    exit 0
}

if ($Phase -eq 'selectone') {
    # Clear selection first via button, then click exactly the row checkbox whose row contains 'Thumbnail Cache'
    $clr = FindBtn 'Clear selection'
    if ($clr) { Click $clr; Log 'Clicked Clear selection'; Start-Sleep -Milliseconds 1200 }
    $rows = $win.FindAll($ts, [System.Windows.Automation.Condition]::TrueCondition)
    $target = $null
    foreach ($e in $rows) {
        if ($e.Current.ControlType.ProgrammaticName -eq 'ControlType.ListItem' -and $e.Current.Name -match 'CleanItemRow') {
            $txts = $e.FindAll([System.Windows.Automation.TreeScope]::Descendants, $txtCond)
            foreach ($t in $txts) {
                if ($t.Current.Name -eq 'Thumbnail Cache') { $target = $e }
            }
        }
    }
    if (-not $target) { Log 'Thumbnail Cache row NOT FOUND'; exit 1 }
    $cbs = $target.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cbCond)
    if ($cbs.Count -lt 1) { Log 'No checkbox inside row'; exit 1 }
    $tg = $cbs[0].GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
    Log ('Toggle before: ' + $tg.Current.ToggleState)
    $tg.Toggle()
    Log 'Toggled Thumbnail Cache row checkbox'
    Start-Sleep -Milliseconds 1200
    $tg2 = $cbs[0].GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
    Log ('Toggle after: ' + $tg2.Current.ToggleState)
    $txtCond2 = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $txts2 = $win.FindAll($ts, $txtCond2)
    foreach ($t in $txts2) { if ($t.Current.Name -match '^Selected') { Log ('FOOTER: ' + $t.Current.Name) } }
    exit 0
}

if ($Phase -eq 'pickrecycle') {
    # Clear selection, then select exactly the Recycle Bin row
    $clr = FindBtn 'Clear selection'
    if ($clr) { Click $clr; Log 'Clicked Clear selection'; Start-Sleep -Milliseconds 1200 }
    $rows = $win.FindAll($ts, [System.Windows.Automation.Condition]::TrueCondition)
    $target = $null
    foreach ($e in $rows) {
        if ($e.Current.ControlType.ProgrammaticName -eq 'ControlType.ListItem' -and $e.Current.Name -match 'CleanItemRow') {
            $txts = $e.FindAll([System.Windows.Automation.TreeScope]::Descendants, $txtCond)
            foreach ($t in $txts) {
                if ($t.Current.Name -eq 'Recycle Bin') { $target = $e }
            }
        }
    }
    if (-not $target) { Log 'Recycle Bin row NOT FOUND'; exit 1 }
    $cbs = $target.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cbCond)
    if ($cbs.Count -lt 1) { Log 'No checkbox inside row'; exit 1 }
    ClickPoint $cbs[0]
    Log 'Clicked Recycle Bin row checkbox'
    Start-Sleep -Milliseconds 1200
    $txtCond2 = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Text)
    $txts2 = $win.FindAll($ts, $txtCond2)
    foreach ($t in $txts2) { if ($t.Current.Name -match '^Selected') { Log ('FOOTER: ' + $t.Current.Name) } }
    exit 0
}

if ($Phase -eq 'closesummary') {
    $dlgCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window)
    $dlgs = $win.FindAll([System.Windows.Automation.TreeScope]::Children, $dlgCond)
    Log ('Dialogs: ' + $dlgs.Count)
    foreach ($d in $dlgs) {
        $dbtns = $d.FindAll([System.Windows.Automation.TreeScope]::Descendants, $btnCond)
        foreach ($bb in $dbtns) {
            if ($bb.Current.Name -eq 'Close') {
                ClickPoint $bb
                Log 'Clicked Close in summary dialog'
                break
            }
        }
    }
    Start-Sleep -Milliseconds 800
    $txts = $win.FindAll($ts, $txtCond)
    foreach ($t in $txts) { if ($t.Current.Name -match 'Ready|Clean|Scan|Freed') { Log ('AFTER-CLOSE TXT: ' + $t.Current.Name) } }
    exit 0
}

if ($Phase -eq 'nav') {
    $rbCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::RadioButton)
    foreach ($name in @('History','Settings','About')) {
        $rb = FindFirstByName $name
        if (-not $rb) { Log ("NAV NOT FOUND: " + $name); continue }
        Click $rb
        Start-Sleep -Milliseconds 1500
        $txts = $win.FindAll($ts, $txtCond)
        $sample = @()
        foreach ($t in $txts) { if ($t.Current.Name.Length -gt 0) { $sample += $t.Current.Name } }
        Log ('NAV ' + $name + ': ' + (($sample | Select-Object -First 12) -join ' | '))
    }
    exit 0
}

if ($Phase -eq 'closesummary2') {
    $dlgCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window)
    $dlgs = $win.FindAll([System.Windows.Automation.TreeScope]::Children, $dlgCond)
    Log ('Dialogs: ' + $dlgs.Count)
    foreach ($d in $dlgs) {
        Log ('DLG: ' + $d.Current.Name + ' rect=' + $d.Current.BoundingRectangle.ToString())
        $dbtns = $d.FindAll([System.Windows.Automation.TreeScope]::Descendants, $btnCond)
        foreach ($bb in $dbtns) {
            Log ('  DBTN: [' + $bb.Current.Name + '] rect=' + $bb.Current.BoundingRectangle.ToString())
            if ($bb.Current.Name -eq 'Close') {
                try {
                    $inv = $bb.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
                    $inv.Invoke()
                    Log 'Invoked Close (InvokePattern)'
                } catch { Log ('Invoke failed: ' + $_.Exception.Message) }
            }
        }
    }
    Start-Sleep -Milliseconds 1200
    $dlgs2 = $win.FindAll([System.Windows.Automation.TreeScope]::Children, $dlgCond)
    Log ('Dialogs after: ' + $dlgs2.Count)
    exit 0
}

if ($Phase -eq 'nav2') {
    foreach ($name in @('History','Settings','About')) {
        $rb = FindFirstByName $name
        if (-not $rb) { Log ("NAV NOT FOUND: " + $name); continue }
        ClickPoint $rb
        Start-Sleep -Milliseconds 2000
        $sel = $rb.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected
        $txts = $win.FindAll($ts, $txtCond)
        $sample = @()
        foreach ($t in $txts) { if ($t.Current.Name.Length -gt 0) { $sample += ($t.Current.Name -replace '\s+',' ') } }
        Log ('NAV2 ' + $name + ' selected=' + $sel + ' texts=' + (($sample | Select-Object -First 14) -join ' | '))
    }
    exit 0
}

if ($Phase -eq 'nav3') {
    foreach ($name in @('History','Settings','About')) {
        $rb = FindFirstByName $name
        if (-not $rb) { Log ("NAV NOT FOUND: " + $name); continue }
        try {
            $sel = $rb.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
            $sel.Select()
            Log ('Selected via SelectionItemPattern: ' + $name)
        } catch { Log ('Select failed: ' + $_.Exception.Message) }
        Start-Sleep -Milliseconds 1500
        $txts = $win.FindAll($ts, $txtCond)
        $sample = @()
        foreach ($t in $txts) { if ($t.Current.Name.Length -gt 0) { $sample += ($t.Current.Name -replace '\s+',' ') } }
        Log ('NAV3 ' + $name + ' texts=' + (($sample | Select-Object -First 10) -join ' | '))
    }
    exit 0
}

if ($Phase -eq 'nav4') {
    $rb = FindFirstByName 'History'
    Log ('before selected=' + $rb.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected)
    try { $inv = $rb.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern); $inv.Invoke(); Log 'Invoked History' } catch { Log ('Invoke err: ' + $_.Exception.Message) }
    Start-Sleep -Milliseconds 1800
    Log ('after invoke selected=' + $rb.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected)
    ClickPoint $rb
    Start-Sleep -Milliseconds 1800
    Log ('after clickpoint selected=' + $rb.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected)
    $rb2 = FindFirstByName 'Settings'
    try { $inv2 = $rb2.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern); $inv2.Invoke(); Log 'Invoked Settings' } catch { Log ('Invoke err: ' + $_.Exception.Message) }
    Start-Sleep -Milliseconds 1800
    Log ('settings after invoke selected=' + $rb2.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected)
    exit 0
}

if ($Phase -eq 'navsel') {
    $target = $null
    $args = $null
    $target = $Nav
    if (-not $target) { Log 'Nav arg not set'; exit 1 }
    $rb = FindFirstByName $target
    if (-not $rb) { Log ("NAV NOT FOUND: " + $target); exit 1 }
    $sel = $rb.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
    $sel.Select()
    Log ('Selected: ' + $target)
    Start-Sleep -Milliseconds 1500
    exit 0
}

if ($Phase -eq 'histselect') {
    $items = $win.FindAll($ts, [System.Windows.Automation.Condition]::TrueCondition)
    $first = $null
    foreach ($e in $items) {
        if ($e.Current.ControlType.ProgrammaticName -eq 'ControlType.ListItem') { $first = $e; break }
    }
    if (-not $first) { Log 'No ListItem found'; exit 1 }
    Log ('ListItem name=' + $first.Current.Name + ' rect=' + $first.Current.BoundingRectangle.ToString())
    try {
        $sel = $first.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
        $sel.Select()
        Log 'Selected first ListItem via SelectionItemPattern'
    } catch { Log ('Select failed: ' + $_.Exception.Message) }
    Start-Sleep -Milliseconds 1500
    $txts = $win.FindAll($ts, $txtCond)
    $sample = @()
    foreach ($t in $txts) { if ($t.Current.Name.Length -gt 0) { $sample += ($t.Current.Name -replace '\s+',' ') } }
    Log ('HIST texts=' + (($sample | Select-Object -First 25) -join ' | '))
    exit 0
}
