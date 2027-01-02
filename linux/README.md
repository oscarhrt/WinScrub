# WinScrub Linux CLI

WinScrub Linux CLI (`winscrub`) is a standalone, manifest-driven cleanup tool for Linux,
inspired by the Windows WinScrub. It lives in its own project directory (`linux/`) inside
this repository, has its own solution file and build settings, and does not modify or depend
on the Windows solution. The Windows WinScrub (C#/.NET + WPF GUI + CLI) remains the main
product at the repository root.

- Current version: **0.1.3** (tracks the WinScrub release version)
- License: MIT (see [LICENSE](LICENSE))
- Supported targets: `linux-x64` and `linux-arm64` (glibc; musl/Alpine is not a release target)

## Non-goals

- **No GUI.** This project is a CLI only; the WPF GUI is not ported.
- **No automatic `sudo`.** The CLI never escalates privileges. Root-only items are skipped
  unless you run the process as root yourself.
- **No Windows support.** This project targets Linux only; use the Windows WinScrub at the
  repository root on Windows.
- **No restore point / UAC / Recycle Bin.** Deletion is permanent and cannot be undone.
- **No arbitrary-path cleaning.** Only paths declared in the manifest are cleaned, and
  `--path` can only narrow those paths.

## Installation

### Release binary (recommended)

Linux CLI assets are published in the same GitHub Release as WinScrub for Windows. Each
release provides self-contained single-file executables (the .NET runtime is bundled; no
.NET installation is required) and native packages:

```
winscrub-<version>-linux-x64.tar.gz
winscrub-<version>-linux-x64.tar.gz.sha256
winscrub-<version>-linux-arm64.tar.gz
winscrub-<version>-linux-arm64.tar.gz.sha256
winscrub_<version>_amd64.deb
winscrub_<version>_amd64.deb.sha256
winscrub_<version>_arm64.deb
winscrub_<version>_arm64.deb.sha256
winscrub-<version>-1.x86_64.rpm
winscrub-<version>-1.x86_64.rpm.sha256
winscrub-<version>-1.aarch64.rpm
winscrub-<version>-1.aarch64.rpm.sha256
SHA256SUMS-linux.txt
```

Verify and install a tarball:

```bash
sha256sum -c SHA256SUMS-linux.txt
tar -xzf winscrub-0.1.3-linux-x64.tar.gz
sudo install -m 0755 winscrub-0.1.3-linux-x64/winscrub /usr/local/bin/winscrub
winscrub version
```

Or install a native package (both install `/usr/bin/winscrub` and documentation under
`/usr/share/doc/winscrub`):

```bash
sudo apt install ./winscrub_0.1.3_amd64.deb          # Debian/Ubuntu x64
sudo apt install ./winscrub_0.1.3_arm64.deb          # Debian/Ubuntu ARM64
sudo dnf install ./winscrub-0.1.3-1.x86_64.rpm       # Fedora/RHEL x64
sudo dnf install ./winscrub-0.1.3-1.aarch64.rpm      # Fedora/RHEL ARM64
winscrub version
```

Installing to a system directory needs `sudo`, but `winscrub` itself never calls `sudo`.

### Build from source

Requirements: .NET SDK 10.0 or later, on any OS (the build is cross-platform).

```bash
dotnet publish linux/src/WinScrub.Linux.Cli/WinScrub.Linux.Cli.csproj \
  -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -o dist/linux-x64
# or: -r linux-arm64
./dist/linux-x64/winscrub version
```

## Commands

```
winscrub <command> [options]

scan        Show reclaimable space. Read-only; never deletes anything.
clean       Clean the selected items. Requires --yes; without it only a preview is shown.
list-items  List cleanup items with risk, handler and parameters.
history     Show recent clean runs from history.jsonl.
config      View or change settings (list | get <key> | set <key> <value> | reset).
version     Show version information.
help        Show help for a command: winscrub help [command]
```

Every command supports `--help` (for example `winscrub clean --help`). `scan`, `clean`,
`list-items`, `history`, `config` and `version` support `--json`. `help` prints the general
help, or command-specific help when given a command name (`winscrub help clean`).

### `scan` (read-only)

Scans the selected items and reports reclaimable bytes and file counts. It never deletes,
moves or modifies a file.

```bash
winscrub scan                       # default selection: default-selected safe items
winscrub scan --safe                # every safe item
winscrub scan --all --json          # every item, machine-readable
winscrub scan --items user-cache,browser-cache
winscrub scan --items developer-caches --path ~/.cache/pip
```

Exit codes: `0` success, `1` failure reading the manifest, an item error, or an unexpected
error, `2` invalid arguments. Root-only items that are unavailable to a normal user are
reported as `requires-root`; that alone does not change the scan exit code.

### `clean`

`clean` deletes files from the selected items. **Deletion is permanent** — there is no
restore point, no trash for cleaned files and no undo.

```bash
winscrub clean                      # preview only: lists what would be cleaned, exits 0, deletes nothing
winscrub clean --yes                # clean the default-selected safe items
winscrub clean --yes --dry-run      # simulate a clean; deletes nothing and writes no history
winscrub clean --yes --items trash --accept-risky
winscrub clean --yes --all --accept-risky --dry-run
winscrub clean --yes --items package-cache --accept-risky
```

Confirmation and risk rules:

- Without `--yes` (and without `--dry-run`) `clean` only prints a preview and exits `0`;
  nothing is deleted and no history is written.
- `--dry-run` simulates a clean without deleting anything and without writing history. A
  dry run does not require `--yes`; `--yes` is still needed for any real deletion.
- `caution` and `advanced` items are never selected by default. They must be selected
  explicitly with `--items` or `--all`, **and** confirmed a second time:
  - `--accept-risky` confirms them non-interactively; or
  - when stdin is a terminal, `clean` asks you to type `yes`.
  - If stdin is redirected (for example in a script) and `--accept-risky` is missing, the
    command refuses with exit code `2`. Typing anything other than `yes` exits `4`.

Common options for `scan` and `clean`:

| Option | Meaning |
| --- | --- |
| `--safe` | Select every `safe` item (the default is the default-selected safe items). |
| `--all` | Select every item, including `caution` and `advanced` items. |
| `--items <ids>` | Comma-separated item ids (`,`, `;`, `:` separators also work); may be repeated. |
| `--path <dir>` | Only operate on files inside this directory. It narrows the manifest roots and can never add a new root. It does not apply to `package-cache` or `journal-vacuum`, and a delete-root policy never removes a directory above the filter. |
| `--json` | Emit JSON instead of a table. |

### `list-items`

```bash
winscrub list-items
winscrub list-items --json
```

Shows id, title, risk, default selection, root requirement, handler and parameters. The
JSON form is an array of `{id, title, description, risk, defaultSelected, requiresAdmin,
handler, exclusiveGroup, parameters}`.

### `history`

```bash
winscrub history            # last 10 runs
winscrub history --limit 3
winscrub history --json
```

Shows the most recent clean runs from `history.jsonl`. Each run includes every file path
with its bytes, status (`deleted`, `would-delete`, `skipped`, `failed`) and reason. Real
runs are recorded; previews and dry runs are not.

### `config`

```bash
winscrub config                              # list all keys
winscrub config list --json
winscrub config get logLevel
winscrub config set logLevel debug           # error | warning | info | debug
winscrub config set logRetentionDays 14      # 0-3650; 0 disables pruning
winscrub config set historyRetentionRuns 50  # 0-100000; 0 keeps all runs
winscrub config reset
```

Settings are validated when set and when loaded; an invalid `config.json` is reported on
stderr and the defaults are used for that run.

### `version` / `help`

```bash
winscrub version
winscrub version --json
winscrub help clean
```

## Cleanup items and risk levels

The built-in manifest (`src/WinScrub.Linux.Core/Manifest/cleanup-items.json`) is data-driven
and embedded in the binary. It follows the same ideas as the Windows manifest
(`schemaVersion`, `risk`, `defaultSelected`, `handler`, `parameters`) with Linux-appropriate
handlers.

| Id | Risk | Default | Root | What it cleans |
| --- | --- | --- | --- | --- |
| `user-cache` | safe | yes | no | Application caches under `$XDG_CACHE_HOME` (default `~/.cache`), except WinScrub's own state, thumbnails, browser caches, and developer caches handled by other items. |
| `user-thumbnails` | safe | yes | no | `$XDG_CACHE_HOME/thumbnails` (rebuilt by the file manager). |
| `browser-cache` | safe | yes | no | Cache / Code Cache / cache2 directories for Chrome, Chromium, Firefox, Brave, Edge, Vivaldi and Opera profiles. Profiles and cookies are never touched. |
| `trash` | caution | no | no | Empties the freedesktop.org trash (`$XDG_DATA_HOME/Trash`): trashed files and orphaned `.trashinfo` metadata. |
| `user-logs` | caution | no | no | `*.log` and `*.log.*` (rotated log files) older than 30 days under `$XDG_STATE_HOME`, never WinScrub's own logs. |
| `system-logs` | advanced | no | **yes** | Same log patterns older than 30 days under `/var/log`. Clearing system logs removes audit history. |
| `journal-vacuum` | advanced | no | **yes** | Runs a fixed-path `journalctl --vacuum-time=30d` to discard journal entries older than 30 days; `PATH` is never consulted. |
| `package-cache` | caution | no | **yes** | Uses the official package-manager commands (`apt-get clean`, `dnf clean packages`, `pacman -Sc --noconfirm`) for installed managers. Skips when a package-manager transaction is running, requires fixed-path executables, and never touches package metadata or installed packages. |
| `developer-caches` | advanced | no | no | Download/build caches for pip, node-gyp, yarn, pnpm, npm, cargo, Gradle, Go and NuGet. The Maven local repository (`~/.m2/repository`) is intentionally excluded; project sources are never touched. Hard-linked files are skipped. |

Risk levels:

- `safe` — eligible for default selection (`defaultSelected`); today all safe items are
  default-selected. Regenerated on demand, no user data.
- `caution` — off by default; review the description before selecting. Requires explicit
  selection and an extra confirmation.
- `advanced` — off by default; high risk (system logs, audit history). Requires explicit
  selection and an extra confirmation. Items that need root are marked `requiresAdmin`.

Items with `requiresAdmin: true` are skipped with status `requires-root` when the process is
not root; WinScrub never elevates itself. Run it as root yourself if you want them cleaned.

See [docs/cleanup-items.md](docs/cleanup-items.md) for the full item reference and
[docs/architecture.md](docs/architecture.md) for the manifest schema.

## Safety model

- **Read-only scan.** `scan` never deletes, moves or modifies files.
- **Manifest-restricted roots.** Only paths expanded from validated manifest templates are
  cleaned. Path variables come from a fixed whitelist: `$HOME`, `$XDG_CACHE_HOME`,
  `$XDG_CONFIG_HOME`, `$XDG_DATA_HOME`, `$XDG_STATE_HOME`, `$XDG_RUNTIME_DIR`.
  Templates with unknown variables, relative segments, `..`, backslashes or `~` are rejected.
- **Never `/` or `$HOME` itself.** `/`, `$HOME`, ancestors of `$HOME`, `/proc`, `/sys`,
  `/dev`, and WinScrub's own config/data/state/cache directories can never be cleanup roots.
- **No symlink following.** Symbolic links are never traversed or cleaned, and a cleanup root
  itself cannot be a symbolic link. An operating-system symlink above the root (for example
  Fedora's `/home` → `/var/home`) is tolerated by canonicalizing the root and checking that
  each candidate's resolved path stays inside the canonical root. Special files (FIFOs,
  sockets, devices) and hard-linked files are skipped.
- **Per-file validation.** Every file operation re-validates the path against its allowed
  root immediately before acting. A failure on one file is recorded and skipped; it does not
  abort the rest of the clean.
- **No privilege escalation.** WinScrub never invokes `sudo` or any elevation mechanism.
- **Root mode is deliberately conservative.** When the effective UID is 0, WinScrub ignores
  `HOME`, `XDG_*` and `WINSCRUB_*_DIR` for its own paths, uses the root account's home from
  `/etc/passwd` (normally `/root`), and refuses `WINSCRUB_MANIFEST`. Cleanup roots must be
  owned by root and not group/world-writable; external commands must be fixed-path,
  root-owned, and not group/world-writable.
- **No shell.** The only external commands are a fixed-path `journalctl --vacuum-time=<validated value>`
  and the allowlisted package-manager cache commands. They run without a shell; the
  executable is never resolved through `PATH`.
- **Permanent deletion.** There is no restore point, no UAC, and cleaned files do not go to
  the trash. Use `--dry-run` first if you are unsure.

The manifest can be replaced for testing or advanced use with the `WINSCRUB_MANIFEST`
environment variable (a file path); all path safety checks still apply. The override is
rejected with exit code `2` when WinScrub runs as root.

## Configuration, history and logs (XDG)

| Data | Default location | Environment override |
| --- | --- | --- |
| Settings (`config.json`) | `$XDG_CONFIG_HOME/winscrub/config.json` (`~/.config/winscrub/config.json`) | `WINSCRUB_CONFIG_DIR` (replaces the whole `winscrub` directory) |
| History (`history.jsonl`) | `$XDG_DATA_HOME/winscrub/history.jsonl` (`~/.local/share/winscrub/history.jsonl`) | `WINSCRUB_DATA_DIR` |
| Logs (`winscrub-YYYYMMDD.log`) | `$XDG_STATE_HOME/winscrub/logs/` (`~/.local/state/winscrub/logs/`) | `WINSCRUB_STATE_DIR` |

`XDG_*_HOME` variables are honoured; relative values are ignored. `HOME` must be an
absolute path. In root mode the environment is not trusted for these locations: config,
data and state are always under the root account's home (`/root/.config/winscrub`,
`/root/.local/share/winscrub`, `/root/.local/state/winscrub`), and `WINSCRUB_*_DIR` is
ignored. Logs are written at the configured level (`error`, `warning`, `info`, `debug`)
and pruned after `logRetentionDays`.

`history.jsonl` is JSON Lines: **one clean run per line**, with the run id, timestamp,
command, totals, and for each item every file's path, bytes, status and reason. Example
(abridged):

```json
{"runId":"5f0c...","timestampUtc":"2027-01-02T12:00:00.000Z","command":"clean","dryRun":false,"isRoot":false,"bytesCleaned":1024,"filesCleaned":1,"filesSkipped":0,"filesFailed":0,"items":[{"itemId":"user-cache","title":"User Cache","risk":"safe","status":"ok","bytes":1024,"filesCleaned":1,"filesSkipped":0,"filesFailed":0,"note":null,"files":[{"path":"/home/user/.cache/foo","bytes":1024,"status":"deleted","reason":"deleted"}]}]}
```

JSON output uses camelCase keys. `scan --json` reports `timestampUtc`, `isRoot`,
`totalReclaimableBytes`, `totalFileCount` and `items`; `clean --json` reports `runId`,
`timestampUtc`, `dryRun`, `isRoot`, `totalBytesCleaned`, `totalFilesCleaned`,
`totalFilesSkipped`, `totalFilesFailed` and `items` (each with a `files` array).

## Exit codes

| Code | Meaning |
| --- | --- |
| `0` | Success (including previews and dry runs with no item errors). |
| `1` | General failure: manifest/validation failure, unexpected error, any item reported an error, or some files failed. |
| `2` | Invalid arguments or selection (including risky items without confirmation when stdin is redirected, or `WINSCRUB_MANIFEST` as root). |
| `3` | Administrator/root required: only root-only items were skipped because the process is not root (no item errors or file failures). |
| `4` | User cancelled at the confirmation prompt. |

## Testing

```bash
dotnet test linux/WinScrub.Linux.slnx
```

The test suite covers manifest validation, path-template expansion, symlink/escape
protection, exclusion rules, handlers, storage, and CLI behaviour (`--yes`, `--dry-run`,
`--json`, exit codes). Integration tests build temporary directory trees under the system
temp directory and point `HOME`/`XDG_*` at them; they never touch real `/etc`, `/var` or
user data. On non-Linux hosts, symlink and special-file tests that require OS support are
skipped.

CI (`.github/workflows/linux-ci.yml`) builds and tests on Ubuntu and smoke-tests the
published single-file binary in Ubuntu 22.04/24.04, Debian 12, Fedora and Arch Linux
containers. The main `.github/workflows/release.yml` builds the Linux CLI for `linux-x64`
and `linux-arm64` and attaches its tar.gz archives, `.deb` and `.rpm` packages, `.sha256`
files and `SHA256SUMS-linux.txt` to the same GitHub Release as the Windows installers and
portable ZIPs. `.github/workflows/linux-release.yml` is a manual workflow for attaching
Linux assets to an existing release. Neither workflow requires secrets. The `.deb`/`.rpm`
packages are built by `linux/packaging/build-packages.sh` with `dpkg-deb` and `rpmbuild`
(`rpm` is installed on the Ubuntu runner); the package version and architecture are taken
from the workflow inputs and matrix.

### Releasing

The Linux CLI shares the WinScrub version number (`0.1.3` in
`linux/Directory.Build.props`) and is released as part of the normal WinScrub release:

1. Update the version in the repository build files and changelogs.
2. Run the main `Release` workflow with `version`/`tag` inputs; it builds Windows and Linux,
   creates the tag and publishes one release containing both platforms' assets.
3. For an already-published release that is missing Linux assets, run the
   `Linux CLI release assets` workflow with the existing `tag` and matching `version`.

Each archive is named `winscrub-<version>-<rid>.tar.gz` (for example
`winscrub-0.1.3-linux-x64.tar.gz`), contains `winscrub`, `README.md` and `LICENSE`, and has
a matching `.sha256` file. Each run also produces
`winscrub_<version>_{amd64,arm64}.deb` and
`winscrub-<version>-1.{x86_64,aarch64}.rpm` packages with matching `.sha256` files and a
combined `SHA256SUMS-linux.txt`.

## Project layout

```
linux/
├── WinScrub.Linux.slnx                 solution (Core, Cli, Tests)
├── Directory.Build.props               build settings, version, product metadata
├── README.md / CHANGELOG.md / LICENSE
├── docs/                               architecture, decisions, cleanup items
├── packaging/build-packages.sh         builds .deb/.rpm release packages
├── src/WinScrub.Linux.Core/            manifest, engine, safety, storage, CLI support
│   ├── Manifest/cleanup-items.json     embedded cleanup manifest
│   └── Resources/Strings.resx          item titles and descriptions
├── src/WinScrub.Linux.Cli/             the `winscrub` executable (Program.cs)
└── tests/WinScrub.Linux.Tests/         xUnit unit + integration tests
```

The Windows solution (`WinScrub.sln`) does not reference anything under `linux/`, and
`linux/` has its own `Directory.Build.props`, so the Windows build is unaffected.

## Design documentation

- [docs/architecture.md](docs/architecture.md) — components, manifest schema, handlers, JSON.
- [docs/decisions.md](docs/decisions.md) — design decisions and their rationale.
- [docs/cleanup-items.md](docs/cleanup-items.md) — every built-in item and its risk.
