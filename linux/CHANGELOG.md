# Changelog

All notable changes to WinScrub Linux CLI are documented in this file.

The format follows Keep a Changelog; version numbers follow Semantic Versioning and track
the WinScrub release version. Linux CLI assets are published in the same GitHub Release as
the Windows builds.

## [Unreleased]

## [0.1.3] - 2027-01-02

### Added

- Native release packages for both targets: `winscrub_<version>_amd64.deb` /
  `winscrub_<version>_arm64.deb` and `winscrub-<version>-1.x86_64.rpm` /
  `winscrub-<version>-1.aarch64.rpm`, each with a `.sha256` file and included in
  `SHA256SUMS-linux.txt`. Packages install `/usr/bin/winscrub` plus README, CHANGELOG and
  LICENSE under `/usr/share/doc/winscrub`.
- `packageManager` handler for the package-cache item: uses the official `apt-get clean`,
  `dnf clean packages` and `pacman -Sc --noconfirm` commands, refuses to run while another
  package-manager transaction is active, and never resolves commands through `PATH`.
- Tests covering root-mode manifest rejection, root-home cleanup, item-error exit codes,
  fixed-path external commands, package-manager dry runs, scan skipping root-only items and
  `--path` protection for delete-root policies.

### Changed

- Linux CLI version is now **0.1.3**, matching WinScrub. The main Release workflow builds
  Linux x64/ARM64 assets alongside Windows assets and publishes them in one GitHub Release;
  the separate manual workflow now attaches Linux assets to an existing release instead of
  creating a `linux-v*` release.
- `journal-vacuum` is now `advanced` risk and resolves `journalctl` only from fixed system
  paths.
- `developer-caches` is now `advanced`, no longer removes the Maven local repository
  (`~/.m2/repository`), and documents that hard-linked files are skipped.
- `user-logs` now matches only `*.log` and `*.log.*` rotation files (no broad `*.old`/
  `*.gz` globs).
- `clean` and scan results report item errors in their exit code: any item error returns `1`
  (before the `requires-root` exit code), and a failed/absent `journalctl` counts as a
  failure.

### Fixed

- Root mode no longer trusts `HOME`, `XDG_*`, `WINSCRUB_*_DIR` or `WINSCRUB_MANIFEST`; it
  uses the root account's home and rejects the manifest override.
- Cleanup roots are canonicalized, so systems with a symlinked `/home` (for example
  Fedora Silverblue's `/home` → `/var/home`) no longer reject every item; symlink and
  resolved-root checks remain in place.
- `--path` no longer allows a delete-root parent directory outside the filter to be
  removed.
- Non-root scans no longer traverse root-only system directories; they report zero bytes
  and `requires-root`.
- Root mode validates cleanup-root ownership and permissions when running as real root,
  and external executables must be fixed-path, root-owned and not group/world-writable.

## [0.1.0] - 2027-01-02

### Added

- Initial Linux CLI (`winscrub`) as an independent project under `linux/` in the WinScrub
  repository, with its own solution, build settings, tests and CI. The Windows solution is
  not modified.
- Commands: `scan` (read-only), `clean`, `list-items`, `history`, `config`, `version`,
  `help`; every command supports `--help`, and `scan`/`clean`/`list-items`/`history`/`config`/
  `version` support `--json`.
- Manifest-driven cleanup items (`schemaVersion` 1, `risk`, `defaultSelected`, `handler`,
  `parameters`) with Linux handlers `files`, `trash` and `journal`.
- Built-in items: `user-cache`, `user-thumbnails`, `browser-cache` (safe, default-selected),
  `trash`, `user-logs`, `developer-caches` (caution), `system-logs` (advanced, root),
  `journal-vacuum` (caution, root), `package-cache` (caution, root).
- Risk model: only `safe` items may be default-selected; `caution`/`advanced` items require
  explicit selection plus `--accept-risky` or a typed `yes` confirmation.
- Safety: whitelisted path variables, manifest-only roots, no `/` or `$HOME` roots, no
  symlink following, special files and hard links skipped, per-file path re-validation and
  failure isolation, no privilege escalation and no `sudo`.
- Selection and confirmation options: `--safe`, `--all`, `--items`, `--path`, `--yes`,
  `--dry-run`, `--accept-risky`.
- XDG storage: `config.json` under `$XDG_CONFIG_HOME/winscrub`, `history.jsonl` under
  `$XDG_DATA_HOME/winscrub`, leveled logs under `$XDG_STATE_HOME/winscrub/logs`; whole-
  directory overrides via `WINSCRUB_CONFIG_DIR`, `WINSCRUB_DATA_DIR`, `WINSCRUB_STATE_DIR`,
  and a manifest override via `WINSCRUB_MANIFEST`.
- `history.jsonl` records one clean run per line, including each file's path, bytes, status
  and reason; dry runs and previews are not recorded.
- Exit codes: 0 success, 1 general failure, 2 invalid arguments, 3 root required, 4 user
  cancelled.
- Documentation: README, architecture, cleanup-item reference and design decisions under
  `linux/docs/`.
- Tests: unit and temporary-directory integration tests (manifest validation, path
  expansion, symlink/escape protection, exclusions, handlers, storage, CLI flags and JSON),
  with platform-limited cases skipped on unsupported hosts.
- GitHub Actions: Linux CI on Ubuntu with multi-distro container smoke tests, and a
  tag-driven release workflow producing `linux-x64`/`linux-arm64` tarballs with SHA256
  checksums.
