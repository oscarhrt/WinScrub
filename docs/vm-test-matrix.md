# VM test matrix

Status: **executed, passed 2027-01-01** on x64 — Windows 11, Windows 10, Windows 8.1 and
Windows 7 SP1 all passed install → clean → uninstall (rows 1–4 of the matrix below). The
runbook remains as the checklist for re-runs and for the optional rows 5–6 (arm64, x86).

This runbook was promoted from the "Plan the Windows 7/8 VM test matrix" open item in
[roadmap.md](roadmap.md) so the M4 exit criteria (install → clean → uninstall verified in
VMs) and the 1.0 definition of done (Windows 7 SP1, 8.1, 10, 11 verified in VMs for GUI
and CLI) are checkable.

The build machine (GMKTEC, this session's host) has no Hyper-V enabled, no VMware
Workstation/VirtualBox/`vmrun`, and no `qemu`. VM verification therefore runs on a
separate virtualization host, manually or in CI. This document is the checklist for that
host; nothing here runs unattended on the build machine.

## 1. Matrix

One architecture minimum per OS; x64 is the primary target and is required everywhere.

| # | OS | Arch | GUI | CLI | Installer | Portable | .NET path |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 1 | Windows 11 23H2+ | x64 | required | required | required | required | net10 self-contained |
| 2 | Windows 10 22H2 | x64 | required | required | required | required | net10 self-contained |
| 3 | Windows 8.1 (with updates) | x64 | required | required | required | required | net48 |
| 4 | Windows 7 SP1 | x64 | required | required | required | required | net48 (+ .NET 4.8 bootstrap) |
| 5 | Windows 11 | arm64 | optional | required | required | optional | net10 self-contained |
| 6 | Windows 10 | x86 | optional | required | required | optional | net10 self-contained |

x86 and arm64 are secondary: they must install and run the CLI; the GUI is exercised on
the host they are available on. If an ARM64 VM is unavailable, arm64 is covered by
installing the arm64 build on real ARM64 hardware once, and x86 is covered on any x64 VM
through WOW64.

## 2. Per-VM procedure

Run this for each matrix row, in this order, with a fresh snapshot before starting.

1. **Snapshot** the VM (so each run is reproducible and clean).
2. **Install** the installer (`WinScrub-<ver>-<arch>-setup.exe`) built from the same
   staging payloads under test.
   - On Windows 7 SP1 with no .NET 4.8, confirm the bundled `NDP48-x86-x64-AllOS-ENU.exe`
     bootstrap runs (requires network) and the app then starts.
   - On Windows 10/11, confirm the net10 payload is installed (no .NET 4.8 bootstrap).
3. **CLI smoke**: `cli.winscrub.exe version`, `--help`, then `scan --json` and
   `clean --yes --json` against a test profile, and confirm the JSON exit codes match
   the table in `docs/architecture.md` (0 success, 1 general failure, 2 invalid
   arguments, 3 administrator rights).
4. **GUI smoke**: launch `WinScrub.exe`, navigate Cleaner → History → Settings → About,
   run a scan and a clean of a safe item (e.g. the temporary-files item), and confirm no
   crash and no WER entry (check `%LOCALAPPDATA%\Microsoft\Windows\WER\ReportArchive`).
5. **Uninstall**: uninstall from Control Panel / Settings, confirm `{app}` is removed and
   no `WinScrub` process remains.
6. **Portable**: extract the portable ZIP, run `WinScrub.exe` and `cli.winscrub.exe` from
   the folder, confirm settings and history stay beside the executable, then delete the
   folder.
7. **Record**: OS build (`winver`), arch, installer/portable filenames and SHA256, pass
   or fail, and the WER/screenshot evidence path.

## 3. Evidence

Save per-row evidence into `.smoke/vm/`:

- `vm-<os>-<arch>-cli.log` — CLI output.
- `vm-<os>-<arch>-gui-*.png` — one screenshot per GUI page.
- `vm-<os>-<arch>-install.txt` — installer result notes.
- `vm-<os>-<arch>-uninstall.txt` — uninstall result notes.
- `vm-<os>-<arch>-wer.txt` — `readwer.ps1` output (empty on success).

`tools/readwer.ps1` and `tools/smoke-gui.ps1` (launch/activate/keys/shot/kill) already
exist for the Windows 10/11 host; on the VM host, prefer the same scripts run inside the
guest.

## 4. Exit criteria

M4 is done when rows 1–4 all pass install → clean → uninstall. 1.0 is done when all rows
that have a host pass, and x86/ARM64 installers and portables are produced by CI (the
production of those artifacts is CI, not the VM matrix).

## 5. Windows 7 / 8.1 provisioning notes

- Use the x64 ISO with SP1/Update rollups slipstreamed where possible (WinScrub's WPF GUI
  on net48 needs .NET 4.8, which itself needs the platform updates).
- Enable the network adapter so the .NET 4.8 bootstrap can fetch components.
- Disable automatic Windows Update reboot prompts for the run duration.
- For Windows 7, install the SHA-2 code-signing update and .NET 4.8 before the smoke
  run; the installer's bootstrap covers .NET but not the SHA-2 update, which the OS
  must have for signature verification of the app binaries.
