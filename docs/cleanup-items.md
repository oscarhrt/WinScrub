# WinScrub Cleanup Items Draft

Status: all 45 items are implemented in `src/WinScrub.Core/Manifest/cleanup-items.json`
(schema version 1). The paths below are aligned with that manifest, which is the single
source of truth.
Source: `Planning.txt` (updated, 42 entries) plus suggested additions marked `[proposed]`.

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
| `dotnet-assembly-cache` | .NET Assembly Cache | safe | yes | files | `%TEMP%\Temporary ASP.NET Files` | Current user; does not touch the GAC, installed frameworks, or the .NET runtime directory |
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
| `all-temp` | All Temporary Files | safe | yes | files | `%TEMP%`, `%WINDIR%\Temp`, `%WINDIR%\WinSxS\Temp` | Deduplicates against windows-temp, winsxs-temp and dotnet-assembly-cache |
| `prefetch` | Prefetch Files | safe | yes | files | `%WINDIR%\Prefetch` | Rebuilt by Windows; can slow first launches |
| `nuget-cache` | NuGet Cache | safe | yes | files | `%LOCALAPPDATA%\NuGet\v3-cache`, `%LOCALAPPDATA%\NuGet\plugins-cache` | HTTP/plugin cache; keeps the global packages folder unless the user opts in |
| `maven-gradle-cache` | Maven / Gradle Cache | caution | no | files | `<user>\.m2\repository`, `<user>\.gradle\caches` | Re-downloads on next build; warn |
| `ts-lint-prettier-cache` | TypeScript / ESLint / Prettier Cache | safe | yes | files | `%LOCALAPPDATA%\npm-cache\_npx` | Only the npx cache; project `.eslintcache` and other caches are not touched |
| `steam-cache` | Steam Cache | caution | no | files | Steam root from the registry: `appcache`, `steamapps\shadercache`, `steamapps\downloading` | Locates the Steam library from the registry; downloaded games unaffected |
| `directx-shader-cache` | DirectX Shader Cache | safe | yes | files | `%LOCALAPPDATA%\Microsoft\DirectX Shader Cache` | Distinct directory from D3D Shader Cache; both can be listed |
| `onedrive-cache` | OneDrive Cache | caution | no | files | OneDrive `setup\logs`, `logs`, top-level `*.log` under `%LOCALAPPDATA%\Microsoft\OneDrive` | Never touches synced files, thumbnails, or the sync database |
| `app-installer-cache` | App Installer / MSIX Cache | safe | yes | files | `%LOCALAPPDATA%\Packages\Microsoft.DesktopAppInstaller_8wekyb3d8bbwe\LocalCache` and `TempState` | Current user; exact Store package family name |
| `sandbox-hyperv-cache` | Windows Sandbox / Hyper-V Cache | caution | no | files | `%LOCALAPPDATA%\Containers` | Sandbox container state only; no running VM is touched |
| `wsl-docker-cache` | WSL / Docker Cache | advanced | no | files | `%LOCALAPPDATA%\Docker\log`, excluding `*.vhdx` | Never deletes ext4.vhdx or named volumes; explicit impact text required |
| `browser-cache` | Browser Cache | safe | yes | browserCache | Chrome, Edge, Firefox caches for current user | Overlaps with `wininet-cache`; deduplicates counted bytes |
| `font-cache` | Font Cache | caution | no | files | `%WINDIR%\ServiceProfiles\LocalService\AppData\Local\FontCache` | Rebuilt on reboot; admin; can affect fonts until rebuilt |
| `office-wps-cache` | Office / WPS Cache | safe | yes | files | Office and WPS local caches, recent-file cache, temporary autosave leftovers | Never touches documents |
| `gpu-shader-cache` | GPU Shader Caches | safe | yes | files | `%LOCALAPPDATA%\NVIDIA\DXCache`, `GLCache`; `%LOCALAPPDATA%\AMD\DxCache`, `GLCache`; `%LOCALAPPDATA%\Intel\ShaderCache` | Games and apps rebuild them on next launch |
| `driver-installer-cache` | Driver Installer Cache | caution | no | files | `%PROGRAMDATA%\NVIDIA Corporation\Downloader`, `%PROGRAMDATA%\AMD`, `%SYSTEMDRIVE%\AMD`, `%SYSTEMDRIVE%\NVIDIA` | Download/extraction caches only; installed drivers never touched; admin |
| `unimportant-system-log` | Unimportant System Log | caution | no | files | `%WINDIR%\Logs\CBS`, `%WINDIR%\Logs\DISM`, `%WINDIR%\Panther` | CBS/DISM/setup logs only; `exclusiveGroup: logs` with `windows-logs`; admin |
| `windows-installer-patch-cache` | Windows Installer Patch Cache | caution | no | files | `%WINDIR%\Installer\$PatchCache$`, `%LOCALAPPDATA%\Downloaded Installations` | Cached patches and downloaded packages; installed apps never touched; admin |
| `onedrive-sync-cache` | OneDrive Syncing Cache | caution | no | files | `%LOCALAPPDATA%\Microsoft\OneDrive\logs` | Sync engine logs only; `exclusiveGroup: onedrive` with `onedrive-cache`; never touches synced files or the sync database |
| `phone-connect-cache` | Phone Connect Cache | safe | yes | files | `%LOCALAPPDATA%\Packages\Microsoft.YourPhone_8wekyb3d8bbwe\LocalCache`, `TempState` | Phone Link local cache and temp state |
| `windows-subsystems-cache` | Windows Subsystems Cache | caution | no | files | `%LOCALAPPDATA%\Packages\MicrosoftCorporationII.WindowsSubsystemForLinux_8wekyb3d8bbwe\LocalCache`, `TempState` | WSL app cache/temp state; VHDX and installed distros never deleted |

## Suggested additions `[proposed]`

| id | Name | Risk | Handler | Paths and notes |
| --- | --- | --- | --- | --- |
| `pip-cache` | pip Cache | safe | files | `%LOCALAPPDATA%\pip\cache`; re-downloads on demand |
| `npm-yarn-pnpm-cache` | npm / Yarn / pnpm Cache | safe | files | npm `_cacache`, Yarn and pnpm stores; only stores, never global `node_modules` of projects |
| `windows-old` | Previous Windows Installation | advanced | files | `%SYSTEMDRIVE%\Windows.old` (whole folder); removes rollback ability; admin; explicit confirmation |
| `hibernation-file` | Hibernation File | advanced | special | `hiberfil.sys`; handled by the dedicated `powercfg` handler (`turnOffHibernation`), which also removes Fast Startup |
| `windows-store-cache` | Microsoft Store Cache | safe | files | Store app cache directories under `%LOCALAPPDATA%\Packages\Microsoft.WindowsStore_*` |

## Resolved items (2026-12-31)

- `cookies`: decided caution: cleaning cookies signs the user out of websites. Off by
  default, manual selection with warning.
- `prefetch`: no user impact on modern Windows; keep safe.
- `nuget-cache`, `maven-gradle-cache`, `steam-cache`, `onedrive-cache`: exact directories
  and risk levels are settled in the manifest (see D-059). `nuget-cache` is safe;
  `maven-gradle-cache`, `steam-cache` and `onedrive-cache` are caution.
- `wsl-docker-cache`: risk of breaking a distribution if done loosely; scope is narrowed to
  `%LOCALAPPDATA%\Docker\log` excluding `*.vhdx`, risk advanced.
- `font-cache`, `sandbox-hyperv-cache`: caution; Windows rebuilds both (reboot for font
  cache); the sandbox covers `%LOCALAPPDATA%\Containers` only.

## Overlap and deduplication rules

- `all-temp` overlaps with `windows-temp`, `crash-dumps`, `thumbnail-cache` and item
  caches. When both are selected, bytes are counted once and each path is deleted once.
- `browser-cache` overlaps with `wininet-cache` and `cookies`; the same dedupe applies.
- `d3d-shader-cache` and `directx-shader-cache` are distinct directories; count both.
- The manifest declares an explicit `exclusiveGroup` for overlapping items so the UI can
  show the overlap and the scan can dedupe deterministically.
