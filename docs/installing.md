# Installing Atomik Social Flow

Atomik Social Flow ships as a Windows installer, `AtomikSocialFlow-<version>-win-x64-Setup.exe`,
plus a portable zip of the same files for people who prefer no installer. Both are attached to
each GitHub release, alongside a `SHA256SUMS.txt` to verify the download.

## Requirements

- Windows 10 version 1809 (build 17763) or later, or Windows 11, **64-bit (x64)**. ARM64 Windows
  is not supported yet.
- No .NET, no Windows App SDK, no Visual C++ runtime to install first: the app is self-contained
  and carries everything it needs (which is why the download is large).
- **Android SDK Platform Tools (`adb.exe`)**, installed separately: the installer deliberately does
  not download or install Android tooling. See [`adb-setup.md`](adb-setup.md) for the three-step
  install and how the app finds `adb`.
- A phone with USB debugging enabled: [`android-setup.md`](android-setup.md).

## Install

1. Download `AtomikSocialFlow-<version>-win-x64-Setup.exe` from the release page and, if you want
   to verify it, compare its SHA-256 with the line in `SHA256SUMS.txt`:

   ```powershell
   Get-FileHash .\AtomikSocialFlow-0.1.0-win-x64-Setup.exe -Algorithm SHA256
   ```

2. Run it. **The installer is not code-signed**, so Windows SmartScreen shows
   "Windows protected your PC" the first time: click *More info*, then *Run anyway*. If your
   organisation blocks unsigned installers, use the portable zip instead.
3. Accept the GPL-3.0-or-later license and pick a folder. The default is a **per-user** install
   that needs no administrator rights:

   ```text
   %LOCALAPPDATA%\Programs\Atomik Social Flow\
   ```

   Run the setup as administrator (or with `/ALLUSERS`) to install for every user under
   `C:\Program Files\Atomik Social Flow` instead.
4. Finish. A Start Menu shortcut named *Atomik Social Flow* is created; a desktop shortcut is
   optional (unchecked by default).

The installer never modifies `PATH`, environment variables, file associations, or any Windows or
Android setting.

### Portable zip

Extract `AtomikSocialFlow-<version>-win-x64.zip` anywhere and run `AtomikSocialFlow.App.exe`. There
is nothing to register; delete the folder to remove it. Settings and data still go to
`%LOCALAPPDATA%\AtomikSocialFlow\` (below), not next to the executable.

### Unattended install

The installer is built with Inno Setup and accepts its
[standard command-line parameters](https://jrsoftware.org/ishelp/index.php?topic=setupcmdline):

```powershell
.\AtomikSocialFlow-0.1.0-win-x64-Setup.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER
```

Add `/DIR="D:\Tools\Atomik Social Flow"` to choose the folder, `/ALLUSERS` (elevated) for a
per-machine install, `/LOG="setup.log"` to keep a log.

## Where your data lives

The installer only ever writes program files into the install folder. Everything the app itself
stores — `settings.json`, the music catalog, workflow resume state, logs, and diagnostics bundles
(which can contain screenshots of your phone) — lives in:

```text
%LOCALAPPDATA%\AtomikSocialFlow\
```

Field-by-field reference: [`configuration.md`](configuration.md). This folder is left alone by
installs and upgrades.

## Upgrade

Run the new installer. It first removes the previously installed version (silently, keeping your
data), then installs the new one into the same place, so no stale files from an older build are
left next to the new ones. Close the app first; the installer will otherwise ask you to.

## Uninstall

*Settings > Apps > Installed apps > Atomik Social Flow > Uninstall* (or the uninstaller in the
install folder). At the end the uninstaller asks whether to **also delete the data folder** above.
The default answer is *No*, so a later reinstall finds your catalog and settings; answer *Yes* to
remove settings, catalog, logs, and the diagnostics bundles with their phone screenshots.

Unattended: `unins000.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART` keeps the data folder; add
`/REMOVEDATA=1` to delete it too.

## Building the installer yourself

Requirements: the .NET SDK version pinned in `global.json`. Inno Setup is optional: if `ISCC.exe`
is not installed (or on `PATH`, or in `INNOSETUP_ISCC`), the script downloads the pinned
`Tools.InnoSetup` NuGet package into a repo-local, git-ignored `.tools/` folder, verifying its
SHA-256, without installing anything machine-wide.

```powershell
./tools/build-installer.ps1
```

This publishes `src/AtomikSocialFlow.App` as a self-contained win-x64 folder into
`artifacts/publish/win-x64/` (the publish profile
`src/AtomikSocialFlow.App/Properties/PublishProfiles/win-x64.pubxml` does the same from Visual
Studio), compiles [`installer/AtomikSocialFlow.iss`](../installer/AtomikSocialFlow.iss), and writes
to `artifacts/installer/`:

- `AtomikSocialFlow-<version>-win-x64-Setup.exe`
- `AtomikSocialFlow-<version>-win-x64.zip` (skip with `-NoZip`)
- `SHA256SUMS.txt`

The version is read from `<Version>` in `Directory.Build.props`; `-Version 0.2.0-beta.1` overrides
it (the numeric prefix becomes the Windows file version). `-SkipPublish` recompiles only the
installer after editing the `.iss`. `-SignToolCommand '<signtool command without the file>'`
Authenticode-signs the setup and uninstaller when you have a certificate; without it the output is
unsigned.

Then smoke-test the result the same way the release workflow does (silent install, upgrade,
uninstall, all for the current user, then checks that your data folder is untouched):

```powershell
./tools/test-installer.ps1 -Installer (Get-ChildItem artifacts/installer/*-Setup.exe).FullName
```

## How releases are produced

There is no CI/CD. A maintainer bumps the version, builds and tests the solution, runs the two
scripts above locally, tags the release, and creates the GitHub release by hand, attaching the
installer, the zip, and `SHA256SUMS.txt`. See `CONTRIBUTING.md` "Releasing" for the exact steps.

## Known limitations

- Unsigned: SmartScreen warning on first run (see above). Code signing needs a certificate the
  project does not have yet; the build script already supports it via `-SignToolCommand`.
- No application icon yet: the shortcut and the Apps list show Windows' generic executable icon.
- Large download: the self-contained Windows App SDK 2.5 payload includes machine-learning runtimes
  (ONNX Runtime, DirectML) that this app does not use. Trimming them is tracked as a follow-up on
  the App project, not the installer.
- Not an MSIX package and not in the Microsoft Store; MSIX remains a roadmap item once the
  unpackaged build has more real-world mileage.
