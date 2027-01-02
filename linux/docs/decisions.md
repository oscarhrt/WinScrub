# Design decisions

Decisions are recorded in the order they were made. Each records the choice and the reason,
including the alternative that was rejected.

## D-001 — New isolated project directory inside the existing repository

**Decision:** the Linux CLI lives in `linux/` in the existing WinScrub repository, with its
own solution (`WinScrub.Linux.slnx`), its own `Directory.Build.props`, tests and CI workflows.
The Windows solution `WinScrub.sln` is not modified and references nothing under `linux/`.

**Why:** the products share concepts and documentation; keeping them in one repository makes
reviews easy and avoids two release histories. MSBuild takes the nearest
`Directory.Build.props`, so the root Windows settings cannot leak into the Linux projects,
and the Windows `dotnet restore WinScrub.sln` never sees the Linux projects. Keeping the
Windows project untouched satisfies the requirement that the Windows build is unaffected.
**Rejected:** a separate repository (harder to discover and to keep in sync; separate
issues/PR flow); adding projects to `WinScrub.sln` (would tie the builds together and risk
breaking Windows CI).

## D-002 — C#/.NET 10, self-contained single-file, over Rust/Go

**Decision:** implement the Linux CLI in C# on .NET 10, published as self-contained
single-file executables for `linux-x64` and `linux-arm64`.

**Why:**

- The product concepts (`schemaVersion`, `risk`, `defaultSelected`, `handler`, `parameters`,
  `resx`-keyed titles, exit codes 0–4, JSON output) map directly onto the existing C# models
  and tooling, so the manifest schema and conventions stay recognizable to Windows users.
- One toolchain for the whole repository (the SDK is already required for the Windows
  product); contributors do not need Rust or Go installed.
- .NET 10 publishes a self-contained single file that needs no runtime on the target, and
  the single small P/Invoke surface (`lstat`, `geteuid`) is enough for the Linux-specific
  parts.
- Strong typing plus the xUnit suite give high confidence in the path-safety rules.

**Trade-offs:** the single-file binary is larger than a Go/Rust binary (roughly 40 MB for
`linux-x64` with compression enabled), and target distros must be glibc based. Neither
matters for a cleanup CLI. **Rejected:** Rust (best binary size/startup, but a second
toolchain and a rewrite of the manifest/resource concepts); Go (simple static binaries, but
no reuse of the C# concepts the user asked to keep).

## D-003 — Linux-native manifest and handlers

**Decision:** `linux/src/WinScrub.Linux.Core/Manifest/cleanup-items.json` is a new manifest
with `schemaVersion: 1` and Linux-appropriate items. Handlers are `files`, `trash` and
`journal`. Windows-only mechanisms (DISM, WinSxS, Recycle Bin, AppX, PowerShell, Powercfg)
are not ported.

**Why:** each handler must do something meaningful and safe on Linux. `files` covers
ordinary caches/logs; `trash` understands the freedesktop.org trash; `journal` delegates to
`journalctl` for systemd journals. Reusing Windows handler names would only add code that
cannot run on Linux. **Rejected:** keeping the Windows handler set for schema compatibility
(dead code and misleading CLI output).

## D-004 — Risk model: only `safe` items can be default-selected

**Decision:** risk levels are `safe`, `caution`, `advanced`. Only `safe` items may have
`defaultSelected: true` (the loader rejects anything else). `caution`/`advanced` items can
only be selected through `--items` or `--all`, and real cleaning of them additionally needs
`--accept-risky` or typing `yes` when stdin is a terminal.

**Why:** the default `winscrub clean --yes` should never touch anything that is not
regenerable cache data. The extra confirmation makes `--all` a deliberate two-step action
and protects scripts: if stdin is redirected and `--accept-risky` is missing, the command
fails with exit 2 instead of hanging or silently deleting. `--safe` selects every safe item
(the default selection is the default-selected subset). **Rejected:** treating `--all` as
sufficient confirmation (one flag is too easy to copy-paste); prompting on stdin even when
not a terminal (would hang CI).

## D-005 — No privilege escalation, no sudo

**Decision:** the CLI never invokes `sudo` or any elevation mechanism. Items marked
`requiresAdmin` are skipped with status `requires-root` when the process is not root, and a
clean that skipped root-only items exits with code 3 (unless a file failed, which exits 1).

**Why:** silently running half the cleanup as root is surprising and hard to audit; a
cleanup tool should never acquire new privileges on its own. Users who want those items run
`sudo winscrub clean ...` themselves and see the command and its selected items. This
replaces the Windows UAC flow. **Rejected:** invoking `pkexec`/`sudo` (requires interaction,
unpredictable in scripts); failing the whole command when a root item is selected (ordinary
user cleans should still clean user items).

## D-006 — No restore point; deletion is permanent

**Decision:** there is no system restore point, snapshot or trash redirection. `scan` is
read-only; `clean` without `--yes` is a preview; `--dry-run` simulates without deleting;
real deletions are permanent and are recorded in history.

**Why:** Linux has no uniform snapshot mechanism, and the CLI cannot rely on backups. The
safety net is the preview/dry-run flow, explicit confirmation, conservative item selection
and the persisted history. The README and help text state permanence plainly. **Rejected:**
moving files to a custom trash (needs extra disk space and a second cleanup flow; the user
explicitly asked for permanent deletion semantics).

## D-007 — Path safety model

**Decision:** clean only paths derived from validated manifest templates. Path variables are
the whitelist `$HOME`, `$XDG_CACHE_HOME`, `$XDG_CONFIG_HOME`, `$XDG_DATA_HOME`,
`$XDG_STATE_HOME`, `$XDG_RUNTIME_DIR`. The following are rejected as roots, filters or
candidates: `/`, `$HOME` itself, ancestors of `$HOME`, `/proc`, `/sys`, `/dev`, WinScrub's
own config/data/state/cache directories, symlinks at the cleanup root or below it,
`..`/relative templates, and anything outside the allowed root after real-path resolution.
A symlinked operating-system base above the root (e.g. `/home` → `/var/home`) is tolerated
by canonicalizing the root and comparing canonical paths; the root itself and every segment
below it are still checked. Symlinks are never followed; special files and hard-linked files
are skipped. In root mode (euid 0), cleanup roots must be owned by root and not
group/world-writable. Every file operation re-validates its path. `--path` narrows the
manifest roots and cannot add a root; a delete-root policy never removes an ancestor of the
filter.

**Why:** a cleanup tool is only as safe as its path checks. Validating at load time (template
grammar), at root resolution, before every delete, and again through the real path closes
the common escape routes (symlinked cache directories, `..`, mount tricks) without trusting
the manifest. Skipping hard links avoids deleting a second name for data that may be linked
from outside the cleanup root. **Rejected:** a user-configurable extra-roots list (would
reintroduce the "clean arbitrary path" risk); trusting `realpath` alone (does not cover
symlinks at the leaf and special files); rejecting a root because an OS-managed base
directory is symlinked (breaks Fedora Silverblue-style systems).

## D-008 — XDG layout with whole-directory overrides

**Decision:** settings at `$XDG_CONFIG_HOME/winscrub/config.json`, history at
`$XDG_DATA_HOME/winscrub/history.jsonl`, logs at `$XDG_STATE_HOME/winscrub/logs/`. `HOME` must
be absolute; relative `XDG_*_HOME` values are ignored. `WINSCRUB_CONFIG_DIR`,
`WINSCRUB_DATA_DIR`, `WINSCRUB_STATE_DIR` replace the entire `winscrub` directory (not just
the XDG base), and `WINSCRUB_MANIFEST` replaces the manifest. All are documented in `--help`.
When running as root (effective UID 0), `HOME`, `XDG_*`, and `WINSCRUB_*_DIR` are ignored for
WinScrub's own locations; the root account's passwd home is used instead, and
`WINSCRUB_MANIFEST` is rejected.

**Why:** XDG Base Directory is the standard on Linux and plays well with backups and
containers. The `WINSCRUB_*` overrides are required for predictable tests and make it easy to
keep a profile self-contained. **Rejected:** putting history under the config directory
(history is data, logs are state); honoring relative XDG values (the spec says to ignore
them, and relative paths make safety checks ambiguous).

## D-009 — Exit codes

**Decision:** `0` success, `1` general failure (manifest errors, unexpected errors, any item
reporting an `error` status, or some files failed), `2` invalid arguments/selection/path
(including using `WINSCRUB_MANIFEST` as root), `3` administrator/root required (root-only
items were skipped, with no item errors or file failures), `4` user cancelled at the prompt.
An item error takes precedence over `requires-root`.

**Why:** scripts need to distinguish "nothing was wrong" from "you need root" and from "you
aborted". The set is small and stable, documented in the README, `--help`, and
`ExitCodes`. **Rejected:** a single exit code 1 for everything (scripts cannot react); a
different code per handler (too granular and not useful to callers).

## D-010 — `clean` preview and risky-item confirmation semantics

**Decision:** `clean` without `--yes` and without `--dry-run` prints a preview and exits 0
without writing history. `--dry-run` performs the full collection, reports
`would-delete`, writes no history and needs no `--yes`. For real deletions, risky items require
`--accept-risky` (non-interactive) or `yes` on a terminal; a non-terminal without the flag
exits 2 and a declined prompt exits 4. History is appended only after a real run completes.

**Why:** the user asked that `clean` without `--yes` just lists what would be cleaned and
exits. Keeping preview and dry-run non-destructive lets a cautious user inspect both the
selection and the exact file list. Failing fast with exit 2 in scripts avoids hanging on
stdin. **Rejected:** making `--dry-run` require `--yes` (unnecessary friction for a
non-destructive command); asking for confirmation even for safe-only items (the default
selection is already conservative; `--yes` is the confirmation).

## D-011 — JSON output contract

**Decision:** `--json` is available on `scan`, `clean`, `list-items`, `history`, `config`
and `version`. Keys are camelCase; item/file status strings are stable (`ok`,
`requires-root`, `error`; `deleted`, `would-delete`, `skipped`, `failed`). The clean result
includes every file with path, bytes, status and reason; scan totals sum per item.

**Why:** machine-readable output is needed for scripts and CI, and the shape should match
the history records so a single parser covers both. **Rejected:** PascalCase (un-idiomatic
JSON); a separate verbose schema (the current fields already carry the reasons).

## D-012 — Tests are hermetic; CI exercises distros; release is secret-free

**Decision:** unit and integration tests build temporary directory trees under the system
temp directory and point `HOME`/`XDG_*` at them; they never touch real `/etc`, `/var` or
user data. Operations are validated through `Program.Run` + a fake `CliHost`, the engine
through `FakeEnvironment`/`RecordingCommandRunner`. Platform-limited cases (symlinks, FIFOs)
are skipped when the host cannot create them. CI runs on `ubuntu-latest` and smoke-tests the
published binary in Ubuntu 22.04/24.04, Debian 12, Fedora and Arch containers. The main
release workflow builds Linux `linux-x64` and `linux-arm64` assets in the same GitHub Release
as the Windows builds and emits `winscrub-<version>-<rid>.tar.gz`, its `.sha256`, and a
combined `SHA256SUMS-linux.txt`. The manual `linux-release.yml` workflow attaches the same
assets to an existing release.

**Why:** the developer machine is Windows and the CI runner must not be trusted with real
system state; temp trees plus injected environment/clock make every failure reproducible.
Containers catch missing glibc/ICU assumptions and shell differences. Tag-driven releases
with the automatic token need no repository secrets. **Rejected:** running tests against
the real euid-0 system in CI (dangerous and flaky); publishing only x64 (arm64 users would
have to build).

## D-013 — `WINSCRUB_MANIFEST` does not relax safety

**Decision:** the manifest path override exists for tests and advanced users, but the
`PathGuard`/`PathTemplate` rules apply identically to it. When running as root, the override
is refused entirely, because root mode does not trust environment-provided paths.

**Why:** it makes custom-item testing possible without weakening the shipped safety model.
A manifest is data, not a permission grant; an environment variable is not trusted for
root's cleanup policy.

## D-014 — Versioning and changelog

**Decision:** the Linux CLI shares the WinScrub release version (starting with the 0.1.3
release) and is published in the same GitHub Release as Windows. `linux/Directory.Build.props`
holds the version; the main release workflow passes the requested version to the build, and
the manual attach workflow verifies that the tag `v<version>` matches it. There are no
`linux-v*` tags/releases. `linux/CHANGELOG.md` remains project-local (Keep a Changelog) and
the repository changelog also records the Linux changes.

**Why:** the user asked for Linux to be part of the 0.1.3 release and for future releases
to work the same way; a single version and release keeps artifact names, tags, and release
notes aligned. **Rejected:** a separate Linux SemVer line with `linux-v*` tags (the original
0.1.0 choice; superseded to keep releases unified).

## D-015 — Hard links are skipped

**Decision:** files with `LinkCount > 1` are not deleted and are reported as `skipped`
(`hard link`).

**Why:** a hard link may connect the file to a name outside the allowed root; deleting the
in-root name can affect disk usage or metadata that the user did not expect, and counting its
bytes can double-count. Skipping is the conservative option. **Rejected:** unlinking anyway
(safe for the other name's data, but surprising and inconsistent with the "don't touch
ambiguous shared state" stance).

## D-016 — No GUI, no Windows compatibility layer

**Decision:** the project is a Linux CLI only. There is no GUI, no Windows build target and
no attempt to emulate the Windows-only handlers.

**Why:** the user asked for a Linux CLI; porting WPF to Linux is not possible without a
rewrite, and Windows-only cleanup concepts do not exist here. The root README and the
Windows solution remain the place for Windows features.
