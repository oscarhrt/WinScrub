# Cleanup items

The built-in items live in
`src/WinScrub.Linux.Core/Manifest/cleanup-items.json` (embedded in the binary). Item titles
and descriptions come from `src/WinScrub.Linux.Core/Resources/Strings.resx`
(`Item.<id>.Title` / `Item.<id>.Description`). `winscrub list-items` shows the same data at
runtime.

## Risk levels

| Level | Selected by default | Extra confirmation | Meaning |
| --- | --- | --- | --- |
| `safe` | If `defaultSelected: true` | No | Regenerable cache data; no user documents or settings. |
| `caution` | Never | Yes | Discards data that may be wanted (trash, user logs, package downloads); review before selecting. |
| `advanced` | Never | Yes | System-level data or build caches where loss can remove audit history or force long rebuilds; system items also require root. |

"Extra confirmation" means `--accept-risky` or typing `yes` at the terminal prompt. Only
`safe` items may have `defaultSelected: true`; the manifest loader rejects anything else.

Selection flags:

- Default (no flag): items with `defaultSelected: true` (currently the three safe items).
- `--safe`: every item with `risk: safe`.
- `--all`: every item (includes caution and advanced; requires `--accept-risky` or the
  prompt for a real clean).
- `--items a,b`: only the named items. Unknown ids are an error (exit 2).

## Items

### `user-cache` — safe, default, no root

- Path: `$XDG_CACHE_HOME` (default `~/.cache`), all contents recursively.
- Excludes direct children: `winscrub`, `winscrub-*`, `thumbnails`, `google-chrome`,
  `chromium`, `mozilla`, `BraveSoftware`, `microsoft-edge`, `vivaldi`, `opera`, `pip`,
  `node-gyp`, `yarn`, `pnpm`.
- Why safe: application caches are rebuilt on demand. The exclusions keep WinScrub's own
  state out of the clean and avoid double-counting paths owned by `user-thumbnails`,
  `browser-cache` and `developer-caches`.

### `user-thumbnails` — safe, default, no root

- Path: `$XDG_CACHE_HOME/thumbnails` (default `~/.cache/thumbnails`), removed entirely when
  it becomes empty (`deleteRoot: true`).
- Why safe: the file manager regenerates thumbnails.

### `browser-cache` — safe, default, no root

- Paths: per-profile cache directories under `$XDG_CACHE_HOME`:
  - `google-chrome/*/Cache`, `google-chrome/*/Code Cache`
  - `chromium/*/Cache`, `chromium/*/Code Cache`
  - `mozilla/firefox/*/cache2`
  - `BraveSoftware/Brave-Browser/*/Cache`
  - `microsoft-edge/*/Cache`
  - `vivaldi/*/Cache`
  - `opera/*/Cache`
- Why safe: browser caches are rebuilt automatically. Profiles, cookies, history and
  bookmarks are stored elsewhere and are never touched.

### `trash` — caution, no root

- Path: `$XDG_DATA_HOME/Trash` (default `~/.local/share/Trash`), handler `trash`.
- What it does: deletes the files under `Trash/files/` and orphaned `Trash/info/*.trashinfo`
  entries whose trashed file no longer exists.
- Why caution: it permanently discards files the user moved to the desktop trash. Unlike
  emptying the trash from a file manager, there is no confirmation inside WinScrub beyond the
  caution-level confirmation, and files cannot be recovered.

### `user-logs` — caution, no root

- Path: `$XDG_STATE_HOME` (default `~/.local/state`), files matching `**/*.log` and
  `**/*.log.*` (rotated logs; broad `*.old`/`*.gz` globs are intentionally not used),
  modified more than 30 days ago (`minAgeDays: 30`); excludes the direct child `winscrub`
  (WinScrub's own logs and state).
- Why caution: old logs can be useful for troubleshooting and are not regenerated after
  deletion.

### `system-logs` — advanced, requires root

- Path: `/var/log`, the same patterns and 30-day age threshold as `user-logs`, excludes the
  direct child `winscrub`.
- Why advanced + root: clearing system logs can remove audit and incident history and
  affects the whole machine. Without root it is reported as `requires-root` and skipped.

### `journal-vacuum` — advanced, requires root

- Handler `journal`, parameters `action: vacuumTime`, `value: 30d`.
- What it does: runs a fixed-path `journalctl --vacuum-time=30d` (no shell, no `PATH`
  lookup; executable must be root-owned and not group/world-writable when running as root)
  to drop journal entries older than 30 days. When `journalctl` is absent or fails, the item
  reports an error and the run exits nonzero.
- Why advanced + root: journal entries are often needed for debugging and auditing; the
  vacuum is system-wide. `scan` cannot measure it; a dry run reports the command instead of
  running it.

### `package-cache` — caution, requires root

- Handler `packageManager`, parameters list the managers to use when installed (`apt-get`,
  `dnf`, `pacman`).
- What it does: runs the package manager's own cache command — `apt-get clean`, `dnf clean
  packages`, or `pacman -Sc --noconfirm` — using a fixed system path (never `PATH`). It skips
  an item while a package-manager process is running (`/proc/*/comm`), and in root mode the
  executable must be root-owned and not group/world-writable.
- Why caution + root: downloaded packages can be re-downloaded, but without network access
  or an available repository the versions may not come back; the caches are system-wide.
  Package metadata and installed packages are never touched. `--path` does not apply.
- `--dry-run` reports the command without running it.

### `developer-caches` — advanced, no root

- Paths (each removed when it becomes empty, `deleteRoot: true`):
  - `$XDG_CACHE_HOME/pip`, `$XDG_CACHE_HOME/node-gyp`, `$XDG_CACHE_HOME/yarn`,
    `$XDG_CACHE_HOME/pnpm`
  - `$XDG_DATA_HOME/pnpm/store`
  - `$HOME/.npm/_cacache`, `$HOME/.npm/_npx`, `$HOME/.npm/_logs`
  - `$HOME/.cargo/registry/cache`
  - `$HOME/.gradle/caches`, `$HOME/.gradle/daemon`
  - `$HOME/go/pkg/mod/cache/download`
  - `$HOME/.nuget/packages`
- Why advanced: these are re-downloadable, but deleting them can force long downloads or
  break offline builds. Project sources, lock files and installed toolchains are never
  touched. The Maven local repository (`$HOME/.m2/repository`) is no longer included because
  it holds artifacts that may not be re-downloadable. Hard-linked files (for example pnpm
  content-addressed files shared with `node_modules`) are skipped, so cleanup of a pnpm
  store may be partial.

## Root-only items

`system-logs`, `journal-vacuum` and `package-cache` set `requiresAdmin: true`. WinScrub never
calls `sudo`; when the process is not root these items are reported with status
`requires-root` (and `clean` exits 3 if that was the only problem). If you want them cleaned,
run the command as root yourself, for example:

```bash
sudo winscrub clean --yes --items package-cache --accept-risky
```

Review the `--dry-run` output first — running as root with `--items` limits the scope, but
the deletions are permanent. (`--path` does not apply to `package-cache` or
`journal-vacuum`.) In root mode, WinScrub ignores `HOME`/`XDG_*`/`WINSCRUB_*_DIR` for its own
storage and rejects `WINSCRUB_MANIFEST`; cleanup roots must be root-owned and not
group/world-writable.

## Adding or changing items

1. Edit `linux/src/WinScrub.Linux.Core/Manifest/cleanup-items.json`. Follow the schema in
   [architecture.md](architecture.md#manifest-schema-schemaversion-1): unique `id`, `risk`,
   `defaultSelected` only for `safe`, a valid `handler`, and validated `path` templates.
2. Add `Item.<id>.Title` and `Item.<id>.Description` to `Strings.resx`.
3. Keep path safety in mind: never use `/` or `$HOME` as a root, avoid overlapping items
   unless intentional, exclude WinScrub's own directories, and use `minAgeDays` for data that
   should not be deleted immediately.
4. Run `dotnet test linux/WinScrub.Linux.slnx`. The manifest tests enforce that every item
   has resources, that only safe items are default-selected, that templates are valid and
   never `/` or `$HOME`, and that root-only items are marked `requiresAdmin`.
