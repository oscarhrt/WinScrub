# Changelog

All notable changes to WinScrub Linux CLI are documented in this file.

The format follows Keep a Changelog; version numbers follow Semantic Versioning. This
project has its own version line, independent of the Windows WinScrub.

## [Unreleased]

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
