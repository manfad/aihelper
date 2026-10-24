# Privacy

The full policy (first-run flow, provider switch with re-consent, audit log, redaction, DPAPI key storage) lands
with M5; see `PLAN.md` section 7. This page describes what the code does today (M2).

## When the screen is read

Every screen capture and every UI Automation scan goes through one switch, `Pet.Privacy.CaptureGate`:

- During a guidance session the engine opens the gate **only while it is Planning or Locating** (one observation
  per step, plus at most one rescan when the model named an element that is not on screen). Moving, Waiting,
  Clarifying, Confused, Paused and Idle hold the gate closed (`CaptureGate.CloseSession`). In M2 a step is planned
  when you ask, and again when you press Done, Skip, Back or "It's not there" or answer a question; nothing is read
  while the pet waits for you.
- A **one-shot scan you trigger** also holds a permit (`/scan` in the chat bubble, "Scan now (debug)" in the pet or
  tray menu, or a run of `Pet.ScanCli` / `Pet.PlanCli`).
- Capture and scan APIs (`IScreenCapture.Capture`, `IUiTreeScanner.ScanAsync`, `ScreenModelBuilder.BuildAsync`,
  `ScreenReader.ReadAsync`, the engine's `IScreenObserver`) require a `CapturePermit`, and only the gate can create
  one. They check it before touching the screen and between steps.
- **Pause, Stop and Hide close the gate immediately**: every outstanding permit is revoked, which cancels a read in
  flight (or the countdown of `/scan N`) and discards a frame that was being copied; the model call in flight is
  cancelled too.
- If the provider is not set up (for example no API key), the session does not start and nothing is captured.

## What you see while it happens

- The capture indicator pill is visible whenever a session exists and whenever a one-shot scan holds the gate.
  While the gate is open its text comes from the gate: "Reading screen · Cloud (Anthropic)" or
  "Reading screen · Local (Replay)" during a session, "Reading screen · Local (debug scan)" during a debug scan.
  Between reads a session shows "Not reading · Cloud (Anthropic)"; a paused session shows "Paused". Clicking the
  pill pauses.
- The guidance ring and arrow show the current step's target until the next step, Pause, Stop or Hide.
- The debug overlay draws the last scan result on screen until the next scan, until "Debug overlay" is
  unchecked, or until Pause / Stop / Hide.

## What is read

- One GDI copy (`BitBlt`) of the scope area of the primary monitor: the whole monitor, one picked window, or a
  drawn region. In window scope, other windows lying on top of the picked window are blacked out of the crop.
- UI Automation names, types and rectangles of controls in visible windows (foreground and newly opened windows
  deeply, others shallowly). Password fields are flagged; their values are never read.
- WinEvent hooks (window moved / shown / destroyed, foreground, menus, dialogs) report window handles and
  rectangles only. They are installed only while a session runs, during a debug scan, or while the debug overlay
  is visible, and removed on Pause / Stop / Hide.

## Model providers: what leaves the machine

The provider is chosen with `"Provider"` in `%LOCALAPPDATA%\aihelper\config.json` (`Anthropic` by default, or
`Replay`). Only `src/Pet.Reasoning/VisionModelRegistry.cs` knows the list.

- **Anthropic (cloud).** For each planned step, one request goes to the Anthropic Messages API with:
  - one JPEG of the scoped area after blackout (long edge at most 1568 px, quality 80),
  - the filtered element list (foreground window first, cut to about 12 KB), the task you typed, the completed
    steps, your answers to the pet's questions, any "It's not there" note, the scope label and your UI locale,
  - the fixed system prompt from `docs/PROMPTS.md`.
  A reply that does not fit the step format triggers one repair request with the same content. Nothing else is
  sent: no telemetry, no other endpoint. The API key comes from the `ANTHROPIC_API_KEY` environment variable
  (M5 moves it to DPAPI storage) and is never logged or written anywhere by the app.
- **Consent.** Before the first session with a provider that sends data off the device, the bubble says
  "Screenshots of your screen will be sent to Anthropic while a session is active. Nothing is stored. Continue?".
  Continue stores `CloudConsent.Anthropic = true` in `config.json`; Cancel captures and sends nothing. Remove that
  entry to be asked again.
- **Replay (local).** Replays hand-written steps from `scenarios/<name>/step-<N>.json` next to the app. The screen is
  still observed (to resolve targets), but nothing leaves the machine and no consent is needed.
- What the provider does with requests is governed by the provider's own terms; the app does not store them.

## Exclusions and blackout

- The exclusion list (`Exclusions` in `config.json`) holds process-name and window-title patterns. Defaults:
  processes `1Password`, `Bitwarden`, `KeePass`, `LastPass`, `Dashlane`, `Signal`; titles containing
  `password`, `bank`, `wallet`. A pattern without `*`/`?` matches as a case-insensitive substring; with them it is
  a case-insensitive glob. A settings editor arrives in M5; until then edit `config.json`.
- Excluded windows are **never walked by UI Automation**, are dropped from the screen model (including the
  foreground summary), and their rectangles are **painted black in the frame before anything else sees it** —
  including the JPEG sent to a model.
- The pet's own windows (pet, bubble, indicator, debug overlay, guidance ring) are excluded from capture by the OS
  (`WDA_EXCLUDEFROMCAPTURE`) and skipped by the scanner; belt-and-braces, the pet, bubble and indicator rectangles
  are blacked out of the frame as well.

## Storage

- Frames and screen models live in memory and are disposed as soon as the step is planned or the scan is
  summarised.
- **Nothing touches disk by default.** "Save debug frames" (off by default, persisted) writes, to
  `%LOCALAPPDATA%\aihelper\frames\`:
  - for each debug scan: the blacked-out `frame-<timestamp>.png` and `model-<timestamp>.json`;
  - for each planned step of a session: `frame-<timestamp>.jpg` (the exact JPEG the model saw),
    `model-<timestamp>.json`, `request-<timestamp>.json` (the packed text context; no image bytes, no key) and
    `response-<timestamp>.json`.
  While it is on, the menu offers "Open frames folder" and "Delete all frames" (which removes all of these).
- `Pet.ScanCli` writes `model.json`, `frame.png` and `summary.txt`, and `Pet.PlanCli` writes `request.json`,
  `response.json`, `resolved.json`, `model.json` and `frame.jpg`, only to the folder you pass with `--out`
  (default under the git-ignored `frames\`).
- `%LOCALAPPDATA%\aihelper\config.json` holds the pet position, click-through, the exclusion list, the debug-frames
  toggle, the provider, the Anthropic model id, the replay scenario and the per-provider cloud consent. The scope
  is never persisted. No API key is stored in it.
