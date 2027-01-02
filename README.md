# WinScrub

<p align="center">
<a href="LICENSE"><img alt="License: MIT" src="https://img.shields.io/badge/License-MIT-blue.svg"></a>
<a href="https://github.com/oscarhrt/WinScrub/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/oscarhrt/WinScrub?color=brightgreen"></a>
<a href="https://github.com/oscarhrt/WinScrub/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/oscarhrt/WinScrub/total?color=blue"></a>
<a href="https://github.com/oscarhrt/WinScrub/stargazers"><img alt="Stars" src="https://img.shields.io/github/stars/oscarhrt/WinScrub?style=flat&color=yellow"></a>
<a href="#support"><img alt="Sponsor" src="https://img.shields.io/badge/%E2%9D%A4-Sponsor-ff69b4.svg"></a>
</p>

<p align="center">
<a href="#platform-support"><img alt="Windows 7 SP1" src="https://img.shields.io/badge/Windows-7_SP1-0078D6?logo=windows&logoColor=white"></a>
<a href="#platform-support"><img alt="Windows 8.1" src="https://img.shields.io/badge/Windows-8.1-0078D6?logo=windows&logoColor=white"></a>
<a href="#platform-support"><img alt="Windows 10" src="https://img.shields.io/badge/Windows-10-0078D6?logo=windows&logoColor=white"></a>
<a href="#platform-support"><img alt="Windows 11" src="https://img.shields.io/badge/Windows-11-0078D6?logo=windows&logoColor=white"></a>
</p>

<p align="center">
<a href="linux/README.md"><img alt="Ubuntu 22.04" src="https://img.shields.io/badge/Ubuntu-22.04-E95420?logo=ubuntu&logoColor=white"></a>
<a href="linux/README.md"><img alt="Ubuntu 24.04" src="https://img.shields.io/badge/Ubuntu-24.04-E95420?logo=ubuntu&logoColor=white"></a>
<a href="linux/README.md"><img alt="Debian 12" src="https://img.shields.io/badge/Debian-12-A81D33?logo=debian&logoColor=white"></a>
<a href="linux/README.md"><img alt="Fedora" src="https://img.shields.io/badge/Fedora-tested-51A2DA?logo=fedora&logoColor=white"></a>
<a href="linux/README.md"><img alt="Arch Linux" src="https://img.shields.io/badge/Arch_Linux-tested-1793D1?logo=archlinux&logoColor=white"></a>
</p>

WinScrub is a disk cleanup utility for Windows and Linux, reclaiming space from caches,
temporary files, logs, dumps, and other obsolete data. It scans the drives you select, shows every
cleanup category with its reclaimable size and risk level, and removes only the categories
you choose. No scareware, no "1,248 problems found", no upsells — every category shows
what it is, how much space it holds, and how risky it is before you delete anything.

Website: https://winscrub.pages.dev

On Windows, WinScrub has two front ends that share a single cleanup engine: a WPF desktop
application and a command-line tool. A Linux CLI is available with the same
scan, review, and clean workflow.

## Screenshots

<p align="center">
  <img src="https://winscrub.pages.dev/screenshots/cleaner-categories.jpg" alt="WinScrub cleanup categories with Safe and Caution risk badges" width="820">
</p>
<p align="center">
  <img src="https://winscrub.pages.dev/screenshots/cleaning-progress.jpg" alt="WinScrub cleaning in progress with per-category sizes" width="820">
</p>

## Status

WinScrub [v0.1.3](https://github.com/oscarhrt/WinScrub/releases/tag/v0.1.3) is the latest
release. See the [latest release](https://github.com/oscarhrt/WinScrub/releases/latest) for
downloads and the [roadmap](docs/roadmap.md) for what comes next. Safe cleanup items ship as
0.x releases and the full feature set as 1.0.

The current builds are unsigned, so Windows SmartScreen may warn on first run. Code
signing is planned; until it is in place, verify downloads against the published SHA256
checksums.

## Features

- Broad coverage: temporary files, caches, logs, crash dumps, update leftovers, and more.
  See the [cleanup items draft](docs/cleanup-items.md).
- Safety first: three risk tiers (safe, caution, advanced), only safe items selected by
  default, and a secondary confirmation for risky items.
- A system restore point is attempted before every cleanup.
- Scan, review, select, clean workflow, plus a one-click mode.
- Detailed results after cleaning, file logs, and a history page showing the full path of
  every cleaned file.
- Custom cleanup folders maintained in settings.
- 11 UI languages: English, Simplified Chinese, Traditional Chinese, Japanese, Korean,
  German, French, Spanish, Russian, Italian, Brazilian Portuguese.
- GUI and CLI with the same commands: scan, clean, list-items, history, config, update,
  version, and help.
- Update check against GitHub Releases.
- Optional anonymous telemetry, off by default.
- A Linux CLI is in active development, adapted to Linux cleanup targets.

## Platform support

| Platform | GUI | CLI |
| --- | --- | --- |
| Windows 7 SP1 | Supported | Supported |
| Windows 8.1 | Supported | Supported |
| Windows 10 | Supported | Supported |
| Windows 11 | Supported | Supported |
| Linux | — | Supported (CLI) |

All four Windows rows were verified in VMs (x64) with install → clean → uninstall.
Linux builds are glibc-based (x64 and ARM64; musl/Alpine is not a release target) and are
smoke-tested in CI on the distributions shown in the badges at the top of this README.


Windows architectures: x64, x86, and ARM64.

WinScrub for Windows is built for two runtimes from one code base: .NET Framework 4.8 (which covers
Windows 7 SP1 and Windows 8.1) and .NET 10 for the newer systems. The installer bundles the
.NET Framework 4.8 offline installer when it is missing; the .NET 10 builds are
self-contained.

## Roadmap

Windows remains the primary platform through the 1.0 release. The **Linux CLI** (`linux-v0.1.0`) has been released as tar.gz builds for x64 and ARM64. It reuses the
same scan → review → clean workflow and risk-tier model, adapted to Linux cleanup targets
(package manager caches, journal logs, thumbnail caches, trash, and similar).
See the [Linux CLI README](linux/README.md) and the [roadmap](docs/roadmap.md) for the current plan.

## Installation

Download the installer or portable ZIP for your architecture from the
[latest release](https://github.com/oscarhrt/WinScrub/releases/latest), or pull the latest
installer from PowerShell and run it:

```powershell
$arch = switch ($env:PROCESSOR_ARCHITECTURE) { 'ARM64' { 'arm64' } 'x86' { 'x86' } default { 'x64' } }
$release = Invoke-RestMethod 'https://api.github.com/repos/oscarhrt/WinScrub/releases/latest'
$asset = $release.assets | Where-Object { $_.name -like "*-$arch-setup.exe" } | Select-Object -First 1
Invoke-WebRequest $asset.browser_download_url -OutFile $asset.name
Start-Process ".\$($asset.name)"
```

- Inno Setup installer per architecture (`WinScrub-<version>-<arch>-setup.exe`).
- Portable ZIP per architecture (`WinScrub-<version>-<arch>-portable.zip`). Extract and run;
  settings and data stay beside the executable.
- Installed copies keep settings, history, and logs in `%APPDATA%\WinScrub\`.

SHA256 checksums are published alongside each release in `SHA256SUMS-<arch>.txt`, and a
CycloneDX SBOM is attached as `WinScrub-<version>-sbom.json`.

A Linux CLI is in active development and has no downloadable release yet; see the
[Linux CLI README](linux/README.md) and the [roadmap](docs/roadmap.md).

## Usage

### Windows GUI

1. Start WinScrub. The GUI always runs elevated and shows a UAC prompt at startup.
2. Choose the drives to scan. Disk capacity and free space are shown for the selection.
3. Click Scan. Each category shows its name, description, reclaimable size, and risk badge.
   Safe items are selected by default; "Select safe items" resets the selection.
4. Review the total size, then click Clean. A confirmation dialog appears, and caution or
   advanced items get a secondary confirmation that explains their impact.
5. WinScrub attempts a restore point, cleans the selected items, and reports a detailed
   summary: bytes freed, per-item breakdown, and skipped or failed files with reasons.
6. The History page lists past runs. A run can be opened to browse or export the full path
   of each handled file.

A one-click mode switch runs a scan of the safe items and cleans them after a single
confirmation.

### Windows CLI

```text
winscrub scan --drive C
winscrub list-items
winscrub clean --items windows-temp --drive C --yes
winscrub history --limit 20
winscrub config list
winscrub update
```

`clean` only runs after `--yes`; without `--yes` it prints what would be cleaned and
exits. Every command supports `--help`. The command reference lives in
[docs/architecture.md](docs/architecture.md).

### Linux CLI (in active development)

The Linux CLI follows the same scan → review → clean workflow and risk-tier model, with Linux
cleanup targets (package manager caches, journal logs, thumbnail caches, trash, and
similar). It has no downloadable release yet; see the [Linux CLI README](linux/README.md) the [roadmap](docs/roadmap.md).

## Safety

- Risk tiers: safe (checked by default), caution (manual selection with warnings), and
  advanced (high risk, secondary confirmation with explicit impact text).
- A restore point is attempted before every cleanup. If creation fails, the GUI asks the
  user whether to continue.
- Deletion is permanent. There is no undo and no quarantine folder.
- Locked or in-use files are skipped and reported. Files that require a reboot are
  reported, not scheduled for deletion.
- A failed file never aborts the run; the run continues and the summary aggregates the
  succeeded, skipped, and failed counts.
- Path checks ensure deletions stay inside each item's allowed root and never follow
  reparse points outside it.
- Only the drives the user selects are scanned and cleaned. User-profile items cover the
  current user only.

## Repository layout

```text
WinScrub.sln
src/
  WinScrub.Core/     cleanup engine and shared services  (netstandard2.0)
  WinScrub.Cli/      command-line front end              (net48; net10.0)
  WinScrub.Gui/      WPF front end                       (net48; net10.0-windows)
tests/
  WinScrub.Tests/    unit and integration tests          (net48; net10.0)
installer/           Inno Setup script
assets/              application icon and branding
docs/                design documents
linux/              Linux CLI project (own solution, src, tests and docs)
```

The cleanup engine, CLI, WPF GUI, tests, installer script, and CI/release workflows are all
in place, and the Linux CLI lives under `linux/`; see the [roadmap](docs/roadmap.md) for status.

## Documentation

- [Architecture](docs/architecture.md)
- [Linux CLI](linux/README.md)
- [Decisions](docs/decisions.md)
- [Roadmap](docs/roadmap.md)
- [Cleanup items draft](docs/cleanup-items.md)
- [Code signing](docs/signing.md)
- [Linux support review](docs/linux-support.txt)
- [Funding](docs/funding.md)
- [Privacy policy](docs/PRIVACY.md)

## Building from source

Building needs a Windows machine with a .NET SDK (10 or later), the .NET Framework 4.8
Developer Pack, and, for the installer, Inno Setup 6. The commands are:

```text
dotnet build WinScrub.sln
dotnet test WinScrub.sln
```

## Code signing policy

WinScrub releases are not code-signed yet. Until signing is in place, Windows
SmartScreen may show a warning when you first run the installer or executables; verify
downloads against the SHA256 checksums published with each release. The SignPath Foundation application submitted on 2027-01-01 was declined on the same day because the project does not yet have enough public visibility; releases stay unsigned until a later application is accepted or another signing route is chosen.

The artifacts intended to be signed are the GUI executable (`WinScrub.exe`), the CLI
executable (`cli.winscrub.exe`), and the per-architecture Inno Setup installers. Every
release is built from this repository's source code in GitHub Actions on GitHub-hosted
runners.

- Committers and reviewers: [oscarhrt](https://github.com/oscarhrt)
- Approvers: [oscarhrt](https://github.com/oscarhrt)

See [docs/PRIVACY.md](docs/PRIVACY.md) for the privacy policy.

## Privacy

WinScrub keeps its settings, history and logs on your computer. The update check contacts
the GitHub Releases API, and optional anonymous telemetry is off by default and only sends
data when you enable it and configure an endpoint. The full statement is in
[docs/PRIVACY.md](docs/PRIVACY.md); the installer links to it.

## Contributing

Contributions are welcome. Please read
[CONTRIBUTING.md](CONTRIBUTING.md), [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md), and
[SECURITY.md](SECURITY.md) first. Use the issue templates to report bugs or propose
features.

## Support

WinScrub is free software under the MIT License, and it stays free for everyone. If it
saved you some disk space (or some time) and you'd like to support its development, you
can chip in here:

<div align="center">

[![Support WinScrub on afdian](https://img.shields.io/badge/%E2%9D%A4%20afdian-Support%20WinScrub-946ce6?style=for-the-badge)](https://ifdian.net/a/oscarhrt)

**[ifdian.net/a/oscarhrt](https://ifdian.net/a/oscarhrt)** · one-time or monthly, in CNY

</div>

No pressure at all — starring the repo, reporting bugs, and telling a friend help just
as much. Support is a voluntary donation: it does not change the MIT license and does
not buy any paid-only feature, priority support, or a promised feature or timeline.
Sponsors are not listed or thanked unless they opt in. Setup notes and the maintainer
checklist are in [docs/funding.md](docs/funding.md).

## License

WinScrub is released under the [MIT License](LICENSE).
