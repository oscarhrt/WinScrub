# Code signing

WinScrub releases are not code-signed. The project applied to the free code signing
programme of the [SignPath Foundation](https://signpath.org/terms.html); the application
was submitted on 2027-01-01 and declined the same day. SignPath explained that the
Foundation programme is aimed at projects with an established level of public trust and
visibility (community adoption such as GitHub stars, forks and contributors, external
articles or references, institutional backing, and evidence of sustained activity), which
the project does not yet show. They encouraged reapplying once it has broader recognition,
or using a paid SignPath subscription in the meantime.

Releases remain unsigned until a later application is accepted or another signing route is
chosen. Windows SmartScreen may warn on first run; verify downloads against the published
SHA256 checksums. The SignPath artifact configurations, the signing composite action and
the release workflow hook are kept ready for a future reapplication or paid subscription,
but they stay inactive while the `SIGNPATH_*` GitHub settings are empty.

The project home page section with the team roles is in the
[README](../README.md#code-signing-policy); the privacy policy is
[PRIVACY.md](PRIVACY.md).

## What would be signed

| Artifact | Signing request | Configuration |
| --- | --- | --- |
| `WinScrub.exe`, `cli.winscrub.exe`, `WinScrub.dll`, `WinScrub.Core.dll`, `cli.winscrub.dll` | first, as one ZIP named `binaries-unsigned` | [binaries.xml](../.signpath/artifact-configurations/binaries.xml) (`binaries`) |
| `WinScrub-<version>-<arch>-setup.exe` | second, after the installer is built from the signed binaries | [installer.xml](../.signpath/artifact-configurations/installer.xml) (`installer`) |

Signing is two-stage because the installer embeds the application files. Inno Setup is
compiled from the signed binaries first, then the installer itself is signed. The portable
ZIPs carry the signed binaries; the ZIP archive is not signed, so `SHA256SUMS` is published
with the release.

Not signed: `.NET` runtime files, the .NET Framework 4.8 offline installer, third-party
libraries, and the uninstaller that Inno Setup generates on the target machine.

The configurations enforce the PE metadata the project files must set:

- Product name `WinScrub`, company name `OscarHRT`, and the release version for product and
  file version (the workflow passes `version` without the leading `v`).
- `original-filename`: the .NET apphost executables report the managed assembly name as
  their `OriginalFilename` (`WinScrub.exe` -> `WinScrub.dll`, `cli.winscrub.exe` ->
  `cli.winscrub.dll`), so `binaries.xml` overrides those two per file and leaves
  `${file.name}` on the DLLs, where the value matches the file name. `WinScrub*.dll` does
  not match `cli.winscrub.dll`, so that assembly is listed explicitly.
- Inno Setup pads the installer's `ProductName` and `CompanyName` fields to 60 characters
  with spaces, so `installer.xml` spells those padded values out. The version field is
  padded to 50 characters and is not constrained by a parameter; instead the workflow
  checks the installer's padded version equals the release version before submitting.

## Repository setup (prepared, inactive)

Already in the repository:

- `.signpath/artifact-configurations/binaries.xml` and `installer.xml` - the source of truth
  for both configurations; paste them into the SignPath project when they change.
- `.github/actions/signpath-sign/action.yml` - composite action that uploads an unsigned
  artifact, submits the signing request, waits for manual approval, downloads the signed
  result, and verifies every expected file has a valid SignPath Foundation signature.
- The code signing policy section in `README.md` and the privacy policy `docs/PRIVACY.md`.
- Privacy policy display and the option to disable telemetry and the update check are
  installer and application requirements for M3/M4; the policy is linked from the README,
  and the installer must show it (SignPath terms, "Respect user privacy and security").

One-time steps in the SignPath web portal, if a later application is accepted:

1. Link the GitHub.com trusted build system to the organization, with origin verification
   limited to this repository and the release workflow.
2. Create the project with slug `winscrub`.
3. Create the signing policy `release-signing` with manual approval required.
4. Create artifact configurations `binaries` and `installer` from the XML files above.
5. Create an API token for a CI user allowed to submit to `release-signing`.

GitHub repository settings:

| Name | Kind | Value |
| --- | --- | --- |
| `SIGNPATH_API_TOKEN` | secret | the SignPath API token |
| `SIGNPATH_ORGANIZATION_ID` | variable | the organization GUID from SignPath |
| `SIGNPATH_PROJECT_SLUG` | variable | `winscrub` |
| `SIGNPATH_SIGNING_POLICY_SLUG` | variable | `release-signing` |

Every release needs a person to approve each signing request in SignPath (one for the
binaries, one for the installer). The workflow waits up to an hour per request, so an
approver must be available when a release is built.

## Release workflow wiring

The release workflow builds and tests each architecture from a tagged commit on a
GitHub-hosted runner, then calls the composite action twice when the `SIGNPATH_*` settings
are configured. The signing steps are conditional on
`vars.SIGNPATH_ORGANIZATION_ID != ''`; while it is empty (the current state), release
workflows build and publish unsigned artifacts. See
[.github/workflows/release.yml](../.github/workflows/release.yml).

The `verify-patterns` globs are checked relative to `output-directory` after the action
downloads the signed artifact. Checksums (`SHA256SUMS`), the portable ZIP and the release
assets are produced only from verified signed bytes once signing is enabled.

## Application history

1. Done: the public repository exists and the first unsigned release, v0.1.0, was published
   on 2027-01-01.
2. Done 2027-01-01: the signpath.org/apply form was submitted with the repository URL,
   license (MIT), release and workflow links, roles and privacy policy. The answers are
   recorded in [signpath-application.md](signpath-application.md); the name and email are
   not stored in the public repository.
3. Declined 2027-01-01: SignPath Foundation rejected the application because the project
   does not yet show enough public visibility and adoption signals for a Foundation
   certificate. The team invited a reapplication once the project has broader recognition,
   or a paid SignPath subscription.
4. Pending: SignPath portal setup, GitHub `SIGNPATH_*` settings and a signing dry run.
   All releases stay unsigned, and release notes must say so, until signing is available.

## Team roles

The SignPath Foundation requires the roles to be named on the project home page and
multi-factor authentication on both GitHub and SignPath for every team member.

- Author, reviewer, approver: `oscarhrt` (solo maintainer).
- GitHub account and SignPath account must have MFA enabled.
- Each signing request is approved by `oscarhrt` in SignPath after checking the request's
  origin (this repository, the release workflow, a version tag) and the uploaded unsigned
  artifact.