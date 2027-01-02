# AlternativeTo submission copy for WinScrub

Submit at: https://alternativeto.net/manage/add-app/ (account required; new apps are
reviewed by moderators before appearing)

- Name: WinScrub
- Website: https://winscrub.pages.dev
- License: Open Source (MIT)
- Platforms: Windows, Linux
- Categories: System & Hardware / Disk Cleanup (pick closest available)
- Tags: disk-cleanup, system-cleaner, temp-files, privacy, open-source, ccleaner-alternative

## Short description (tagline)
Safe, transparent disk cleanup for Windows and Linux — risk tiers, restore point first, no scareware.

## Long description
WinScrub is a free, open-source disk cleanup utility for Windows (7 SP1 through
11) and Linux. It scans the drives you select and shows 45 cleanup categories, each
with its reclaimable size and a risk tier: Safe (rebuilt automatically), Caution
(worth a second look), and Advanced (big wins, real trade-offs, e.g. Windows.old
or hiberfil.sys). Only Safe items are ticked by default; Caution and Advanced items
need explicit selection and a second confirmation that spells out the impact.

On Windows, WinScrub attempts a system restore point before cleaning. Locked files are
skipped and reported, never forced or scheduled for reboot deletion. Every delete
is path-checked to stay inside the category's allowed root. A detailed history
shows the full path of every file handled.

WinScrub ships both a GUI and a full CLI (scan, clean with dry-run by default,
list-items, history, config, update) sharing one cleanup engine. The Windows build
supports 11 UI languages and x64, x86 and ARM64, with installer and portable builds;
the Linux version brings the same workflow and risk-tier model to Linux cleanup
targets such as package manager caches, journal logs, thumbnail caches and trash. No ads, no
account, no paid tier; optional anonymous telemetry is off by default.

Note: current builds are not code-signed yet, so Windows SmartScreen may warn on
first run. SHA256 checksums and a CycloneDX SBOM are published with every release.

## Suggested alternatives to link from (add WinScrub as alternative to)
CCleaner, BleachBit, WizTree (adjacent), Windows Disk Cleanup / Storage Sense,
Wise Disk Cleaner, PrivaZer

## Assets
- Icon/logo: repo icon if available, otherwise the site "W" mark
- Screenshots: https://winscrub.pages.dev/screenshots/cleaner-categories.jpg
               https://winscrub.pages.dev/screenshots/cleaning-progress.jpg
               https://winscrub.pages.dev/screenshots/cleaner-start.jpg
