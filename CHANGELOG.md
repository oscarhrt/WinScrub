# Changelog

All notable changes to WinScrub are documented in this file.

The format follows Keep a Changelog; version numbers follow Semantic Versioning.

## [Unreleased]

### Added

- Solution skeleton: `WinScrub.sln` with WinScrub.Core (netstandard2.0), WinScrub.Cli
  (net48; net10.0), WinScrub.Gui (WPF, net48; net10.0-windows), and WinScrub.Tests
  (MSTest, net48; net10.0), plus a GitHub Actions CI workflow.
- Planning documents: architecture, decisions, roadmap, and the cleanup item draft.
- Repository documentation: README, contributing guide, security policy, code of conduct,
  and MIT license.
- Code signing preparation: SignPath Foundation policy and privacy policy, artifact
  configurations, the signing composite action, `docs/signing.md`, and the SignPath
  application draft `docs/signpath-application.md`.
- Funding entries: GitHub Sponsors and Buy Me a Coffee links in `README.md`,
  `.github/FUNDING.yml`, and the setup checklist in `docs/funding.md`.
- Cleanup item manifest: schema version 1 with all 38 items
  (`src/WinScrub.Core/Manifest/cleanup-items.json`), strict loader and validation
  (`ManifestModel`, `ManifestLoader`, `PathTemplate`), English item resources
  (`Resources/Strings.resx` and `Strings.cs`), the resource generator script
  `tools/generate-item-resources.ps1`, and manifest schema/validation unit tests.

Nothing has been released yet. The first 0.x release will cover the safe cleanup items;
1.0 completes the full feature set described in the roadmap.
