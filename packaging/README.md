# Distribution prep (2027-01-02)

## winget
Manifests in `winget/` target microsoft/winget-pkgs at
`manifests/o/OscarHRT/WinScrub/0.1.2/`. Submission is a PR to that repo from
Oscar's own GitHub account (the assistant's integration cannot write to
third-party repos). Easiest path on his PC:

    wingetcreate new https://github.com/oscarhrt/WinScrub/releases/download/v0.1.2/WinScrub-0.1.2-x64-setup.exe

or fork winget-pkgs, drop the three YAML files into the path above, and open a PR.
Validation runs automatically; unsigned installers are accepted but SmartScreen
warnings during validation can slow review. Each new release needs a manifest
update (version, URLs, SHA256) — `wingetcreate update OscarHRT.WinScrub` automates it.

## AlternativeTo
Copy in `alternativeto.md`; submit via Oscar's own account, moderator review applies.
