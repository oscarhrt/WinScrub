# WinScrub Privacy Policy

Status: planning policy for the WinScrub application and its installer. It applies to all
WinScrub releases and is shown from the project home page and linked from the installer.

WinScrub is a local Windows disk cleanup utility. It does not require an account and does
not sell or share data. This policy describes every network request the application can
make and every file it stores.

## Data kept on your computer

WinScrub stores its own files locally:

- Settings in `WinScrub.config.json`.
- Cleanup history in an append-only JSONL file, including the full path of every file
  handled, so the History page can show, search and export past runs.
- Diagnostic logs.

Installed copies keep these under `%APPDATA%\WinScrub\`. Portable copies keep them beside
the executable. Nothing in these files leaves your computer, except through the optional
telemetry described below when you enable it.

## Update check

WinScrub checks for a new version against the GitHub Releases API of the public repository
`oscarhrt/WinScrub`. This request is made at startup at most once every 24 hours, and when
you ask for it (the "Check now" action or the `update` command).

The request sends no account information and no file or system contents. Like any HTTPS
request it includes the source IP address, which GitHub processes under the
[GitHub Privacy Statement](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement).
You can turn the update check off in settings; when it is off, WinScrub makes no update
request.

## Optional telemetry

Telemetry is off by default and is asked for once on first start. Nothing is sent unless
you enable telemetry and an upload endpoint is configured in settings.

When enabled, it sends only anonymous feature counts: which cleanup item ids were scanned
or cleaned, the mode used, the application version, and the UI language. It sends no file
paths, no user names, no machine identifiers and no file contents. An empty endpoint means
no upload. You can turn telemetry off at any time in settings.

## Other network activity

WinScrub makes no other network requests. It does not upload cleaned files, file names or
system information. The only third-party services are GitHub (update check) and the
telemetry endpoint you configure.

## Your choices

- Turn the update check off in settings.
- Leave telemetry off, or turn it off at any time.
- Delete `%APPDATA%\WinScrub\` or the portable data files to remove local settings, history
  and logs.
- Uninstall WinScrub from the Windows installed-programs list; the uninstaller removes the
  installed files.

## Changes

Material changes to this policy will be noted in the release notes and in this file.

## Contact

Report a privacy question through the repository's issue tracker or private vulnerability
reporting as described in [SECURITY.md](../SECURITY.md).
