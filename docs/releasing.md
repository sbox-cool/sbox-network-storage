# Releasing the library

Maintainer notes. Users do not need this page.

## Versions

- `NetworkStorage.LibraryVersion` (`Code/Core/NetworkStorageClient.cs`) is the library SemVer and the only
  version number. `PackageVersion` reports the same value and Python reads that constant.
- `NetworkStorage.MinServerVersion` (`0.4.0`) is the self-hosted baseline. It is metadata, not a
  runtime rejection or a certification claim.

GitHub Releases are the only channel. s&box 26.12 removed library packages, so the library ships as a zip of
source that goes into a project's `Code/NetworkStorage` and `Editor/NetworkStorage`. The `r<revision>` tags and
releases are the sbox.game packages published before that; the last one is `r429205` (1.2.1).

## Release sequence

1. Bump `LibraryVersion` in `Code/Core/NetworkStorageClient.cs`.
2. Release only a `main` commit whose **Compat gate** is green: the public API check, and this
   library running inside s&box against the latest server release, the oldest supported one
   (`MinServerVersion`) and server `main` ([compat gate](compat-gate.md)). If `main` moved since the
   last run, run the gate on that commit by hand (Actions > Compat gate > Run workflow).
3. Record one native run of the exact version before releasing: a Windows PC with the Steam build
   of s&box runs `tools/sbox-cli-e2e` against it and records a `pass` row in the server's
   [`compat/library-matrix.json`](https://github.com/sbox-cool/sbox-network-storage-server/blob/main/compat/library-matrix.json)
   (see the server's `docs/editor-test-plan.md` and [compatibility certification](compatibility-certification.md)).
4. Push the tag `vX.Y.Z` on the tested commit. `.github/workflows/release.yml` builds
   `network-storage-X.Y.Z.zip` with `tools/package.py`, refuses a tag that does not match `LibraryVersion`, and
   publishes it as the latest release. **Check for Updates** in the editor offers it from then on.
5. Add the tested server, engine and provider pairings with evidence links to the release notes.

The updater reads the latest release's `SHA256SUMS` and installs the `network-storage-X.Y.Z.zip` it lists only
when the bytes match. Renaming either asset or the zip's folders breaks updates from every released version.

For rollback, replace both library folders with an earlier release, then republish the game.
