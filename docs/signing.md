# Code signing

WinScrub releases are signed through the free code signing programme of the
[SignPath Foundation](https://signpath.org/terms.html). The certificate is issued to
SignPath Foundation, so Windows shows SignPath Foundation as the publisher. The first public
release (v0.1.0, 2027-01-01) is published unsigned, and the SignPath Foundation application
was submitted on 2027-01-01. Signing starts with a release after the application is
accepted.

The project home page section required by the Foundation is in the
[README](../README.md#code-signing-policy); the privacy policy is
[PRIVACY.md](PRIVACY.md).

## What gets signed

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
  their `OriginalFilename` (`WinScrub.exe` → `WinScrub.dll`, `cli.winscrub.exe` →
  `cli.winscrub.dll`), so `binaries.xml` overrides those two per file and leaves
  `${file.name}` on the DLLs, where the value matches the file name. `WinScrub*.dll` does
  not match `cli.winscrub.dll`, so that assembly is listed explicitly.
- Inno Setup pads the installer's `ProductName` and `CompanyName` fields to 60 characters
  with spaces, so `installer.xml` spells those padded values out. The version field is
  padded to 50 characters and is not constrained by a parameter; instead the workflow
  checks the installer's padded version equals the release version before submitting.

## Repository setup

Already in the repository:

- `.signpath/artifact-configurations/binaries.xml` and `installer.xml` — the source of truth
  for both configurations; paste them into the SignPath project when they change.
- `.github/actions/signpath-sign/action.yml` — composite action that uploads an unsigned
  artifact, submits the signing request, waits for manual approval, downloads the signed
  result, and verifies every expected file has a valid SignPath Foundation signature.
- The code signing policy section in `README.md` and the privacy policy `docs/PRIVACY.md`.
- Privacy policy display and the option to disable telemetry and the update check are
  installer and application requirements for M3/M4; the policy is linked from the README,
  and the installer must show it (SignPath terms, "Respect user privacy and security").

One-time steps in the SignPath web portal after the application is accepted:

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

M4 adds the release workflow. Each architecture job builds and tests from a tagged commit
on a GitHub-hosted runner, then calls the composite action twice:

```yaml
- uses: actions/checkout@v4
# ... build and test, publish to staging/portable ...

- name: Arrange the unsigned binaries artifact
  shell: pwsh
  run: |
    New-Item -ItemType Directory -Force staging/binaries | Out-Null
    Copy-Item staging/portable/WinScrub.exe, staging/portable/cli.winscrub.exe, staging/portable/WinScrub*.dll staging/binaries/

- uses: ./.github/actions/signpath-sign
  with:
    api-token: ${{ secrets.SIGNPATH_API_TOKEN }}
    organization-id: ${{ vars.SIGNPATH_ORGANIZATION_ID }}
    project-slug: ${{ vars.SIGNPATH_PROJECT_SLUG }}
    signing-policy-slug: ${{ vars.SIGNPATH_SIGNING_POLICY_SLUG }}
    artifact-configuration-slug: binaries
    version: ${{ steps.version.outputs.number }}
    artifact-name: binaries-${{ matrix.arch }}
    artifact-path: staging/binaries
    output-directory: staging/binaries-signed
    verify-patterns: |
      WinScrub.exe
      cli.winscrub.exe
      WinScrub*.dll

- name: Build installer from signed binaries
  shell: pwsh
  run: |
    # Compile installer/WinScrub.iss with the signed files in staging/binaries-signed,
    # AppVersion = the release version, AppPublisher = OscarHRT.
    # Then check the installer's ProductVersion (trimmed) equals the version.
    # Fail if the result does not match.

- uses: ./.github/actions/signpath-sign
  with:
    api-token: ${{ secrets.SIGNPATH_API_TOKEN }}
    organization-id: ${{ vars.SIGNPATH_ORGANIZATION_ID }}
    project-slug: ${{ vars.SIGNPATH_PROJECT_SLUG }}
    signing-policy-slug: ${{ vars.SIGNPATH_SIGNING_POLICY_SLUG }}
    artifact-configuration-slug: installer
    version: ${{ steps.version.outputs.number }}
    artifact-name: installer-${{ matrix.arch }}
    artifact-path: staging/installer
    output-directory: staging/installer-signed
    verify-patterns: |
      WinScrub-*-setup.exe
```

The `verify-patterns` globs are checked relative to `output-directory` after the action
downloads the signed artifact. Checksums (`SHA256SUMS`), the portable ZIP and the release
assets are produced only from verified signed bytes. The workflow is
[.github/workflows/release.yml](../.github/workflows/release.yml); it also copies
`cli.winscrub.dll` with the other binaries and verifies it after signing.

## First release and application

1. Done: the public repository exists and the first unsigned release, v0.1.0, was published
   on 2027-01-01.
2. Done 2027-01-01: the signpath.org/apply form was submitted with the repository URL,
   license (MIT), release and workflow links, roles and privacy policy. The form asks the
   maintainer for name, email and the consent fields; only the maintainer can complete it.
   The answers are collected in
   [signpath-application.md](signpath-application.md); the name and email are entered on
   the form and are not stored in the public repository.
3. After approval: complete the SignPath portal setup above, then add `SIGNPATH_*`
   settings to GitHub.
4. From the next release on, the release workflow signs the binaries and installer.

Until the application is approved, release notes must say the builds are unsigned.

## Team roles

The SignPath Foundation requires the roles to be named on the project home page and
multi-factor authentication on both GitHub and SignPath for every team member.

- Author, reviewer, approver: `oscarhrt` (solo maintainer).
- GitHub account and SignPath account must have MFA enabled.
- Each signing request is approved by `oscarhrt` in SignPath after checking the request's
  origin (this repository, the release workflow, a version tag) and the uploaded unsigned
  artifact.
