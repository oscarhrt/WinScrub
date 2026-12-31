# Contributing to WinScrub

Thanks for your interest in WinScrub. This page explains how to propose changes, report
problems, and build the project.

## Ways to contribute

- Report a bug or propose a feature with the issue templates.
- Improve the documentation or translations.
- Submit a pull request with a fix or a new cleanup item.

## Development workflow

1. Fork the repository (or use a branch if you have write access).
2. Create a focused change: one topic per pull request.
3. Build and run the tests locally:
   ```text
   dotnet build WinScrub.sln
   dotnet test WinScrub.sln
   ```
4. Describe what changed and how it was verified in the pull request.

Direct pushes to `main` are used by the maintainer during early development; outside
contributions go through pull requests.

## Code style

- C# code is written in English: identifiers, comments, log messages, and documentation.
- No emoji in repository text, UI strings, or documentation.
- Use four spaces for indentation.
- Keep cleanup definitions in the JSON manifest where the existing handler kinds cover
  the item; code changes are only needed for new handler kinds.
- File paths in the manifest use environment placeholders (`%WINDIR%`, `%LOCALAPPDATA%`,
  ...) rather than hard-coded locations.

## Adding a cleanup item

1. Add an entry to the cleanup item manifest: id, title and description resource keys,
   risk, default selection, handler, parameters. Use `docs/cleanup-items.md` as the
   reference for the list and risk levels.
2. Add the English title and description to the resource files and mark the other
   languages for translation.
3. Make sure the item's paths are narrowly scoped and its exclusions protect user data.
4. Add tests that cover the scan and clean behavior for the new item.

## Commit messages

Use short imperative subject lines. Reference the decision or issue when relevant, for
example "Add nuget-cache cleanup item (D-023)".

## Testing

- Unit tests run on both target frameworks: .NET Framework 4.8 and .NET 10.
- Path safety, manifest validation, deduplication, and history serialization must have
  tests.
- Behaviour that depends on Windows APIs is isolated behind interfaces and tested with
  fakes.

## Reporting security issues

Do not open public issues for security problems. See [SECURITY.md](SECURITY.md).
