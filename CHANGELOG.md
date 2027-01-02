# Changelog

All notable changes to WinScrub are documented in this file.

The format follows Keep a Changelog; version numbers follow Semantic Versioning.

## [Unreleased]

## [0.1.3] - 2027-01-02

### Added

- Linux CLI (`winscrub`), an independent project under `linux/` with its own solution,
  tests and CI, now part of the **0.1.3** release: x64 and ARM64 tar.gz builds and native
  `.deb`/`.rpm` packages are attached to the same GitHub Release as the Windows installers
  and portable ZIPs. The Windows solution is not modified. See `linux/README.md` and
  `linux/CHANGELOG.md` for the command set, Linux cleanup items, safety model (no sudo, no
  restore point, permanent deletion) and release process.
- Linux support review `docs/linux-support.txt`: supported distributions, architectures,
  installation, cleanup differences, permissions and known limitations.

### Fixed (Linux CLI)

- Root mode no longer trusts `HOME`, `XDG_*`, `WINSCRUB_*_DIR`, or `WINSCRUB_MANIFEST`;
  it uses the root account's home and rejects the manifest override, validates root-owned
  cleanup paths, and resolves external executables from fixed system paths.
- Cleanup roots are canonicalized so systems with a symlinked `/home` work; `--path` can no
  longer delete a delete-root parent outside the filter; non-root scans skip root-only
  directories; item errors now return a nonzero exit code.
- `package-cache` uses the official `apt-get clean`, `dnf clean packages`, and
  `pacman -Sc --noconfirm` commands and refuses to run during a package-manager
  transaction; `developer-caches` no longer deletes the Maven local repository;
  `user-logs` matches only `*.log` and `*.log.*`; `journal-vacuum` is `advanced` and uses a
  fixed-path `journalctl`.

### Changed

- Replaced the drawn broom logo next to the WinScrub title (sidebar and About page)
  with the broom-and-disc application icon.
- Documented that the SignPath Foundation code signing application was declined
  and that releases remain unsigned.

## [0.1.2] - 2027-01-02

### Changed

- UI refresh: bundled the Montserrat font (with tabular figures for aligned numbers),
  switched the default theme to light, unified spacing and button sizes (160x36) across
  all pages and dialogs, and limited each page to one primary-colour button.
- Replaced the letter logo next to the WinScrub title (sidebar and About page)
  with a broom glyph.
- Cleaner page: the drive check boxes now show the drive letter and volume label
  (e.g. `C: (Windows)`) in addition to total and free space.
- Installer: added Simplified Chinese and Traditional Chinese translations.

### Fixed

- Installer: the "Launch WinScrub" option on the finish page failed with
  "CreateProcess failed; code 740" because the post-install launch used the
  non-elevated user token. It now runs with the installer's elevated token,
  so WinScrub starts after setup.
- First launch: after answering the telemetry prompt the main window never opened and
  the process exited. The app now waits for the main window instead of treating the
  closing prompt as the last window.
- Scan: `0 B` predictions on categories that list per-file results are fixed.

### Added

- Cleaner page: cancel button in the progress panel to abort an ongoing scan or clean
  operation (including one-click mode clean phase).

## [0.1.1] - 2027-01-01

### Fixed

- Cleaner page: the selected total and Clean button no longer show a misleading `0 B`
  before a scan; they show a "not scanned yet" placeholder until the current selection
  has been scanned (#1).
- Clean: pressing Clean before a scan now scans the current selection first so the
  confirmation dialog shows the real reclaimable size instead of `0 B` (#1).

## [0.1.0] - 2027-01-01

First public release, published unsigned (the SignPath Foundation code signing application
is pending).

### Added

- Cleanup engine (`WinScrub.Core`): schema version 1 manifest with all 45 cleanup items
  (`src/WinScrub.Core/Manifest/cleanup-items.json`), strict loader and validation
  (`ManifestModel`, `ManifestLoader`, `PathTemplate`), scanner (`CleanupScanner`,
  `FileSystemScanner`, `BrowserCacheLocator`, `DismOutputParser`), cleaner
  (`CleanupCleaner`, `CleanDeletionEngine`, `PathGuard`, `PathSafety`, `Wildcard`),
  handlers (files, browserCache, dism, appx, recycleBin, powercfg), settings, history,
  logging, and the restore point service. Unit tests run on net48 and net10.
- CLI front end: `scan`, `clean`, `list-items`, `history`, `config`, `update`, `version`,
  and `help`; JSON output; `--yes` confirmation requirement.
- WPF GUI: Cleaner, History, Settings and About pages; Confirm/Summary/Telemetry dialogs;
  one-click mode; themes; 11 UI languages.
- Packaging: Inno Setup installer and portable ZIP for x64, x86 and ARM64; `.NET
  Framework 4.8` offline bootstrapper for Windows 7 SP1 / 8.1; self-contained `.NET 10`
  builds for Windows 10/11; `SHA256SUMS-<arch>.txt`; CycloneDX SBOM.
- GitHub Actions CI, CodeQL, and release workflows.
- Code signing preparation: SignPath Foundation code signing policy and privacy policy,
  artifact configurations for binaries and installer, the signing composite action,
  `docs/signing.md`, and the SignPath application draft `docs/signpath-application.md`.
- Documentation: README, architecture, decisions, roadmap, cleanup item list, VM test
  matrix runbook, contributing guide, security policy, and code of conduct.
- Funding entries and setup notes in `docs/funding.md`.
- Windows 7 SP1, 8.1, 10 and 11 (x64) verified in VMs with install → clean → uninstall.
