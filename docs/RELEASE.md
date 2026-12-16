# Publishing a new version (automatic updates)

Spantwerk checks `https://github.com/fjorde/Spantwerk/releases/latest` a few seconds after it starts
(only the installed program; can be switched off under Settings > Start-up). When the release there is
newer than its own version, it offers to update. Code: `src/VakwerkFBD.App/Updater.cs`.

## One-time setup

1. github.com, signed in as **fjorde** → **+** (top right) → **New repository**.
2. Repository name: **Spantwerk** (exactly this, it is built into the program as `fjorde/Spantwerk`).
3. Set it to **Public** (a private repository cannot be read without a login, so the update check fails).
4. Tick **Add a README file** → **Create repository**. No source code is needed.

## Every new version

1. Raise the version in `src/VakwerkFBD.App/AppInfo.cs` (`Versie`), `src/VakwerkFBD.App/VakwerkFBD.App.csproj`
   (`<Version>`) and `installer/README.txt`.
2. Build the setup:

   ```
   dotnet publish src\VakwerkFBD.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish\Spantwerk_X.Y.Z
   ```

   then copy `publish\Spantwerk_X.Y.Z\Spantwerk.exe` to `publish\Spantwerk_Setup_X.Y.Z.exe`.
3. On github.com/fjorde/Spantwerk → **Releases** (right side) → **Draft a new release**:
   - **Choose a tag** → type `vX.Y.Z` (for example `v4.2.1`) → **Create new tag**;
   - Release title: `Spantwerk X.Y.Z`;
   - in the text box: what is new (this text is shown in the update window);
   - drag `Spantwerk_Setup_X.Y.Z.exe` into **Attach binaries** and wait until the upload is done;
   - **Publish release** (not "pre-release", not draft).
4. Every installed Spantwerk 4.2.1 or newer shows "Update available" at its next start.

Or from this computer (GitHub CLI is installed and signed in as fjorde):

```
& "C:\Program Files\GitHub CLI\gh.exe" release create vX.Y.Z publish\Spantwerk_Setup_X.Y.Z.exe --repo fjorde/spantwerk --title "Spantwerk X.Y.Z" --notes-file notes.md --target main --latest
```

Release notes: a `## Nederlands` and a `## English` section with `- ` items; the update window (4.2.3 and newer) shows
the section in the interface language as a list.

## Rules the updater relies on

- The tag must contain the version number (`v4.2.1`); it is compared with the program's own version.
- The attached file must be named `Spantwerk_Setup_*.exe` and must be attached to this repository's release.
- GitHub's SHA-256 of the file is checked after the download; a broken or changed file is not installed.
- Version 4.2.0 and older have no updater: those users install 4.2.1 by hand once.
