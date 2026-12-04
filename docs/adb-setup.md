# ADB setup

Atomik Social Flow drives the phone entirely through the Android Debug Bridge (`adb.exe`). This
page covers installing it, how the app finds it, how to override the location, and the errors
you're most likely to see.

## Installing Android SDK Platform Tools

You do not need Android Studio or the full SDK — only the **Platform Tools** package, which
contains `adb.exe`.

1. Download the Windows Platform Tools zip from
   <https://developer.android.com/tools/releases/platform-tools>.
2. Extract it. The conventional location (and the one the app checks automatically, see below) is:

   ```
   %LOCALAPPDATA%\Android\Sdk\platform-tools\
   ```

   If you already have Android Studio installed, this directory usually already exists and already
   contains an up-to-date `adb.exe` — you can skip the download.
3. No installer, no PATH changes, and no reboot are required. The app locates `adb.exe` itself
   (see below); adding it to `PATH` is optional and only useful if you also want to run `adb`
   commands yourself from a terminal.

## How the app finds `adb.exe`

`AdbLocator` (`AtomikSocialFlow.Infrastructure.Adb`) searches, in order, and uses the first match:

1. **An explicit override**, if one is configured (see "Overriding the location" below). The
   override must point at a file literally named `adb.exe`; anything else is rejected immediately
   without falling back to the rest of this list.
2. **`PATH`** — every directory on the current process's `PATH` environment variable.
3. **`%LOCALAPPDATA%\Android\Sdk\platform-tools\adb.exe`** — the default install location used by
   Android Studio and the standalone Platform Tools zip.
4. **`%ANDROID_HOME%\platform-tools\adb.exe`**, then **`%ANDROID_SDK_ROOT%\platform-tools\adb.exe`**
   — respected for developers who already have one of these variables set for other Android
   tooling.
5. **`C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe`** — the legacy default
   location used by some older SDK installers.

If none of these exist, every ADB operation fails with the `Adb.NotFound` error code and a message
telling you to install Platform Tools or configure an override.

## Overriding the location

If your `adb.exe` lives somewhere else (a portable install, a second SDK checkout, a newer/older
build you want to pin to), set it in the app's settings — this is wired to
`AddAdbInfrastructure(configure => configure.AdbPathOverride = @"D:\tools\platform-tools\adb.exe")`
under the hood. The path must point directly at `adb.exe` (not the containing folder).

## Restarting the ADB server

adb runs a small background server (`adb-server`) that talks to the phone; the app starts it
automatically on first use, the same way the `adb` command-line tool does. If a device stops
responding after being unplugged/replugged, or after Windows resumed from sleep, restarting the
server usually fixes it. From a terminal:

```
adb kill-server
adb start-server
```

The app itself does not expose a "restart server" button in v1; use the commands above and then
reconnect the device in the app.

## What the app writes to the device

Two things ever land on the phone's own storage, both under paths the app owns exclusively:

- **The clip being prepared** — pushed to `/sdcard/Movies/AtomikSocialFlow/<name>.mp4`, then
  registered with MediaStore so the target app's share intent can open it directly (`docs/architecture.md`
  §5; `docs/tiktok-automation.md`/`docs/instagram-automation.md`). The app never deletes it for you;
  clean it up from the phone's own Files app if you want the space back.
- **The on-device helper** — a small (~9 KB) `.dex`, pushed to `/data/local/tmp/asf-clip.dex`
  once per device per run (re-pushed only if it is missing or its SHA-256 differs). It exists to type text
  `adb shell input text` cannot deliver reliably: accents, curly quotes, em dashes, emoji, and any
  other non-ASCII character (on Android 17, `input text` throws for these instead of failing quietly).
  When the app needs to type such text it runs this helper as the shell user
  (`CLASSPATH=/data/local/tmp/asf-clip.dex app_process /system/bin asf.Clip <base64-text>`), which sets
  the device's primary clipboard through the hidden `IClipboard` binder, then sends `KEYCODE_PASTE`
  into the already-focused field. **This overwrites whatever was already on the phone's clipboard** —
  there is no way to preserve or restore the previous contents. The helper's source is
  `tools/android-helper/src/asf/Clip.java`; it is built ahead of time by `tools/build-android-helper.ps1`
  and the resulting dex is committed as an embedded resource of `AtomikSocialFlow.Infrastructure.Adb`
  (with a `.sha256` sidecar next to it), so the ordinary .NET build never needs an Android SDK — only
  rebuilding the helper itself does. See `docs/youtube-automation.md` ("Non-ASCII text and other
  manual-action triggers") for the typing behaviour this enables, and
  `docs/plan/10-pixel-11-field-fixes.md` (finding F2) for how it was diagnosed and validated on
  hardware.
  The same dex has a second entry point, `asf.Dump`, used only when `uiautomator dump` reports "could
  not get idle state" (a video preview keeps playing): it connects a UiAutomation the way `uiautomator`
  does, prints the active window's hierarchy in the same XML format (including the `NAF` rule) without
  waiting for idle, and disconnects. It reads the screen only; it never taps or types.

## Common errors

| Symptom / error code | What it means | Fix |
|---|---|---|
| `Adb.NotFound` | No `adb.exe` could be located by the search order above. | Install Platform Tools (see above) or set an override pointing at your `adb.exe`. |
| `Adb.Unauthorized` | The phone has not (yet) accepted the "Allow USB debugging?" prompt for this computer, or the prompt's answer was revoked (e.g. after **Revoke USB debugging authorizations** was tapped on the phone). | Look at the phone screen and tap **Allow** (optionally **Always allow from this computer**). If the prompt never appears, unplug/replug the cable, or run `adb kill-server` then reconnect. |
| `Adb.Offline` | The device is listed but not responding (mid-boot, asleep, or in a bad USB state). | Wait a few seconds and retry; if it persists, unplug/replug the cable or reboot the phone. |
| `Adb.NoDevices` | No device is attached at all. | Plug in the phone with a data-capable USB cable (not charge-only) and confirm USB debugging is enabled (see `android-setup.md`). |
| `Adb.MultipleDevices` | More than one device/emulator is visible to adb (e.g. a real phone plus a leftover emulator entry) and no serial was specified for a raw command. | Pick the specific device in the app's device list; the app always passes an explicit serial (`-s <serial>`) once a device is selected, so this normally only surfaces from manual/diagnostic use. |
| "unauthorized" listed under **no permissions** on Linux | Not applicable on Windows — this is a udev-rules issue specific to Linux. | N/A. |
| The phone shows up as `emulator-XXXX` and is `offline` | A stale emulator/network-adb entry (for example a leftover Wi-Fi debugging or emulator session) still registered with the adb server. | `adb kill-server` then `adb start-server`, or `adb disconnect <name>` for a specific stale entry. |
| Device authorized moments ago still shows `Adb.Unauthorized` | ADB's authorization state can lag by a second or two after tapping **Allow**. | Wait briefly; the app polls/streams the device list and will pick up the change automatically. |

## Diagnostics

Every ADB failure surfaces as a `Result` with one of the codes above (never an unhandled
exception), and the underlying command's arguments, duration and exit code are logged at `Debug`
level (failures at `Warning`) — command *output* (screenshots, file contents, UI dumps) is never
logged. The file log runs at `Debug` by default (`docs/configuration.md`), so this is already in
`logs\app-YYYYMMDD.log` for you to look at; the log shows the exact `adb` invocation (as an argument
list, never a concatenated string) that failed. The one exception is `adb shell input text <chunk>`,
whose last argument is whatever was typed (a title, a description, a search query, ...): that chunk
is always logged as `<redacted>`, never the text itself.
