# WinScrub Roadmap

Status: draft planning baseline, 2026-12-30.

## 0.x and 1.0

The first releases ship safe items as 0.x; 1.0 completes the full item list, both front
ends, all 11 languages, both runtime targets, Windows 7/8/10/11, and installer plus
portable packages.

| Milestone | Content | Exit criteria |
| --- | --- | --- |
| M0 Planning | Interview decisions, architecture, roadmap, cleanup item draft | This document set reviewed by the user; item list confirmed |
| M1 Engine | WinScrub.Core: manifest schema, scanner, cleaner, handlers, safety checks, settings, history, logging, restore point service | Unit tests green on net48 and net10; manifest validation test; path safety tests |
| M2 CLI | `scan`, `clean`, `list-items`, `history`, `config`, `update`, `version`, `help`; JSON output; `--yes` requirement | CLI usable end to end on a test machine; exit codes documented |
| M3 GUI | WPF shell, Cleaner page, History page, Settings page, About page, dialogs, one-click mode, themes, 11 languages | Manual smoke test on Windows 10/11; screenshot review; keyboard navigation works |
| M4 Packaging | Inno Setup installer (x64/x86/ARM64), portable ZIP, .NET Framework 4.8 bootstrap, GitHub Actions CI and release workflow, SignPath signing step | Installer and portable builds produced by CI; install/clean/uninstall verified in VMs; signing hook and artifact configurations validated in a dry run |
| 0.x | Release with safe items only | Safe items clean correctly on the supported OS matrix |
| 1.0 | All items, all features above | Full definition-of-done checklist below |

## Progress

- M0 complete: planning documents and the cleanup item list are settled (45 items).
- M1 complete: the cleanup engine is implemented in WinScrub.Core — manifest schema v1
  (`cleanup-items.json` with all 45 items, strict loader and validation), the scanner
  (`CleanupScanner`, `FileSystemScanner`, `BrowserCacheLocator`, `DismOutputParser`), the
  cleaner (`CleanupCleaner`, `CleanDeletionEngine`, `PathGuard`, `PathSafety`, `Wildcard`),
  handlers (files, browserCache, dism, appx, recycleBin, powercfg), settings, history,
  logging, and the restore point service. Unit tests are green on net48 and net10.
- M2 complete: the CLI front end is implemented (`scan`, `clean`, `list-items`, `history`,
  `config`, `update`, `version`, `help`; JSON output; `--yes` requirement). End-to-end run
  in the VM matrix passed (Windows 7 SP1, 8.1, 10, 11 x64).
- M3 complete: the WPF GUI front end is implemented (Cleaner, History, Settings, About
  pages; Confirm/Summary/Telemetry dialogs; themes; view models; 11 languages). Manual
  smoke test and screenshot review were done on Windows 10/11 (see `.smoke/`); the
  Windows 7/8/10/11 VM matrix passed on 2027-01-01.
- M4 release pipeline complete: the Inno Setup installer (`installer/WinScrub.iss`), portable
  packaging (`tools/package.ps1`), and the CI/CodeQL/release workflows plus the SignPath
  action are in place. Local staging produced `WinScrub-0.1.0-x64-setup.exe` and portable
  payloads. Install → clean → uninstall verification in VMs (Win7 SP1, Win8.1, Win10,
  Win11 x64) passed on 2027-01-01 (runbook: `docs/vm-test-matrix.md`). The first tagged
  release, v0.1.0 (unsigned), was published on 2027-01-01 by the release workflow. The SignPath Foundation application was submitted the same day and declined on 2027-01-01 for insufficient public visibility; releases remain unsigned and signing is deferred until a later reapplication or a paid certificate.

## Definition of done for 1.0

- Every confirmed cleanup item can be scanned and cleaned.
- GUI and CLI both work.
- 11 languages compiled; every language file has the English key set.
- Dual-target builds (net48 and net10) pass tests in CI.
- Windows 7 SP1, 8.1, 10 and 11 verified in VMs for GUI and CLI (one architecture minimum,
  with x64 the primary target).
- Installer and portable ZIP available for x64, x86, ARM64.
- Code signing step wired and documented (SignPath Foundation application declined; releases remain unsigned until a later reapplication or a paid certificate).
- No telemetry unless the user opts in.

## Development order

1. WinScrub.Core engine library and its unit tests.
2. WinScrub.Cli front end.
3. WinScrub.Gui WPF front end.
4. Installer, portable packaging, CI and release pipeline.

## Release and versioning

- SemVer. Tags `vX.Y.Z`; release notes list changes.
- GitHub Releases host installers, portable ZIPs and the changelog.
- The repository is public. The first public release, v0.1.0 (2027-01-01), is unsigned;
  the SignPath Foundation code signing application was submitted on 2027-01-01 and declined on the same day for insufficient public visibility; releases remain unsigned until a later reapplication is accepted or another signing route is chosen. Preparation (artifact configurations, the
  signing composite action and `docs/signing.md`) has been in the repository from M0.
- Update check reads GitHub Releases at startup at most once per 24 hours, and on demand.

## Open items

- Confirmed 2026-12-31: the cleanup item list in `cleanup-items.md` (all 45 items are in
  the manifest).
- Confirmed 2026-12-31: the modern target moves from `net8.0-windows` to
  `net10.0-windows` (net8 LTS support ends November 2026).
- Done 2027-01-01: the VM test matrix in `docs/vm-test-matrix.md` was executed on x64 —
  Windows 7 SP1, 8.1, 10 and 11 all passed install → clean → uninstall.
- Done 2027-01-01: v0.1.0 published unsigned (installers and portable ZIPs for x64, x86 and
  ARM64; SHA256SUMS; SBOM).
- Declined 2027-01-01: SignPath Foundation application (insufficient public visibility). Reapply once the project has broader recognition, or use a paid SignPath subscription. Pending: SignPath portal project/policy/artifact configurations, GitHub variables and `SIGNPATH_API_TOKEN` secret, then a signed release.
- Review placeholder translations with native speakers.
- Replace the placeholder icon when final artwork is supplied.
