# WinScrub Decisions

Status: draft planning baseline, 2026-12-30.
Each entry records a decision taken during the planning interview.

## Product and audience

- D-001: WinScrub is a Windows disk cleanup utility for general users, released publicly.
- D-002: Two front ends share one engine: WPF GUI and CLI. Both are part of v1.
- D-003: UI and repository text are in English by default, with no emoji. The UI is
  localized into 11 languages (see D-030).
- D-004: No telemetry by default; optional anonymous feature counts, off unless enabled
  and an endpoint is configured (see D-026).

## Platform and stack

- D-005: C# with WPF.
- D-006: Dual target: .NET Framework 4.8 and .NET 10 (`net10.0-windows`). This is the
  way to cover Windows 7 SP1 and 8.1 together with Windows 10 and 11. Revised from .NET 8
  (decided 2026-12-31: .NET 8 support ends November 2026, before the first release).
- D-007: OS support: Windows 7 SP1, 8.1, 10, 11; GUI and CLI. Architectures: x64, x86,
  ARM64.
- D-008: The GUI always requires administrator rights (manifest `requireAdministrator`).
  The CLI runs as the invoking user and only asks to relaunch elevated when an item needs
  administrator rights.
- D-009: Inno Setup installer plus portable ZIP per architecture. The installer detects
  and installs .NET Framework 4.8 when missing; the .NET 10 build is self-contained.
- D-010: Third-party dependencies are limited to a few well-established libraries (for
  example CommunityToolkit.Mvvm); use built-in JSON and networking where possible.
- D-011: MIT license.
- D-012: Repository workflow: direct commits to `main`.

## Cleaning behaviour

- D-013: Default flow: scan, show item sizes, user selects, clean. A one-click mode is
  also available: scan safe items and clean after a single confirmation.
- D-014: Only safe items are checked by default. Risk tiers: safe, caution, advanced.
- D-015: Caution and advanced items need a secondary confirmation that explains the
  impact.
- D-016: Deletion is permanent. No undo, no quarantine folder.
- D-017: A system restore point is attempted before every cleanup. If creation fails,
  the GUI asks the user whether to continue.
- D-018: Locked or in-use files are skipped and reported. Files that need a reboot are
  reported, not scheduled for deletion.
- D-019: A failure never aborts the run; the run continues and the summary aggregates
  success, skipped and failed counts.
- D-020: Scan and clean only the drives the user selects.
- D-021: User-profile items (temp, thumbnails, browser caches, ...) cover the current
  user only.
- D-022: Custom cleanup folders are supported. They are maintained in settings and
  scanned as their own safe item.
- D-023: Cleanup items are declarative: a JSON manifest holds path templates, risk,
  default selection and handler kind. New items of an existing handler kind need no code.
- D-024: No scheduled or automatic cleaning; no tray icon or background agent.
- D-025: Detailed summary after cleaning: totals, item breakdown, skipped and failed
  files with reasons.

## Item-specific choices

- D-026: Outdated WinSxS files are cleaned by calling DISM component cleanup.
- D-027: Windows Update cache: do not stop or restart services; delete what is not locked.
- D-028: Recycle Bin: only the selected drives.
- D-029: Web Cache and Cookies cover WinINET plus Chrome, Edge and Firefox caches of the
  current user.
- D-030: The Windows Defender item covers the scan cache and definition-file leftovers,
  never the active definitions.

## Data, logs and history

- D-031: Settings, history and logs live in `%APPDATA%\WinScrub\` for an installed copy
  and beside the executable for a portable copy (`WinScrub.config.json`).
- D-032: History is an append-only JSONL file. Each run records date, mode, items, bytes,
  success/skip/failure counts and the full path of every file handled. In-app history view
  can browse, search and export.
- D-033: History retention is configurable and keeps everything by default.
- D-034: File logs with configurable level and directory, plus an in-app log viewer.
- D-035: History stores the software/category name of every item (for example "Google
  Chrome web cache") so the record says what software and what path was cleaned.

## Updates and telemetry

- D-036: Update check reads GitHub Releases of the public repository; it notifies and
  links to the release, no self-installing.
- D-037: Checked at startup at most once per 24 hours, and on demand.
- D-038: Telemetry is optional and off by default; the first start asks once. It sends
  only anonymous feature counts (item ids, mode, version, UI language) to a configurable
  endpoint; no paths or identifiers. Empty endpoint means no upload.

## Localization and branding

- D-039: 11 languages: English, Simplified Chinese, Traditional Chinese, Japanese,
  Korean, German, French, Spanish, Russian, Italian, Brazilian Portuguese.
- D-040: `.resx` resources, compiled strongly typed. English is the source of truth;
  other languages are placeholder machine translations marked `TODO review`.
- D-041: Placeholder icon: a broom and a disk, simple line art.

## Planning documents

- D-042: Four local documents under `docs/`: `architecture.md`, `decisions.md`,
  `roadmap.md`, `cleanup-items.md`. Not committed to GitHub yet.
- D-043: Development order once the item list is confirmed: engine library, unit tests,
  CLI, GUI, installer and release pipeline.
- D-044: Release plan: safe items first as 0.x, the rest by 1.0. 1.0 requires all items,
  GUI and CLI, 11 languages, net48 and net10, Windows 7/8/10/11 and installer plus
  portable build.
- D-045: The cleanup item list is not final. The current `Planning.txt` has 24 entries;
  `cleanup-items.md` drafts a complete list for user review before coding starts.

## Code signing and privacy

- D-046: Planned signing uses the free SignPath Foundation programme (MIT license, no
  proprietary components, builds from GitHub Actions on GitHub-hosted runners). The
  certificate would be issued to SignPath Foundation. The application filed on 2027-01-01
  was declined because the project does not yet have enough public visibility; all releases
  remain unsigned until a later reapplication is accepted or a paid certificate is obtained.
- D-047: The signing team is the single maintainer `oscarhrt`, holding author, reviewer and
  approver roles; MFA is enabled on GitHub and SignPath. Every signing request is approved
  manually.
- D-048: The startup update check stays and is disclosed in `PRIVACY.md`; the privacy policy
  is the SignPath terms' privacy route (instead of the "no network transfers" declaration),
  is linked from the README and must be shown by the installer with options to disable the
  update check and telemetry.
- D-049: Signing is two-stage (binaries first, then the installer built from the signed
  binaries). The artifact configurations live in `.signpath/artifact-configurations/` and
  restrict product name `WinScrub`, company `OscarHRT` and the release version; the release
  workflow calls the composite action `.github/actions/signpath-sign`.
- D-050: The SignPath application answers are kept in `docs/signpath-application.md`
  (Category System Utilities, individual maintainer, GitHub Actions, discovery via
  Microsoft Learn documentation). The maintainer's name and email are redacted in the
  public repository and entered on the form directly.
- D-051: Funding uses GitHub Sponsors and Buy Me a Coffee (username `oscarhrt`). Donations
  are voluntary and do not change the MIT license, add paid-only features, or promise a
  feature or timeline; no paid memberships. Entered in `.github/FUNDING.yml`, the README
  Support section, and the maintainer checklist in `docs/funding.md`.

## Cleanup item manifest (v1)

- D-052: The cleanup item manifest is the single source of truth for the item catalog.
  `src/WinScrub.Core/Manifest/cleanup-items.json` is schema version 1, embedded in
  WinScrub.Core as `WinScrub.Core.Manifest.cleanup-items.json`, and contains all 45 items
  of `docs/cleanup-items.md`. Root shape: `{schemaVersion, items}`. Item fields: `id`
  (lower-kebab, unique), `titleKey`, `descriptionKey`, `risk`, `defaultSelected`,
  `requiresAdmin`, `handler`, optional `exclusiveGroup`, and `parameters`. The loader is
  strict: unknown properties are rejected, `defaultSelected` is true only for `safe`
  items, and every handler has its own parameter schema. Validation failures throw
  `ManifestValidationException` with the full error list.
- D-053: Handler parameter shapes. `files`: `locations[]` (`path`, optional `patterns`,
  `excludePatterns`, `recursive` default true, `deleteRoot` default false), optional
  `locator`. `dism`: `resetBase`. `appx` and `recycleBin`: empty. `browserCache`: `providers`
  (`wininet`, `chrome`, `edge`, `firefox`) and `target` (`cache` or `cookies`). `customFolder`:
  runtime-only from settings. `powercfg`: `action` (`turnOffHibernation`).
- D-054: `exclusiveGroup` marks items whose scopes can overlap (browser, temp, minidump).
  Members of a group may all be selected; the scanner deduplicates the counted bytes and
  the cleaner deletes each path once.
- D-055: Path templates accept only an allowlisted set of `%ENV%` variables
  (`LOCALAPPDATA`, `APPDATA`, `WINDIR`, `SYSTEMDRIVE`, `PROGRAMDATA`, `TEMP`, `USERPROFILE`,
  `PROGRAMFILES`, `PROGRAMFILES(X86)`, `PUBLIC`, `ALLUSERSPROFILE`). `..` segments and
  rooted paths outside the templates are rejected. `*` wildcards are allowed in path
  segments; `patterns`/`excludePatterns` are file-name globs. The `steam` locator resolves
  the Steam root from the registry and rejects relative `..` escapes.
- D-056: The hibernation file is handled by the dedicated `powercfg` handler with the fixed
  action `turnOffHibernation` (`powercfg /hibernate off`). No arbitrary command strings in
  the manifest; the action also disables Fast Startup.
- D-057: Item strings live in the neutral `src/WinScrub.Core/Resources/Strings.resx`
  (keys `Item.<id>.Title` and `Item.<id>.Description`, English for all 45 items; other
  languages later). `Strings.Get` reads them; generated designer properties are kept in
  sync by `tools/generate-item-resources.ps1` from `item-strings.csv`.
- D-058: `requiresAdmin` is true for every item that touches a machine-wide location or a
  system-owned service area; the CLI re-launches elevated only when a selected item needs
  it (see D-008).
- D-059: Vague path scopes were settled in the manifest: `dotnet-assembly-cache` covers
  `%TEMP%\Temporary ASP.NET Files` only; `ts-lint-prettier-cache` covers
  `%LOCALAPPDATA%\npm-cache\_npx`; `onedrive-cache` covers OneDrive `setup\logs`, `logs`, and
  top-level `*.log` only (never synced files or the sync database); `sandbox-hyperv-cache`
  covers `%LOCALAPPDATA%\Containers`; `wsl-docker-cache` covers `%LOCALAPPDATA%\Docker\log`
  and excludes `*.vhdx`; `windows-old` is `%SYSTEMDRIVE%\Windows.old` with `deleteRoot`;
  `app-installer-cache` and `windows-store-cache` use the exact Store package family names;
  `steam-cache` uses the registry `steam` locator; `all-temp` covers `%TEMP%`, `%WINDIR%\Temp`
  and `%WINDIR%\WinSxS\Temp`.
