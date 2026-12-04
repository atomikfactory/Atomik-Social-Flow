# Android device setup

Atomik Social Flow controls the phone over USB via ADB; it never publishes anything and it never
unlocks the phone. This page is what to do on the **phone** before connecting it to the app.

## 1. Enable Developer options

1. Open **Settings > About phone**.
2. Find **Build number** and tap it **7 times**. You'll see a countdown toast ("You are now N steps
   away from being a developer...") and then "You are now a developer!".
3. **Developer options** now appears, usually under **Settings > System** (exact location varies
   by manufacturer/Android version — Pixel devices have it directly under **Settings > System >
   Developer options**).

## 2. Enable USB debugging

1. Open **Settings > System > Developer options**.
2. Turn on **USB debugging**.
3. Android will ask you to confirm — tap **OK**.

## 3. Authorize this PC

1. Connect the phone to this computer with a USB cable that supports data transfer (some
   charge-only cables do not).
2. When the app (or a plain `adb devices`) first tries to talk to the phone, it shows a dialog on
   the phone: **"Allow USB debugging? The computer's RSA key fingerprint is: ..."**.
3. Tick **Always allow from this computer** (recommended, so you don't have to repeat this every
   time) and tap **Allow**.
4. If you don't see the dialog: unlock the phone's screen — Android does not show the authorization
   prompt while the screen is off/locked — and reconnect the cable, or run `adb kill-server` /
   `adb start-server` on the PC.

If you ever want to revoke this later, **Developer options > Revoke USB debugging
authorizations** forgets every authorized computer; you'll see the prompt again next time.

## 4. Keep the phone awake and unlocked while automating

The app drives the on-screen YouTube app via taps, swipes and typed text, and takes UI/screenshot
dumps — all of which require the screen to be on and unlocked. **The app will never attempt to
unlock the phone itself**; if it detects the phone is locked or dozing, it pauses and asks you to
unlock it manually.

To avoid interruptions during a run:

1. **Settings > Developer options > Stay awake** — turn this **on**. This keeps the screen on
   (and unlocked) continuously while the phone is charging/connected via USB, which is exactly the
   situation during an automation run.
2. Alternatively (or in addition), increase **Settings > Display > Screen timeout** to a long
   value (e.g. 30 minutes) so the phone doesn't lock mid-run even without **Stay awake**.
3. Make sure the phone is actually **unlocked** (past the lock screen, e.g. swiped past a PIN/
   pattern/fingerprint prompt) before starting a run. Before every step the app checks for the
   lock screen (`dumpsys window` reporting `isKeyguardShowing=true`, or `mShowingLockscreen=true`
   on older Android). If the phone is locked, or locks during a step, the run pauses with
   **ACTION REQUIRED — Unlock your phone** instead of failing. Unlock it and press **I did it —
   continue**: the app retries the step it was on, on the same platform. In a multi-platform run
   it never moves on to the next platform because of a lock.

## Troubleshooting

- **Device never shows up**: confirm the cable is data-capable, USB debugging is on (step 2), and
  try a different USB port. On the PC side see `adb-setup.md`'s error table.
- **"Unauthorized" never clears**: unlock the phone screen so the authorization dialog can appear,
  then look at the phone; if you don't see it, run `adb kill-server` on the PC and reconnect.
- **The run pauses asking you to unlock the phone**: exactly as designed — unlock it and resume.
  The app never taps through a lock screen or enters a PIN on your behalf.
- **Screen turns off / device locks mid-run**: enable **Stay awake** (step 4) so this doesn't
  happen while the cable is connected.
