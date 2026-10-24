# Privacy

The full policy (first-run flow, provider switch with re-consent, audit log, redaction, DPAPI key storage) lands
with M5; see `PLAN.md` section 7. This page describes what the code does today (M3).

## When the screen is read

Every screen capture and every UI Automation scan goes through one switch, `Pet.Privacy.CaptureGate`. The engine
holds it in one of three modes, by session state:

- **Open for the model** (destination "Cloud (Anthropic)" or "Local (Replay)") only while it is **Planning**,
  **Locating** or **Verifying**: one observation per planned step, at most one rescan when the model named an element
  that is not on screen, and, after you act, a short verification burst (a full observation at most every 300 ms for
  at most 5 s, checked on the device). Frames from these observations go to the model only for a planning call and for
  at most one verification call (see below).
- **Open for local use only** (destination "Local (watching)") while it is **Waiting** for you: the light sensors
  described in the next section. Switching between this mode and the model mode revokes every permit of the previous
  mode, so a local sample can never be sent and a model observation never runs while waiting.
- **Closed** in Moving, Clarifying, Confused, Paused and Idle (`CaptureGate.CloseSession`).

A step is planned when you ask, after a step is verified, and when you press Done, Skip, Back or "It's not there" or
answer a question.
- A **one-shot scan you trigger** also holds a permit (`/scan` in the chat bubble, "Scan now (debug)" in the pet or
  tray menu, or a run of `Pet.ScanCli` / `Pet.PlanCli`).
- Capture and scan APIs (`IScreenCapture.Capture`, `IUiTreeScanner.ScanAsync`, `ScreenModelBuilder.BuildAsync`,
  `ScreenReader.ReadAsync`, the engine's `IScreenObserver`) require a `CapturePermit`, and only the gate can create
  one. They check it before touching the screen and between steps.
- **Pause, Stop and Hide close the gate immediately**: every outstanding permit is revoked, which cancels a read in
  flight (or the countdown of `/scan N`) and discards a frame that was being copied; the model call in flight is
  cancelled too.
- If the provider is not set up (for example no API key), the session does not start and nothing is captured.

## While the pet waits for you (Waiting)

Between showing a step and noticing that you did it, only two local sensors run:

- **WinEvent hooks** (foreground changed, window shown / destroyed / moved / minimized, menu opened / closed, dialog
  opened). They report window handles, rectangles, titles and process names; titles of windows on the exclusion list
  are dropped before the engine sees them. The hooks are installed while a session runs (and for the debug tools) and
  removed on Pause, Stop and Hide.
- **The change detector** (`Pet.Perception.Change.ChangeDetector`): every 300 ms it takes one grey-scale **64 × 36**
  sample of the scope area (a single `StretchBlt`, never a full-resolution frame), hashes it and compares it with the
  previous reference. Each sample is a capture and needs a gate permit like any other, but it **never leaves the
  device and is never stored**: it is compared in memory and dropped. It runs only in Waiting, and pauses after the
  20-second nudge until the next window event.
- When the target's window moves, the target's rectangle is looked up again by its element id (one UI Automation read
  on the device, no screenshot, no model call).

The indicator says **"Watching · Local"** during this time. Pause, Stop and Hide stop the hooks and the detector in the
same call: a sample being copied at that moment is discarded before it is hashed, and no queued event is processed.

## What you see while it happens

- The capture indicator pill is visible whenever a session exists and whenever a one-shot scan holds the gate.
  Its text comes from the gate: "Reading screen · Cloud (Anthropic)" (or "· Local (Replay)") while the engine plans,
  locates or verifies; "Watching · Local" while it waits for you with local sensors only; "Reading screen · Local
  (debug scan)" during a debug scan; "Not reading · Cloud (Anthropic)" while it moves, asks or is confused; "Paused"
  when paused. Clicking the pill pauses.
- The guidance ring and arrow show the current step's target until the next step, Pause, Stop or Hide; they stay
  while the step is being checked.
- The debug overlay draws the last scan result on screen until the next scan, until "Debug overlay" is
  unchecked, or until Pause / Stop / Hide.

## What is read

- One GDI copy (`BitBlt`) of the scope area of the primary monitor: the whole monitor, one picked window, or a
  drawn region. In window scope, other windows lying on top of the picked window are blacked out of the crop.
- UI Automation names, types, rectangles and states (toggled, selected) of controls in visible windows (foreground and
  newly opened windows deeply, others shallowly). Password fields are flagged; their values are never read.
- The text of edit boxes and combo boxes (at most 256 characters, never password fields), for the local
  `value_equals` check only. It is kept in memory with the screen model and is **never serialized**: it is not sent to
  the model, not written to debug files and not put in transcripts (a check result only says "holds the expected
  value" or "a different value").
- WinEvent hooks and change-detection samples, as described above. The hooks are installed only while a session
  runs, during a debug scan, or while the debug overlay is visible, and removed on Pause / Stop / Hide.

## Model providers: what leaves the machine

The provider is chosen with `"Provider"` in `%LOCALAPPDATA%\aihelper\config.json` (`Anthropic` by default, or
`Replay`). Only `src/Pet.Reasoning/VisionModelRegistry.cs` knows the list.

- **Anthropic (cloud).** For each planned step, one request goes to the Anthropic Messages API with:
  - one JPEG of the scoped area after blackout (long edge at most 1568 px, quality 80),
  - the filtered element list (foreground window first, cut to about 12 KB), the task you typed, the completed
    steps, your answers to the pet's questions, any "It's not there" note, the scope label and your UI locale,
  - the fixed system prompt from `docs/PROMPTS.md`.
  A reply that does not fit the step format triggers one repair request with the same content.
- **Anthropic, verification (M3).** After you act, the engine first checks the step on the device (the expected
  checks against a fresh screen model). Only if those checks fail or cannot decide **and** the screen differs from
  the one the step was shown on does it send one verification request: one JPEG of the scoped area after blackout,
  the filtered element list, the task, the completed steps, the step being verified, what made it look (for example
  "menu opened"), the scope label and your locale, with the fixed verify prompt from `docs/PROMPTS.md`. At most three
  per step, and only one for a change seen in pixels alone; text you type while a step is shown is sent with a
  verification request as its trigger. Pressing Done never sends a verification request (it plans the next step).
- Nothing else is sent: no telemetry, no other endpoint. The API key comes from the `ANTHROPIC_API_KEY` environment variable
  (M5 moves it to DPAPI storage) and is never logged or written anywhere by the app.
- **Consent.** Before the first session with a provider that sends data off the device, the bubble says
  "Screenshots of your screen will be sent to Anthropic while a session is active. Nothing is stored. Continue?".
  Continue stores `CloudConsent.Anthropic = true` in `config.json`; Cancel captures and sends nothing. Remove that
  entry to be asked again.
- **Replay (local).** Replays hand-written steps and verdicts from `scenarios/<name>/step-<N>.json` and
  `verify-<N>.json` next to the app. The screen is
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
  - for each planned step and each model verification of a session: `frame-<timestamp>.jpg` (the exact JPEG the
    model saw), `model-<timestamp>.json`, `request-<timestamp>.json` (the packed text context; no image bytes, no key)
    and `response-<timestamp>.json` (verification files end in `-verify`).
  While it is on, the menu offers "Open frames folder" and "Delete all frames" (which removes all of these).
- The same toggle writes a **session transcript** per session to `%LOCALAPPDATA%\aihelper\sessions\<timestamp>.jsonl`
  ("Open sessions folder" in the menu): state changes, window events (handles, titles except excluded windows,
  process names), check results, model outcomes and explanations, step instructions, the task text, timings and
  rectangles. No images, no key, no edit-box values. "Delete all frames" does not remove transcripts; delete the
  folder's files by hand.
- `Pet.ScanCli` writes `model.json`, `frame.png` and `summary.txt`, and `Pet.PlanCli` writes `request.json`,
  `response.json`, `resolved.json`, `model.json` and `frame.jpg` (with `--verify`: `verify.json`, `model.json`,
  `frame.jpg` and, with `--model`, `verify-request.json`), only to the folder you pass with `--out` (default under
  the git-ignored `frames\`).
- `%LOCALAPPDATA%\aihelper\config.json` holds the pet position, click-through, the exclusion list, the debug-frames
  toggle, the provider, the Anthropic model id, the replay scenario and the per-provider cloud consent. The scope
  is never persisted. No API key is stored in it.
