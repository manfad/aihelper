# Privacy

The full policy (consent, provider switch, audit log, redaction, key storage) lands with M5; see `PLAN.md` section 7.
This page describes what the code does today (M1). There is still no network code and no model connection.

## When the screen is read

Every screen capture and every UI Automation scan goes through one switch, `Pet.Privacy.CaptureGate`:

- The gate is open only while a guidance session is **Active**, or while a **one-shot scan the user triggered**
  holds a permit (`/scan` in the chat bubble, "Scan now (debug)" in the pet or tray menu, or a run of `Pet.ScanCli`).
- Capture and scan APIs (`IScreenCapture.Capture`, `IUiTreeScanner.ScanAsync`, `ScreenModelBuilder.BuildAsync`,
  `ScreenReader.ReadAsync`) require a `CapturePermit`, and only the gate can create one. They check it before
  touching the screen and between steps.
- **Pause, Stop and Hide close the gate immediately**: every outstanding permit is revoked, which cancels a
  scan in flight (or the countdown of `/scan N`) and discards a frame that was being copied.
- In M1 nothing captures during a session yet; the only reads are the explicit one-shot debug scans.

## What you see while it happens

- The capture indicator pill is visible whenever a session exists and whenever a one-shot scan holds the gate.
  Its text comes from the gate: "Reading screen · Local (debug scan)" during a debug scan. (Sessions show a
  placeholder destination until M2 supplies the model provider.) Clicking the pill pauses, which cancels a scan.
- The debug overlay draws the last scan result on screen until the next scan, until "Debug overlay" is
  unchecked, or until Pause / Stop / Hide.

## What is read

- One GDI copy (`BitBlt`) of the scope area of the primary monitor: the whole monitor, one picked window, or a
  drawn region. In window scope, other windows lying on top of the picked window are blacked out of the crop.
- UI Automation names, types and rectangles of controls in visible windows (foreground and newly opened windows
  deeply, others shallowly). Password fields are flagged; their values are never read.
- WinEvent hooks (window moved / shown / destroyed, foreground, menus, dialogs) report window handles and
  rectangles only. They are installed only during a session, a debug scan, or while the debug overlay is
  visible, and removed on Pause / Stop / Hide.

## Exclusions and blackout

- The exclusion list (`Exclusions` in `config.json`) holds process-name and window-title patterns. Defaults:
  processes `1Password`, `Bitwarden`, `KeePass`, `LastPass`, `Dashlane`, `Signal`; titles containing
  `password`, `bank`, `wallet`. A pattern without `*`/`?` matches as a case-insensitive substring; with them it is
  a case-insensitive glob. A settings editor arrives in M5; until then edit `config.json`.
- Excluded windows are **never walked by UI Automation**, are dropped from the screen model (including the
  foreground summary), and their rectangles are **painted black in the frame before anything else sees it**.
- The pet's own windows are excluded from capture by the OS (`WDA_EXCLUDEFROMCAPTURE`), skipped by the scanner,
  and, belt-and-braces, the pet, bubble and indicator rectangles are blacked out of the frame as well.

## Storage

- Frames and screen models live in memory and are disposed as soon as the scan is summarised.
- **Nothing touches disk by default.** "Save debug frames" (off by default, persisted) writes each scan's
  blacked-out `frame-<timestamp>.png` and `model-<timestamp>.json` to `%LOCALAPPDATA%\aihelper\frames\`.
  While it is on, the menu offers "Open frames folder" and "Delete all frames".
- `Pet.ScanCli` writes `model.json`, `frame.png` and `summary.txt` only to the folder you pass with `--out`.
- `%LOCALAPPDATA%\aihelper\config.json` holds the pet position, click-through, the exclusion list and the
  debug-frames toggle. The scope is never persisted.
