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

- M0 complete: planning documents and the cleanup item list are settled.
- M1 in progress: the cleanup item manifest schema v1 is implemented in WinScrub.Core
  (all 38 items, strict loader and validation, English resources, unit tests, CI green).
  Next: scanner and cleaner with path-safety checks, then handlers, settings, history,
  logging and the restore point service.

## Definition of done for 1.0

- Every confirmed cleanup item can be scanned and cleaned.
- GUI and CLI both work.
- 11 languages compiled; every language file has the English key set.
- Dual-target builds (net48 and net10) pass tests in CI.
- Windows 7 SP1, 8.1, 10 and 11 verified in VMs for GUI and CLI (one architecture minimum,
  with x64 the primary target).
- Installer and portable ZIP available for x64, x86, ARM64.
- Code signing step wired and documented (SignPath application filed when the repository
  goes public).
- No telemetry unless the user opts in.

## Development order

1. WinScrub.Core engine library and its unit tests.
2. WinScrub.Cli front end.
3. WinScrub.Gui WPF front end.
4. Installer, portable packaging, CI and release pipeline.

## Release and versioning

- SemVer. Tags `vX.Y.Z`; release notes list changes.
- GitHub Releases host installers, portable ZIPs and the changelog.
- Repository stays private during development and becomes public at release. The first
  public release is unsigned; the SignPath Foundation code signing application is filed
  after it and signing starts with the following release. Preparation (artifact
  configurations, the signing composite action and `docs/signing.md`) is in the repository
  from M0.
- Update check reads GitHub Releases at startup at most once per 24 hours, and on demand.

## Open items

- Confirmed 2026-12-31: the cleanup item list in `cleanup-items.md` (all 38 items are in
  the manifest).
- Confirmed 2026-12-31: the modern target moves from `net8.0-windows` to
  `net10.0-windows` (net8 LTS support ends November 2026).
- Plan the Windows 7/8 VM test matrix.
- Review placeholder translations with native speakers.
- Replace the placeholder icon when final artwork is supplied.
