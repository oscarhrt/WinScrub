# Architecture

This document describes the internals of the WinScrub Linux CLI. The product rules live in
the [README](../README.md); the design rationale is in [decisions.md](decisions.md); the
cleanup items are in [cleanup-items.md](cleanup-items.md).

## Goals and constraints

- A small, auditable CLI that cleans only what a data-driven manifest allows.
- Safe by default: read-only `scan`, explicit `clean --yes`, and an extra confirmation for
  `caution`/`advanced` items.
- No privilege escalation, no shell, no restore point — deletion is permanent and must be
  obvious.
- One self-contained executable per architecture (`linux-x64`, `linux-arm64`), no runtime
  dependency on the target machine.
- Independent of the Windows solution: its own `.slnx`, `Directory.Build.props`, tests and
  CI, so the Windows build cannot be affected.

## Project layout

```
linux/
├── WinScrub.Linux.slnx
├── Directory.Build.props            Version, Product, Nullable, TreatWarningsAsErrors
├── docs/
├── src/WinScrub.Linux.Core/         library: manifest, engine, safety, storage, CLI support
│   ├── Cli/                         CommandLineParser, Help, CliOutput (formatters + JSON DTOs)
│   ├── Engine/                      CleanupEngine, Models
│   ├── Manifest/                    ManifestModel, ManifestLoader, ItemSelection, cleanup-items.json
│   ├── Resources/                   Strings.resx (item titles/descriptions) + Strings.cs
│   ├── Runtime/                     AppPaths, ExpansionContext, RuntimeEnvironment, FileSystemProbe, LinuxNative
│   ├── Safety/                      PathTemplate, PathGuard, Wildcard, SafetyException
│   └── Storage/                     AppSettings/SettingsStore, HistoryStore, FileLogger
├── src/WinScrub.Linux.Cli/          thin executable: Program.cs (CliHost, exit codes)
└── tests/WinScrub.Linux.Tests/      xUnit tests (unit + temp-directory integration)
```

`WinScrub.Linux.Cli` depends on `WinScrub.Linux.Core`. `Core` does not reference the
Windows projects and contains no console I/O (`System.Console`); it writes only through the
injected `TextWriter`s in the CLI. `Cli` exposes `internal static int Run(string[] args,
CliHost host)` (visible to the test project via `InternalsVisibleTo`) so tests can drive the
whole CLI with fake environment variables, streams and clock.

## Command flow

1. `Program.Main` sets a UTF-8 console encoding when stdout is a terminal and calls
   `Run(args, CliHost.System())`.
2. `Program.Execute` handles help/`--help`, parses the command line
   (`CommandLineParser.Parse` with a per-command option spec), and dispatches to the command.
3. Each command creates a `CommandContext` that resolves XDG paths (`AppPaths.Resolve`),
   loads settings (`SettingsStore`), and builds the `FileLogger`. It then loads the manifest
   (built-in embedded resource, or the file named by `WINSCRUB_MANIFEST`).
4. `scan`/`clean` resolve the item selection (`ItemSelection.Resolve`) and call
   `CleanupEngine.Scan`/`CleanupEngine.Clean`, which iterate over the selected items.
5. The result is formatted as a table or JSON (`CliOutput`), and `Program` maps it to an exit
   code (see below). Real clean runs append a record to `history.jsonl`.

Exceptions: `CliUsageException` → exit 2; `ManifestValidationException` → exit 1 (all
validation errors are printed); any other exception → exit 1 with `Error: <message>`.

## Manifest schema (`schemaVersion: 1`)

The manifest is JSON embedded as `WinScrub.Linux.Core.Manifest.cleanup-items.json`. It is
validated strictly on load (`ManifestLoader`), including unknown properties.

```json
{
  "schemaVersion": 1,
  "items": [
    {
      "id": "user-cache",
      "titleKey": "Item.user-cache.Title",
      "descriptionKey": "Item.user-cache.Description",
      "risk": "safe",
      "defaultSelected": true,
      "requiresAdmin": false,
      "handler": "files",
      "exclusiveGroup": null,
      "parameters": { "locations": [ /* ... */ ] }
    }
  ]
}
```

Item fields:

| Field | Type | Rules |
| --- | --- | --- |
| `id` | string | Required, unique, matches `^[a-z0-9]+(?:-[a-z0-9]+)*$`. |
| `titleKey` / `descriptionKey` | string | Required resource keys in `Strings.resx` (`Item.<id>.Title` / `.Description`). |
| `risk` | string | One of `safe`, `caution`, `advanced`. |
| `defaultSelected` | bool | May only be `true` when `risk` is `safe`. Defaults to `false`. |
| `requiresAdmin` | bool | True for items that need root; they are skipped (status `requires-root`) when not root. |
| `handler` | string | One of `files`, `trash`, `journal`. |
| `exclusiveGroup` | string? | Optional overlap marker; currently informational (scan sums per item). |
| `parameters` | object | Handler-specific; validated by handler. |

Location fields (`parameters.locations[]`):

| Field | Type | Rules |
| --- | --- | --- |
| `path` | string | Required. A validated template (see below), never `$HOME` itself, never `/`. |
| `patterns` | string[] | Optional glob filters (`*`, `?`, `**`). If present, only matching files are cleaned. A pattern without `/` matches the file name; `**` spans directories. |
| `excludePatterns` | string[] | Optional glob filters; matching paths are skipped (`excluded`). |
| `excludeChildren` | string[] | Optional names of direct children of the location root to skip. Must not contain `/`. Used to protect e.g. `winscrub`, `thumbnails`, `partial`, `lock`. |
| `recursive` | bool | Default `true`. |
| `deleteRoot` | bool | Default `false`. After cleaning the contents, delete the location root if it is now empty. Cannot be combined with `patterns` or `excludePatterns`. |
| `minAgeDays` | int | Default `0`. Only files modified before `now - minAgeDays` are cleaned (`too recent` otherwise). |

`parameters` for `trash` has `directories` (array of literal or variable-rooted paths; each is
the freedesktop `Trash` directory with `files/` and `info/`) and optional `minAgeDays`.
`parameters` for `journal` has `action` (only `vacuumTime`) and `value` (must match
`^[0-9]+(?:d|w|M|y|s)$`, e.g. `30d`). `parameters` for `packageManager` has `managers`
(a subset of `apt`, `dnf`, `pacman`).

Path templates are validated by `PathTemplate.Validate`:

- Allowed variables: `$HOME`, `$XDG_CACHE_HOME`, `$XDG_CONFIG_HOME`, `$XDG_DATA_HOME`,
  `$XDG_STATE_HOME`, `$XDG_RUNTIME_DIR`. The variable must be the first segment; `$HOME/...`
  or a plain absolute path (e.g. `/var/log`, `/var/cache/apt/archives`) are allowed.
- Rejected: empty templates, NUL, backslashes, `~`, a trailing `/`, empty segments, `.` or
  `..` segments, unknown variables, non-leading `$`, and relative paths that do not start
  with an allowed variable.
- `$HOME` alone is rejected as a cleanup root (enforced both when validating templates and in
  `PathGuard.ValidateRoot`).

`WINSCRUB_MANIFEST=<file>` loads a different manifest file for testing or advanced use. It
does not relax any safety checks; tests use it to exercise custom item definitions. It is
rejected with exit code 2 when the process runs as root (`AppPaths`/`Program`); root mode
never trusts manifest selection from the environment.

## Handlers

### `files`

The main handler. For each location root, `CleanupEngine` resolves the template
(`PathTemplate.Expand`), validates the root (`PathGuard.ValidateRoot`), and enumerates the
contents. For every candidate file it:

1. re-checks filters (`patterns`, `excludePatterns`, `minAgeDays`, `--path`) — non-matching
   files are not part of the result;
2. on `clean`, re-validates the path against the allowed root (`PathGuard.TryValidateCandidate`);
3. inspects the file with `lstat` (`FileSystemProbe`): symlinks are skipped (`symbolic link`),
   special files (FIFO/socket/device) are skipped (`special file`), hard links
   (`LinkCount > 1`) are skipped (`hard link`);
4. deletes the file for a real run (`deleted`) or reports `would-delete` for a dry run; a
   per-file `IOException`/`UnauthorizedAccessException` is recorded as `failed` and does not
   stop the item.

`deleteRoot` removes the root directory only when it is empty at the end (real run) or would
become empty (dry run). Non-empty roots are left in place and reported as `skipped`.

`scan` runs the same collection logic without deletions and reports reclaimable bytes and
file counts. Items that `requiresAdmin` when not root are reported as `requires-root` with a
note.

### `trash`

Empties freedesktop trash directories: files under `Trash/files/` and orphaned `*.trashinfo`
metadata under `Trash/info/` whose matching trashed file no longer exists. It does not follow
symlinks and keeps the same per-file validation, dry-run and skip semantics as `files`.
`minAgeDays` is applied to trashed files.

### `journal`

Only one operation is supported: `<journalctl> --vacuum-time=<value>` (`value` validated by
the loader, e.g. `30d`). `journalctl` is resolved only from fixed system paths (never
`PATH`; for example `/usr/bin/journalctl`, `/bin/journalctl`, `/usr/sbin/journalctl`). Run as
real root, the executable must be a regular root-owned file that is not group/world-writable.
The command is run via `ICommandRunner` without a shell. A dry run reports what would run
and does not invoke `journalctl`. Requires root; without root it is skipped (`requires-root`).
A missing, unsafe, or failed `journalctl` makes the item report an error (exit code 1).
`--path` does not apply and yields a note.

### `packageManager`

Runs the package manager's own cache command instead of deleting cache files directly:

| Manager | Command |
| --- | --- |
| apt | `apt-get clean` |
| dnf | `dnf clean packages` |
| pacman | `pacman -Sc --noconfirm` |

Executables are resolved only from fixed system paths. In root mode they must be regular,
root-owned, and not group/world-writable. On Linux, if a package-manager process is running
(checked by scanning `/proc/*/comm` for `apt`, `apt-get`, `aptitude`, `dpkg`, `dnf`, `yum`,
`rpm`, `pacman`, `unattended-upgr`), the item is skipped with a note. A missing manager is
skipped; if no configured manager is available the item reports an error. `--path` does not
apply. A dry run reports the resolved executable and arguments without running them.

## Safety enforcement

- **Path templates** (`PathTemplate`): whitelist-only variables, segment validation, and
  symlink-safe expansion. Wildcard segments (`*`, `?`) are expanded over directory entries
  with `Wildcard.IsMatch`, and entries that are symbolic links are dropped. A literal segment
  that is a symbolic link is also dropped, so a template can never traverse a link.
- **Root validation** (`PathGuard.ValidateRoot`): rejects `/`, `$HOME`, ancestors of `$HOME`,
  anything under `/proc`, `/sys`, `/dev`, and WinScrub's own config/data/state/cache
  directories. The root must exist as a real directory (the root path itself must not be a
  symbolic link). On Linux the existing root is canonicalized with `realpath`, so a
  symlinked operating-system base such as `/home` → `/var/home` works while every segment
  below the root is still checked. In root mode (euid 0) the root must be owned by root and
  not group/world-writable.
- **Candidate validation** (`PathGuard.TryValidateCandidate`): the normalized candidate must
  be inside the allowed root; each path component below the root is checked with `lstat` for
  symlinks (and must exist for intermediate components); on Linux the candidate's
  `realpath` must stay inside the canonical root. Re-validation happens immediately before
  every file operation.
- **`--path` filter** (`PathGuard.ValidateFilter`): must exist, not be a symlink, and not be
  `/`, `$HOME`, an ancestor of `$HOME`, a protected path. It is canonicalized like a root.
  The filter only narrows the manifest roots; it can never introduce a root. A delete-root
  policy only removes a directory when the filter is absent or inside (or equal to) that
  root, never an ancestor of the filter.
- **Root-mode environment**: `AppPaths`/`ExpansionContext` ignore `HOME`, `XDG_*` and
  `WINSCRUB_*_DIR` when the effective UID is 0, use the root account's passwd home (normally
  `/root`), and place WinScrub storage under that home. External executables must resolve
  from fixed paths, be root-owned, and not group/world-writable.
- **No special files / hard links**: `FileSystemProbe.Probe` returns the kind and link count
  from `lstat` (P/Invoke on Linux, with a portable fallback on non-Linux dev hosts), and the
  engine skips anything that is not a regular file.
- **Per-file failure isolation**: collection/delete errors are recorded in the result
  (`failed`) with the reason; the remaining files and items continue. A single failure does
  not abort the run. Exit code 1 is returned when any item reported an `error` status or any
  file failed.
- **No elevation / no shell**: the CLI never invokes `sudo`; the only external processes are
  a fixed-path `journalctl` with validated arguments and the allowlisted package-manager
  cache commands, all run without a shell.

## JSON contracts

`CliJson` serializes with camelCase property names and indented output; `--json` on each
command prints one JSON document.

- `scan --json`: `{timestampUtc, isRoot, totalReclaimableBytes, totalFileCount, items:[{id,
  title, risk, requiresAdmin, reclaimableBytes, fileCount, status, note}]}`
- `clean --json`: `{runId, timestampUtc, dryRun, isRoot, totalBytesCleaned, totalFilesCleaned,
  totalFilesSkipped, totalFilesFailed, items:[{id, title, risk, requiresAdmin, bytesCleaned,
  filesCleaned, filesSkipped, filesFailed, status, note, files:[{path, bytes, status,
  reason}]}]}`
- `list-items --json`: array of `{id, title, description, risk, defaultSelected,
  requiresAdmin, handler, exclusiveGroup, parameters}`
- `history --json`: array of history records (see below)
- `config list/get --json`, `version --json`: small objects
- A `clean` preview without `--yes` and without `--dry-run` emits the scan JSON shape (the
  preview has no deletions).

Status values: item `status` is `ok`, `requires-root` or `error`; file `status` is `deleted`,
`would-delete`, `skipped` or `failed`.

## Storage

- **Settings** (`SettingsStore`, `$XDG_CONFIG_HOME/winscrub/config.json`): `schemaVersion`,
  `logLevel` (`error|warning|info|debug`), `logRetentionDays` (0–3650, 0 disables pruning),
  `historyRetentionRuns` (0–100000, 0 keeps all). Invalid files load as defaults and produce a
  warning; writes use a temp file and replace.
- **History** (`HistoryStore`, `$XDG_DATA_HOME/winscrub/history.jsonl`): one JSON object per
  line per real clean run, containing every file's path, bytes, status and reason. Bad lines
  are skipped on read; `Prune(n)` keeps the last `n` runs when configured. Appends only for
  real clean runs (not previews or dry runs).
- **Logs** (`FileLogger`, `$XDG_STATE_HOME/winscrub/logs/winscrub-YYYYMMDD.log`): leveled
  lines with UTC timestamps; pruning removes files older than `logRetentionDays`. Logging is
  best-effort and never fails a command.
- `WINSCRUB_CONFIG_DIR`, `WINSCRUB_DATA_DIR`, `WINSCRUB_STATE_DIR` override the whole
  `winscrub` directory (not just the XDG base), which tests use to stay hermetic.

## Exit codes

| Code | Name | When |
| --- | --- | --- |
| 0 | `Success` | Command completed; previews and dry runs with no item errors are success. |
| 1 | `GeneralFailure` | Manifest validation error, unexpected error, any item reported an `error` status, or some files failed. |
| 2 | `InvalidArguments` | Bad options, unknown item, conflicting flags, unsafe path, risky items without confirmation when stdin is redirected, or `WINSCRUB_MANIFEST` used as root. |
| 3 | `AdministratorRequired` | A clean skipped root-only items, with no item errors and no files failed. |
| 4 | `UserCancelled` | The user did not type `yes` at the confirmation prompt. |

`clean` returns 1 when any item has `status: error` or any file failed; that takes precedence
over `requires-root`. It returns 3 only when at least one root-only item was skipped
(`requires-root`) and there were no item errors or file failures. Root-only items are
treated as skipped, not cleaned, and the run still records history. `scan` also returns 1
when any item reports `error`; root-only items shown as `requires-root` do not by themselves
make a scan fail.

## Testability

- `IRuntimeEnvironment` abstracts environment variables, root status, the root account
  home, the clock, OS/arch, fixed-path executable lookup and the command runner.
  `FakeEnvironment` and `RecordingCommandRunner` in the tests let the engine be exercised
  without touching the host.
- `CliHost.ForTest(output, error, input, environment)` drives `Program.Run` in-process with
  string writers/readers; tests assert stdout, stderr and exit codes for every command and
  error path.
- `TempWorkspace` builds a temporary `home/` and points `HOME`, `XDG_*_HOME` at it; tests
  create files, symlinks, hard links, old/new timestamps and FIFOs there. They never operate
  on real `/etc`, `/var` or user data. Platform-specific tests that need symlink/FIFO support
  are skipped when the host cannot create them.
- `WINSCRUB_MANIFEST` lets tests load small custom manifests through the normal CLI path.

## CI and release

- `.github/workflows/linux-ci.yml`: on pushes/PRs touching `linux/`, restores/builds/tests
  `linux/WinScrub.Linux.slnx` on `ubuntu-latest` with .NET `10.0.x`, publishes the
  `linux-x64` single-file binary, and smoke-tests it inside `ubuntu:22.04`, `ubuntu:24.04`,
  `debian:12`, `fedora:41` and `archlinux:latest` containers (running `version`,
  `list-items --json`, `scan --json` and `clean --dry-run --json` against a throwaway
  `HOME`).
- `.github/workflows/release.yml` (main release): builds the Windows installers/ZIPs and the
  Linux CLI `linux-x64`/`linux-arm64` single-file binaries, packages Linux as
  `winscrub-<version>-<rid>.tar.gz` with a `.sha256` file and combined
  `SHA256SUMS-linux.txt`, and publishes all assets in one GitHub Release. The Linux version
  is `linux/Directory.Build.props` and matches the release version.
- `.github/workflows/linux-release.yml`: manual `workflow_dispatch` workflow
  (`tag`/`version`) that validates the tag equals `v<version>` and matches
  `linux/Directory.Build.props`, builds and tests the same Linux artifacts, and uploads them
  with `gh release upload --clobber` to an existing release. It does not create or replace a
  release. No secrets are required (the workflow uses the automatic `GITHUB_TOKEN` with
  `contents: write`).

## Link to the Windows product

The Windows WinScrub (C#/.NET + WPF + CLI) remains at the repository root. This project
borrows its concepts — manifest-driven items, `risk`/`defaultSelected`/`handler`/
`parameters`, `--json`, exit codes 0–4, and the safety-first attitude — but not its code,
GUI, Windows-only handlers (DISM, WinSxS, Recycle Bin, AppX, PowerShell, Powercfg) or its
elevation/restore-point model. See [decisions.md](decisions.md) for the rationale.
