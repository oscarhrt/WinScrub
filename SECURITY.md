# Security Policy

## Supported versions

WinScrub is in early development; no release exists yet. Supported versions will be
listed here once releases begin.

## Reporting a vulnerability

Do not open a public issue for security problems. Report them privately through GitHub:
open the repository's Security tab and choose "Report a vulnerability" (GitHub private
vulnerability reporting).

Please include:

- the WinScrub version and Windows build,
- the affected cleanup item or command,
- steps to reproduce, and
- the impact you expect (for example data outside the allowed path being removed).

## What counts as a security issue

Because WinScrub permanently deletes files, any case where a cleanup item deletes or
touches data outside its declared scope counts as a security issue. Examples:

- deletion following a reparse point or junction outside the item root,
- a manifest path resolving to a location the user did not select,
- an item listed as safe that removes user data or changes system state.

## Handling

Reports are acknowledged as soon as possible and handled privately until a fix is
available. Fixes are released with a security note in GitHub Releases.
