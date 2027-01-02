# WinScrub Architecture

Status: draft planning baseline, 2026-12-30.

## 1. Product summary

WinScrub is a Windows disk cleanup utility for general users. It scans the drives the user
selects, finds obsolete data (temporary files, caches, logs, dumps, update leftovers and
similar), shows every category with its reclaimable size and risk level, and deletes the
categories the user chooses.

Two front ends share one engine: a WPF desktop GUI and a command-line interface (CLI). The
default flow is scan, review, select, clean; a one-click mode is available as an alternative.

## 2. Technology and platform matrix

| Concern | Decision |
| --- | --- |
| Language | C# |
| GUI framework | WPF |
| Runtimes (dual target) | .NET Framework 4.8 and .NET 10 (`net10.0-windows`) |
| OS support | Windows 7 SP1, Windows 8.1, Windows 10, Windows 11; GUI and CLI both |
| Architectures | x64, x86, ARM64 |
| Installer | Inno Setup |
| Distribution | Inno Setup installer plus portable ZIP |
| Runtime packaging | Self-contained .NET 10 build; .NET Framework 4.8 offline installer bundled |
| Third-party dependencies | Few, well-established libraries only |
| License | MIT |
| Versioning | SemVer; releases on GitHub Releases |

Notes:

- .NET Framework 4.8 is the only target that covers Windows 7 SP1 and Windows 8.1.
- ARM64 is served natively by the .NET 10 build. On ARM64 devices the .NET Framework build
  requires .NET Framework 4.8.1.
- The modern target is .NET 10 (LTS), chosen on 2026-12-31 over .NET 8, whose support ends
  in November 2026, before the first release.

### Project layout

```
WinScrub.sln
src/
  WinScrub.Core/     cleanup engine and shared services   (netstandard2.0)
  WinScrub.Cli/      command-line front end               (net48; net10.0)
  WinScrub.Gui/      WPF front end                        (net48; net10.0-windows)
tests/
  WinScrub.Tests/    unit and integration tests           (net48; net10.0)
installer/           Inno Setup script
assets/              application icon and branding
docs/                planning documents (this folder)
```

WinScrub.Core targets `netstandard2.0` so the same engine assembly is consumed by the
net48 and net10 builds of both front ends. Platform-specific code sits behind small
interfaces (`IPlatform`, `IRestorePointService`) so tests can substitute fakes.

## 3. Core engine

### 3.1 Declarative cleanup item manifest

Cleanup items are data, not code. `src/WinScrub.Core/Manifest/cleanup-items.json` ships as
an embedded resource in WinScrub.Core (logical name
`WinScrub.Core.Manifest.cleanup-items.json`) and defines every item. Schema version 1 has
the root shape `{schemaVersion, items}` and these item fields:

| Field | Meaning |
| --- | --- |
| `id` | Stable machine identifier, lower-kebab-case, unique |
| `titleKey`, `descriptionKey` | Resource keys in the `.resx` localization files (`Item.<id>.Title` / `.Description`) |
| `risk` | `safe`, `caution` or `advanced` |
| `defaultSelected` | True only for safe items |
| `requiresAdmin` | Whether the scan or clean needs elevation |
| `handler` | Built-in handler kind: `files`, `dism`, `recycleBin`, `appx`, `browserCache`, `powercfg` |
| `exclusiveGroup` | Optional overlap marker (`browser`, `temp`, `minidump`) so the UI can show the overlap and the scan can dedupe deterministically |
| `parameters` | Handler-specific data: path templates, file patterns, exclusions |

Adding a new item that fits an existing handler is a manifest plus translation change; no
code change is required. Handlers that need system APIs (DISM, recycle bin, AppX) are
implemented once in Core.

The manifest is validated at startup by `ManifestLoader` (schema version, unique ids, known
handler kinds, known risk values, handler-specific parameter schemas) and throws
`ManifestValidationException` with the full error list. A unit test guards the schema and
translation completeness. The manifest embeds all 45 items of `docs/cleanup-items.md`.

### 3.2 Scan

- `ScanRequest`: selected drives (chosen by the user, never defaulted silently), selected
  item ids, and optional custom folders.
- Scan is read-only, asynchronous and cancellable. Progress is reported per item.
- `ScanResult` per item: reclaimable bytes, file count, status, and notes such as
  "N files in use, not counted".
- User-profile items cover the **current user only**.
- Disk information for the selected drives (total size, free space) is shown in the GUI and
  echoed by `scan` in the CLI.
- Hard links, reparse points and files inside the manifest's exclusion list are never
  counted or deleted. Each path is resolved and checked to stay inside the item's allowed
  root before deletion.

### 3.3 Clean

`CleanRequest` carries the selected items and the drives. A clean run proceeds in this
order:

1. Confirmation in the GUI (or `--yes` on the CLI).
2. Restore point attempt (see 3.4).
3. Per item: scan the current size if needed, then delete.
4. Summary, history record, log record.

Behaviour:

- Deletion is permanent. There is no undo, no quarantine folder, no recycle bin for
  cleaned files (the Recycle Bin item empties the Windows Recycle Bin itself).
- Locked or in-use files are skipped and reported: "N files in use, not cleaned".
- Files that only Windows can delete after a reboot are reported as "requires reboot" and
  not scheduled for deletion.
- A failure never aborts the rest of the run: the run continues and the summary aggregates
  succeeded / skipped / failed counts and bytes.
- High-risk items (`caution`, `advanced`) always get a secondary confirmation dialog that
  explains the impact.

Special handlers:

| Handler | Used by | Implementation notes |
| --- | --- | --- |
| `files` | Most items | Enumerate by manifest path templates and patterns; delete file by file |
| `dism` | Outdated WinSxS files | Run `DISM /Online /Cleanup-Image /StartComponentCleanup` (optionally `/ResetBase`), capture output, long-running with progress |
| `recycleBin` | Recycle Bin | `SHQueryRecycleBin` / `SHEmptyRecycleBin` limited to the selected drives |
| `browserCache` | Web Cache, Cookies | WinINET caches plus Chrome, Edge and Firefox profile caches for the current user |
| `appx` | Invalid App Packages | AppX cmdlets; only packages that are no longer registered are eligible |
| `powercfg` | Hibernation File | Fixed action `turnOffHibernation`: runs `powercfg /hibernate off`, capturing output; also disables Fast Startup |
| `customFolder` | User-defined folders | Paths from settings; treated as their own safe item |

Item-specific decisions already taken:

- Windows Update cache: no service handling; delete what can be deleted, skip locked files.
- Outdated WinSxS: DISM component cleanup.
- Recycle Bin: only the selected drives.
- Windows Defender scan: scan cache and definition-file leftovers only; the active
  definitions are never touched.

### 3.4 Restore points

A restore point is attempted before every clean attempt (GUI and CLI). The service checks
whether System Protection is enabled and creates a checkpoint named "WinScrub".

- Creation failure (for example System Protection is off): the GUI asks the user whether
  to continue. The CLI asks interactively; with `--yes` it continues and records a warning.
- The outcome (created or failed with reason) is stored in the history record and shown in
  the summary.
- The restore-point name and description follow the active UI language.

### 3.5 Settings

One JSON settings file with a documented schema. Settings offered:

- UI language (follow system or fixed)
- Theme (light, dark, follow system)
- Default cleaning mode (standard or one-click)
- Log level and log directory
- Update check on/off and update check frequency (default: startup, at most once per 24 h)
- Custom cleanup folders
- History retention policy (default: keep all)
- Reset to defaults

Storage location:

| Install type | Location |
| --- | --- |
| Installed | `%APPDATA%\WinScrub\` (settings, history, logs) |
| Portable | Beside the executable (`WinScrub.config.json` plus data files in the same folder) |

A portable marker next to the executable switches the storage location. Invalid settings
are reported and reset to defaults with a logged warning.

### 3.6 History

Append-only JSON Lines file (`history.jsonl`). Every clean run appends one record:

- run id, timestamp, mode (standard / one-click), elevation, restore point outcome
- totals: bytes, files, succeeded, skipped, failed
- per item: id, display name (the software or category name, for example "Google
  Chrome web cache"), bytes, counts
- per file: full path, bytes, status (`deleted`, `skipped`, `failed`), reason
- path lists are stored in full; the in-app History view can open a run, browse the paths,
  search, and export a run as JSON or CSV

Retention is configurable; the default keeps all records. Retention pruning removes whole
runs atomically (rewrite the file) so a truncated record is never left behind.

### 3.7 Logging

- File logs with a configurable level (error / warning / info / debug) and directory.
- In-app log viewer with refresh, filter by level, and "open log folder".
- One log file per day; a bounded number of days is kept.

### 3.8 Update check

- Reads the GitHub Releases API for `oscarhrt/WinScrub` (public repository; no token
  needed).
- Checked on startup at most once per 24 hours, and on demand (GUI "Check now", CLI
  `update`).
- The result is a notification with the release page and download link; installing is
  left to the user. No self-updating.
- The release channel (stable) is read from the latest non-prerelease release.

### 3.9 Telemetry

- Optional, anonymous, **off by default**, asked once on first start.
- Counts only: feature usage (which item ids were scanned or cleaned, mode used, app
  version, UI language). No paths, no user names, no machine identifiers.
- Upload endpoint is a configurable setting; empty means no upload at all. Nothing is sent
  unless the user enabled telemetry and an endpoint is configured.
- A JSON schema of the payload is documented in this file's folder.

### 3.10 Localization

- `.resx` resources, one file per culture, compiled strongly typed.
- Languages (11): English, Simplified Chinese, Traditional Chinese, Japanese, Korean,
  German, French, Spanish, Russian, Italian, Brazilian Portuguese.
- The English file is the source of truth. The other languages start as placeholder
  translations and carry a `TODO review` marker in the file header; strings fall back to
  English when missing.
- A unit test asserts every culture file has the same key set as English.

### 3.11 Branding

- Placeholder icon: a broom and a disk, simple line art. Replaced when final artwork is
  supplied.
- No emoji in repository text, UI strings or documentation.

## 4. GUI

Classic three-pane-style layout with left navigation:

| Page | Content |
| --- | --- |
| Cleaner | Drive selector, disk capacity and free space, item list, total size, Clean button, one-click mode switch |
| History | Run list, run detail, per-file paths, search, export |
| Settings | All settings from 3.5 |
| About | Version, license, links, update check |

Cleaner page rows: checkbox, item name, description, reclaimable size, risk badge. A
"Select safe items" button resets the selection to safe items only. The Clean button shows
the total number of bytes selected. A one-click mode switch runs scan of safe items and
cleans after a single confirmation dialog.

Dialogs: secondary confirmation for caution/advanced items with impact text; restore point
failure question; summary with totals and failures; details expander.

Theme: light and dark following the system theme; on Windows 7 the light classic theme is
used. High-DPI aware.

## 5. CLI

Executable: `winscrub`. All commands support `--help`, and most accept `--json`.

| Command | Purpose |
| --- | --- |
| `scan` | Scan selected drives and print item sizes |
| `clean` | Clean selected items; **requires `--yes`**; without it, print what would be cleaned and exit |
| `list-items` | List manifest items with id, risk, default selection |
| `history` | Show past runs (`--limit`, `--json`, `--export <file>`) |
| `config` | `list`, `get <key>`, `set <key> <value>`, `reset` |
| `update` | Check GitHub Releases for a newer version |
| `version` | Print version and build info |
| `help` | General or per-command help |

Common options: `--drive <letter,...>`, `--items <id,...>`, `--safe`, `--all`, `--json`.

Elevation: the CLI runs as the invoking user (no manifest). Items that need administrator
rights are marked; when they are selected without elevation the command explains the
requirement and offers to relaunch elevated (UAC prompt) when interactive. Non-elevated
runs can still scan and clean items that do not require admin.

Exit codes: 0 success, 1 general failure, 2 invalid arguments, 3 administrator rights
required, 4 user cancelled.

## 6. Safety model

- Risk tiers: `safe` (default selected), `caution` (manual selection, warnings),
  `advanced` (high risk, secondary confirmation). The agreed assignment for the current
  Planning.txt items is in `cleanup-items.md`.
- Only safe items are selected by default in either mode.
- Caution/advanced items always show an impact statement before cleaning.
- A restore point is attempted before every clean.
- Deletion never follows reparse points outside the item root; exclusions always apply.
- Locked files are skipped, never forced.
- Every scan and clean is logged and every clean is recorded in history with per-file
  paths.

## 7. Distribution, build and release

- Inno Setup installer, built per architecture (x64, x86, ARM64) from the same script.
- Portable ZIP per architecture: extract and run.
- .NET 10 builds are self-contained. The installer detects .NET Framework 4.8 and runs the
  bundled offline installer when missing.
- GitHub Actions CI: build and unit tests for net48 and net10; artifact publishing; release
  workflow that attaches the installer and portable ZIPs to a GitHub Release.
- Versioning: SemVer. Tags `vX.Y.Z`. A changelog is kept in the release notes.
- Code signing: SignPath Foundation free signing for open-source projects was the planned
  route, via the SignPath GitHub Action; the application was declined on 2027-01-01 for
  insufficient public visibility, so releases remain unsigned until a later application is
  accepted or another signing route is chosen. Signing is two-stage: the application binaries
  are signed first, the installer is compiled from the signed binaries and then signed. The
  configurations and workflow hook stay in the repository, inactive. See `docs/signing.md`.

## 8. Out of scope for v1

- Scheduled or automatic cleaning; the user starts WinScrub manually.
- System tray icon or background agent.
- Registry cleaning, secure erase, startup manager, uninstaller, defragmentation, SMART
  monitoring.
- Self-installing updates.
- Non-Windows platforms.

## 9. Open questions

1. Final cleanup item list: `cleanup-items.md` is a draft for user confirmation.
2. Modern .NET target: resolved 2026-12-31 — .NET 10 (`net10.0-windows`), replacing
   .NET 8, which leaves support in November 2026.
3. Win7/8 test coverage: resolved 2027-01-01 — the VM matrix in `docs/vm-test-matrix.md`
   passed on x64 (Windows 7 SP1, 8.1, 10 and 11 all install → clean → uninstall).
4. SignPath Foundation application was declined on 2027-01-01 (insufficient public
   visibility); reapply once the project has broader recognition, or use a paid SignPath
   subscription. The signing artifacts and workflow hooks are prepared in `docs/signing.md`
   and `.signpath/` but inactive while unsigned.
5. Placeholder translations need review by native speakers.
6. Final icon artwork.
