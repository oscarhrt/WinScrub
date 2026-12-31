# WinScrub Cleanup Items Draft

Status: draft for user review, 2026-12-30.
Source: `Planning.txt` (updated, 33 entries) plus suggested additions marked `[proposed]`.

This file is the working list for review before coding starts. Risk levels follow the
agreed model: **safe** (checked by default), **caution** (manual selection, warning and
secondary confirmation), **advanced** (high risk, secondary confirmation and explicit
impact text). The agreed rule is that only safe items are checked by default.

Each row lists the item id, the display name, risk, default selection, handler, scope
(which drives and users are touched), and notes. Paths use placeholders:
`%LOCALAPPDATA%`, `%APPDATA%`, `%WINDIR%`, `%PROGRAMDATA%`, `%TEMP%`, `<user>`.

## Existing Planning.txt entries

| id | Name | Risk | Default | Handler | Scope and paths | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| `terminal-server-cache` | Terminal Server Client Cache | safe | yes | files | `%LOCALAPPDATA%\Microsoft\Terminal Server Client\Cache` | RDP bitmap cache; rebuilt on next connection |
| `windows-update-cache` | Windows Update Cache | caution | no | files | `%WINDIR%\SoftwareDistribution\Download` | System drive only; no service stop; locked files skipped |
| `wininet-cache` | Web Cache (Internet Cache) | safe | yes | browserCache | WinINET `INetCache` for current user | Windows system web cache; part of Browser Cache (see below) |
| `cookies` | Cookies | caution | no | browserCache | WinINET `INetCookies`, Chrome, Edge, Firefox cookie stores | Signs the user out of sites; caution per user decision (2026-12-31) |
| `thumbnail-cache` | Thumbnail Cache | safe | yes | files | `%LOCALAPPDATA%\Microsoft\Windows\Explorer\thumbcache_*.db` | Current user |
| `d3d-shader-cache` | D3D Shader Cache | safe | yes | files | `%LOCALAPPDATA%\D3DSCache` | Shader cache; games rebuild it |
| `dotnet-assembly-cache` | .NET Assembly Cache | safe | yes | files | `%TEMP%\Temporary ASP.NET Files`, `%LOCALAPPDATA%\Microsoft\dotnet\` caches | Current user; does not touch the GAC or installed frameworks |
| `delivery-optimization-cache` | Delivery Optimization Cache | safe | yes | files | `%WINDIR%\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache` | System drive only; needs admin |
| `winsxs-outdated` | Outdated WinSxS Files | caution | no | dism | `DISM /Online /Cleanup-Image /StartComponentCleanup` | Slow; no `/ResetBase` unless the user opts in in the confirmation dialog |
| `invalid-appx-packages` | Invalid App Packages | caution | no | appx | AppX packages that are no longer registered | Never touches registered packages |
| `windows-logs` | Windows Logs | caution | no | files | `%WINDIR%\Logs`, `%WINDIR%\System32\winevt\Logs` (in-use files skipped) | Clearing event logs loses audit history; warn in confirmation |
| `windows-error-reports` | Windows Error Reports | safe | yes | files | `%PROGRAMDATA%\Microsoft\Windows\WER\ReportQueue`, `ReportArchive`, user WER folders | Queue and archive only |
| `diagnostic-data` | Diagnostic Data | caution | no | files | `%PROGRAMDATA%\Microsoft\Diagnosis` | Affects diagnostics and feedback data |
| `crash-dumps` | Crash Dump Files (.dmp) | safe | yes | files | `%LOCALAPPDATA%\CrashDumps`, `%WINDIR%\Minidump` | Per-user and system minidumps |
| `windows-defender-scan` | Windows Defender Scan | caution | no | files | Defender scan cache and definition-file leftovers | Never touches active definitions |
| `winsxs-temp` | WinSxS Temporary Files | safe | yes | files | `%WINDIR%\WinSxS\Temp` | System drive only; admin |
| `windows-temp` | System Temporary Files | safe | yes | files | `%WINDIR%\Temp` | System drive only; admin; locked files skipped |
| `system-dump` | System Dump Files | caution | no | files | `%WINDIR%\MEMORY.DMP`, `%WINDIR%\Minidump` | Warns the user; `MEMORY.DMP` can be large |
| `recycle-bin` | Recycle Bin | safe | yes | recycleBin | Windows Recycle Bin, selected drives only | Empties the Windows Recycle Bin; permanent |
| `all-temp` | All Temporary Files | safe | yes | files | Current user `%TEMP%` (+ system temp items above) | Current user only; deduplicates against specific items |
| `prefetch` | Prefetch Files | safe | yes | files | `%WINDIR%\Prefetch` | Rebuilt by Windows; can slow first launches |
| `nuget-cache` | NuGet Cache | safe | yes | files | `%LOCALAPPDATA%\NuGet\v3-cache`, `%LOCALAPPDATA%\NuGet\plugins-cache` | HTTP/plugin cache; keeps the global packages folder unless the user opts in |
| `maven-gradle-cache` | Maven / Gradle Cache | caution | no | files | `<user>\.m2\repository`, `<user>\.gradle\caches` | Re-downloads on next build; warn |
| `ts-lint-prettier-cache` | TypeScript / ESLint / Prettier Cache | safe | yes | files | npm/npx `_cacache` entries for these tools, project `.eslintcache` not touched | Only tool caches, never project files |
| `steam-cache` | Steam Cache | caution | no | files | Steam `appcache`, `shadercache`, `steamapps\downloading` | Locates the Steam library from the registry; downloaded games unaffected |
| `directx-shader-cache` | DirectX Shader Cache | safe | yes | files | `%LOCALAPPDATA%\Microsoft\DirectX Shader Cache` | Distinct directory from D3D Shader Cache; both can be listed |
| `onedrive-cache` | OneDrive Cache | caution | no | files | OneDrive `setup\logs`, `*.log`, thumbnails/cache under `%LOCALAPPDATA%\Microsoft\OneDrive` | Never touches synced files or the sync database |
| `app-installer-cache` | App Installer / MSIX Cache | safe | yes | files | `%LOCALAPPDATA%\Packages\Microsoft.DesktopAppInstaller_*\LocalCache`, installer temp files | Current user |
| `sandbox-hyperv-cache` | Windows Sandbox / Hyper-V Cache | caution | no | files | Hyper-V swap file, snapshot caches, sandbox temp state | Verify VM state before delete; no running VM is touched |
| `wsl-docker-cache` | WSL / Docker Cache | advanced | no | files | WSL local-state caches; Docker cache directories | Never deletes ext4.vhdx or named volumes; explicit impact text required |
| `browser-cache` | Browser Cache | safe | yes | browserCache | Chrome, Edge, Firefox caches for current user | Overlaps with `wininet-cache`; deduplicates counted bytes |
| `font-cache` | Font Cache | caution | no | files | `%WINDIR%\ServiceProfiles\LocalService\AppData\Local\FontCache` | Rebuilt on reboot; admin; can affect fonts until rebuilt |
| `office-wps-cache` | Office / WPS Cache | safe | yes | files | Office and WPS local caches, recent-file cache, temporary autosave leftovers | Never touches documents |

## Suggested additions `[proposed]`

| id | Name | Risk | Handler | Paths and notes |
| --- | --- | --- | --- | --- |
| `pip-cache` | pip Cache | safe | files | `%LOCALAPPDATA%\pip\cache`; re-downloads on demand |
| `npm-yarn-pnpm-cache` | npm / Yarn / pnpm Cache | safe | files | npm `_cacache`, Yarn and pnpm stores; only stores, never global `node_modules` of projects |
| `windows-old` | Previous Windows Installation | advanced | files | `%WINDIR%\..\Windows.old`; removes rollback ability; admin; explicit confirmation |
| `hibernation-file` | Hibernation File | advanced | special | `hiberfil.sys`; requires disabling hibernation (`powercfg /hibernate off`), which also removes Fast Startup |
| `windows-store-cache` | Microsoft Store Cache | safe | files | Store app cache directories under `%LOCALAPPDATA%\Packages\Microsoft.WindowsStore_*` |

## Items needing a decision

- `cookies`: decided caution (2026-12-31): cleaning cookies signs the user out of
  websites. Off by default, manual selection with warning.
- `prefetch`: no user impact on modern Windows; keep safe.
- `nuget-cache`, `maven-gradle-cache`, `steam-cache`, `onedrive-cache`: path and scope
  details above are proposals; confirm the exact directories and whether they should be
  safe or caution.
- `wsl-docker-cache`: risk of breaking a distribution if done loosely; propose to allow
  only a narrow set of cache directories and mark advanced. Confirm the exact scope.
- `font-cache`, `sandbox-hyperv-cache`: confirm that system services may rebuild them.

## Overlap and deduplication rules

- `all-temp` overlaps with `windows-temp`, `crash-dumps`, `thumbnail-cache` and item
  caches. When both are selected, bytes are counted once and each path is deleted once.
- `browser-cache` overlaps with `wininet-cache` and `cookies`; the same dedupe applies.
- `d3d-shader-cache` and `directx-shader-cache` are distinct directories; count both.
- The manifest declares an explicit `exclusiveGroup` for overlapping items so the UI can
  show the overlap and the scan can dedupe deterministically.
