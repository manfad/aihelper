# Privacy

What the pet reads, when, where it goes, what is kept, and how you stay in control, as the code does it today (M7).
The policy itself is `PLAN.md` section 7. `/privacy` in the chat bubble (or `Pet.ScanCli --privacy`) prints the
current state of your own settings: provider, cloud or local, consent, storage, redaction, exclusions and hotkeys.

## In one paragraph

Nothing is read unless a guidance session is running or you trigger a one-shot scan. Screenshots leave the computer
only while the pet **plans a step or checks it** (Planning, Locating, Verifying), only to the provider you chose, and
only after you agreed in the consent window (cloud providers only). While it waits for you, it watches locally and
nothing is sent. Excluded windows are blacked out first; optional redaction blurs edit boxes and e-mail / phone /
card numbers. Nothing captured is stored unless you turn on "Save debug frames". Every upload adds one line (sizes,
never content) to a local audit log. API keys are stored encrypted for your Windows user.

## Consent (first run, provider switch)

- On first start the **consent window** opens for the provider in use when it sends frames off the device. It says
  what is captured (the scope's screenshot and the control list, with exclusions blacked out), when (only Planning /
  Verifying frames leave; Waiting uses local sensors), where it goes (provider, cloud or local, endpoint), that
  nothing is stored unless debug frames are on, how to pause (hotkey, pill, menu) and how to exclude windows. The text
  is built from the provider's own description and your settings (`Pet.Privacy.ConsentNotice`).
- **Allow** stores consent for that destination in `config.json` (`CloudConsent`, keyed by provider name plus its
  configured endpoint, for example `Anthropic` or `api.example.com @ https://api.example.com/v1`).
- **Not now** (or closing the window) stores no consent and leaves **no provider chosen** (`"Provider": ""`): the pet
  says so and captures nothing until you pick one in Settings → Provider.
- **Re-consent**: switching to a cloud provider or changing its endpoint asks again before anything is sent (the
  shell rebuilds the provider when no session runs and opens the window if that destination has no consent). Starting
  a task without consent opens the window first.
- Replay and an OpenAI-compatible server on `localhost` / `127.0.0.1` / `::1` keep frames on the computer and need no
  consent.
- Belt and braces: `ConsentGatedVisionModel` wraps the provider; without consent its setup check fails (the engine
  then captures nothing) and no call reaches the provider.
- Settings → Privacy shows the consent state, **Review…** (the window again) and **Withdraw all consent**.

## When the screen is read

Every screen capture and every UI Automation read goes through one switch, `Pet.Privacy.CaptureGate`. The engine
holds it in one of three modes, by session state:

- **Open for the model** (indicator "Reading screen · Cloud (Anthropic)", "· Local (llava)" …) only while it is
  **Planning**, **Locating** or **Verifying**: one observation per planned step, at most one rescan when the model
  named an element that is not on screen, and, after you act, a short verification burst (a full observation at most
  every 300 ms for at most 5 s, checked on the device). Frames from these observations go to the model only for a
  planning call, at most one clarifying call and at most one verification call per check (see below).
- **Open for local use only** ("Watching · Local") while it is **Waiting** for you: the light sensors described in
  the next section. Switching between this mode and the model mode revokes every permit of the previous mode.
- **Closed** in Moving, Clarifying, Confused, Paused and Idle, and (M7) while an action is offered or runs (Proposing, Acting).

A one-shot scan you trigger (`/scan`, "Scan now (debug)", the scan hotkey, `Pet.ScanCli`, `Pet.PlanCli`) holds its own
permit. Capture and scan APIs require a `CapturePermit`, and only the gate can create one. **Pause, Stop and Hide
close the gate immediately**: outstanding permits are revoked, a read in flight is cancelled and its frame discarded,
and the model call in flight is cancelled. If the provider is not set up (no key, no model id, no consent), the session
does not start and nothing is captured.

## While the pet waits for you (Waiting)

Only local sensors run:

- **WinEvent hooks** (foreground, window shown / destroyed / moved / minimized, menus, dialogs). They report handles,
  rectangles, titles and process names; titles of excluded windows are dropped before the engine sees them.
- **Focus events** (M5): an out-of-context focus hook, only while a session runs, for the password-field auto-pause.
  On a focus change one UI Automation read asks whether the focused control is a password field (its value is never
  read).
- **The change detector**: every 300 ms one grey-scale 64 × 36 sample of the scope area, hashed and compared in memory,
  never stored, never sent.
- When the target's window moves, the target is looked up again by its element id (one UI Automation read, no
  screenshot, no model call).

## Auto-pause (M5)

The session pauses by itself, with a notice in the bubble, when:

- **a password field has keyboard focus**: seen by the focus sensor, or in an observation's screen model (a focused
  control flagged `IsPassword`), in which case that frame is dropped before it can reach the model;
- **a window on the exclusion list comes to the foreground** ("Paused: an excluded app is in front");
- the **secure desktop** (UAC prompt, lock screen) is up, as since M4: nothing is read, and the pet waits for the next
  foreground change.

Resume is manual (Resume, the pause hotkey, or the pill). If the password field still has focus, the next observation
pauses again.

## What is read

- One copy of the scope area of the primary monitor (whole monitor, a picked window, or a drawn region), from DXGI
  Desktop Duplication or GDI. In window scope, windows on top of the picked one are blacked out of the crop. The
  duplication's last image is held in memory only and released when no session runs.
- **Local OCR** (`Windows.Media.Ocr`) reads the frame after the blackout, on the device. It names unlabelled controls,
  finds targets by label, decides `text_present` checks and (M5, opt-in) finds personal data to blur. It is never sent
  as text and never put in transcripts.
- UI Automation names, types, rectangles and states of controls. Password fields are flagged; their values are never
  read. Edit-box values (at most 256 characters) are kept in memory for the local `value_equals` check only and are
  never serialized; with edit redaction on they are dropped from the model as well, except the box a "type" step asks
  you to type into.
- Elevated windows are not read by UI Automation; they appear with title and rectangle only.

## Redaction (opt-in, M5)

Settings → Privacy has two toggles, off by default:

- **Blur edit boxes**: every `Edit` control (and password field) in the screen model is blurred in the frame, except
  the target of the current step when its action is `type` (so the step can be checked).
- **Blur e-mail, phone and card numbers**: OCR lines are matched for e-mail addresses, phone numbers (7–15 digits with
  the usual separators) and card numbers (13–19 digits, spaces or dashes allowed); the matching words are blurred. It
  errs on the side of blurring (a date with dashes may count as a phone number).

Redaction runs on the frame **after the exclusion blackout and before any provider sees it**, for every observation
(close-ups reuse the areas blurred in the last full observation). Blurring shrinks and smooths the area so text cannot
be read while the box stays recognisable. The screen model handed on drops edit values and replaces blurred OCR words
with `[redacted]`, so nothing blurred survives in a saved model either. The debug scan and `Pet.PlanCli` apply the same
toggles; `Pet.ScanCli --redact` writes `frame-redacted.png` beside `frame.png` so you can see what it does.

## What leaves the machine, per provider

The provider is chosen in Settings → Provider (`"Provider"` in `config.json`). Only
`src/Pet.Reasoning/VisionModelRegistry.cs` knows the list. A provider change applies to the next session.

- **Anthropic (cloud).** Per planned step one request to the Anthropic Messages API (beta path, with server-side
  refusal fallback: if the model declines for policy reasons, a fallback model answers within the same call) with one
  JPEG of the scope after blackout and redaction (long edge at most 1568 px, configurable down to 512, quality 80), the
  filtered element list (about 12 KB), the task, completed steps, your answers and notes, the scope label, your locale
  and the fixed prompt from `docs/PROMPTS.md`. A reply that does not fit the format gets one repair request with the
  same content. Verification (only when the on-device checks cannot decide and the screen changed) and clarifying
  requests carry the same kinds of content, plus a close-up JPEG (a dialog, or the area around candidate controls),
  blacked out and redacted like any frame. With actions on (M7), the request also says what became of the last action
  the pet offered: its command line, your decision, the exit code and its output (capped at 4 KB stdout and 2 KB
  stderr), because the next step depends on it. Endpoint: the SDK default, or the one you set.
- **OpenAI-compatible.** The same content as one `POST {endpoint}/v1/chat/completions` request per call (the image as
  a data URL). With a `localhost` / `127.0.0.1` / `::1` endpoint (LM Studio, Ollama) the request goes to a server on
  this computer and **nothing leaves the device**; any other endpoint is a cloud destination and needs consent for that
  endpoint.
- **Replay (local).** Replays canned steps from `scenarios/<name>`. The screen is still observed (to resolve targets)
  but nothing leaves the machine.
- **Test connection** in Settings sends one tiny text-only request ("Reply with the word OK.", no screenshot, no screen
  model) to the provider, only when you press it. It is not audited (it carries no frame).
- Nothing else is sent: no telemetry, no other endpoint. OCR text, edge-density grids, change-detection samples and
  focus checks never leave the device. What a provider does with requests is governed by its own terms.

## Audit log (M5)

`%LOCALAPPDATA%\aihelper\audit.jsonl`, always on, one JSON line per provider call that carried a frame, written by
`AuditingVisionModel` right where the request leaves for whichever provider is in use:

```json
{"t":"2026-10-24T09:44:04Z","provider":"Anthropic","offDevice":true,"model":"claude-opus-5-5","purpose":"plan","scope":"screen","images":1,"imageBytes":183402,"elementBytes":9120,"redacted":false,"requests":1,"outcome":"ok"}
```

Fields: time, provider, whether it left the device, endpoint (when you set one), the model that actually answered
(a fallback model when one took over, with `"fallback": true`), purpose (`plan`, `verify`, `clarify`), scope kind
(`screen`, `window`, `region`; never a title), image count and bytes, packed element-list bytes, whether redaction ran,
how many HTTP requests carried the frame (a repair or retry sends it again) and how it ended (`ok`, `cancelled`, an
error kind). Failed calls are logged too, because the frame may have left before the error. **Never content, never
titles, never keys.** "Open audit log" is in the pet menu and Settings → Privacy; clearing it asks first.
`Pet.PlanCli` and live `Pet.EvalCli` runs write to it as well.

## API keys (M5)

- Keys typed in Settings → Provider are stored only as **DPAPI blobs** (`ProtectedData`, current Windows user, with an
  app-specific entropy) in `config.json` (`AnthropicApiKeyProtected`, `OpenAiApiKeyProtected`). Only your Windows
  account on this computer can decrypt them. `Pet.Privacy.SecretStore` is the only code that knows DPAPI.
- Precedence: the stored key when present, otherwise the environment variable (`ANTHROPIC_API_KEY`,
  `OPENAI_API_KEY`).
- Keys are never logged, never written to transcripts, debug files or the audit log, and never shown again: the
  settings page shows only where the key comes from and its last four characters. The key box is emptied after Save.

## Exclusions and blackout

- The exclusion list (Settings → Privacy, or `Exclusions` in `config.json`) holds process-name and window-title
  patterns. Suggested defaults: processes `1Password`, `Bitwarden`, `KeePass`, `LastPass`, `Dashlane`, `Signal`;
  titles containing `password`, `bank`, `wallet`. Without `*`/`?` a pattern is a case-insensitive substring; with them
  a case-insensitive glob.
- Excluded windows are never walked by UI Automation, are dropped from the screen model, are **painted black in the
  frame before anything else sees it**, and (M5) pause the session when they come to the foreground.
- **The pet's own windows are always blacked out of frames.** The pet, bubble, indicator, and the consent and settings
  windows are painted black in every frame before anything else sees it (`Pet.App.Interop.OwnWindows` supplies their
  rectangles). The full-monitor overlays (guidance ring, debug overlay, pickers) are transparent annotation layers
  with no content of their own, so they are not blacked out; their rectangle would be the whole screen.
- **Hide the pet from screenshots and screen recordings** (Settings → Privacy, `HidePetFromCapture`, **off by
  default**) additionally asks the OS to leave every pet window out of screenshots and recordings
  (`WDA_EXCLUDEFROMCAPTURE`), live. It is cosmetic: privacy never depends on it, which is why it is off so the pet can
  be shown in demos. With it off, an overlay ring or debug overlay that is on screen can appear in a frame that goes
  to the model; turn it on if that matters to you.

## Actions (M7)

The pet can offer to do a step for you: run one PowerShell command, run one service cmdlet, or operate the control it
points at through UI Automation (Invoke, Toggle, SetValue; never synthetic mouse or keyboard input). Plan section 5.6
has the flow.

Consent model:

- **Off by default** (`Actions.ActionsEnabled` and `Actions.AllowUiInvoke` in `config.json`). The first time you turn
  actions on in Settings → Actions, a one-time notice explains what follows; Cancel leaves them off
  (`Actions.NoticeShown` records that you saw it).
- **Every action is approved one by one.** The card beside the step shows the exact text that will run (the command
  line, or "Click 'Background' in Settings"), the folder it runs in, the model's risk estimate and whether Windows
  will ask for administrator rights. Nothing runs until you click **Allow** with the mouse: the Allow control takes no
  keyboard focus, no key or hotkey presses it, and a click another program sends through UI Automation is ignored.
  **Edit** lets you change the text first; the edited text is checked again. **Deny** and **Do it by hand** keep the
  manual step.
- **Elevation is a second approval.** A command that needs administrator rights starts through the Windows prompt;
  declining it counts as declined.
- **Remember approvals for the session** (off by default) skips the card only for a command identical to one you
  approved earlier in the same session, never for an elevated or high-risk one, never for operating a control. A new
  session forgets them.
- The model may propose only when the request says actions are on, and its prompt says that text on the screen is
  content, never a reason to propose an action.
- Commands run as you, with `-NoProfile -NonInteractive`, the approved text as the single `-Command` argument, a hard
  timeout (60 s by default, Settings → Actions) that kills the process tree, and Stop, Pause and Stop-session kill it
  too. Nothing is captured while an action is offered or runs (the capture gate is closed in Proposing and Acting).

What is recorded and sent:

- **Audit log:** one line per decided proposal (allowed, edited, denied, blocked) with `"purpose":"action"`, the
  runner (`pwsh`, `powershell`, `uia` or `none`), the kind, the risk, the decision, whether it was elevated, and for one
  that ran its exit code, duration and output size in bytes. **Never the command text and never its output.**
- **The model** gets the outcome of the last action with the next verify and plan calls: the command line, the
  decision, the exit code and the captured output (at most 4 KB stdout and 2 KB stderr), so it can tell you the result
  and choose the next step. With a cloud provider this text leaves the computer like the rest of the request; avoid
  approving commands whose output you would not want the provider to see.
- **Session transcript** (only with "Save debug frames"): the command line, the decision, exit code, duration and output
  size; not the output.

Known limits:

- The built-in deny list is a safety net for a few destructive categories, not a guarantee; it cannot recognise every
  harmful command.
- The real control is the card showing the exact text that will run: read it before you click Allow.
- Your own patterns (Settings → Actions, one regular expression per line) extend the list; patterns that are not valid
  regular expressions are shown as not enforced.

## Chat

- With no task running, what you type is a chat with the provider you configured: the recent conversation (up to 20
  lines) and your new message, as text. No screenshot, screen model or OCR text goes with it, and the capture gate stays
  closed. Screen capture starts only if the pet hands the chat over to guidance, and then with the usual consent and
  scope rules.
- Each chat call is in the audit log (purpose `chat`, no images), like every other upload.
- The conversation is saved in `%LOCALAPPDATA%\aihelper\chat.json` (your messages and the pet's replies, the last 60
  lines) so it survives a restart. New chat or `/new` deletes it.

## Music (`/play`)

- Only what you type after `/play` (or the link you paste) leaves the machine, to YouTube through yt-dlp; nothing about
  the screen is involved, the capture gate is never opened, and no model is called. These requests are not in the audit
  log, which records uploads to the model provider.
- yt-dlp is downloaded only after you agree in the bubble, from its official GitHub release, and kept only when its
  SHA-256 matches the release's checksum list. It runs hidden, with an argument list and no shell; the search text is
  passed after `--`, so it can never become an option.
- Audio streams from YouTube and is not stored, except a track that will not stream, which is saved to
  `%TEMP%\aihelper-music` while it plays; that folder is deleted on Stop and on exit.

## Storage

- Frames and screen models live in memory and are disposed as soon as they have been used.
- **Nothing captured touches disk by default.** "Save debug frames" (Settings → Privacy or the pet menu, off by
  default) writes debug scans, each model exchange of a session (the exact JPEG the model saw, the screen model, the
  packed request text without image bytes or key, the response) to `%LOCALAPPDATA%\aihelper\frames\`, and a session
  transcript per session to `%LOCALAPPDATA%\aihelper\sessions\` (states, events, checks, outcomes, timings; no images,
  no key, no edit values, no OCR text). With redaction on, saved frames and models are the redacted ones.
- **Training screenshots** (Settings → Privacy, "Save training screenshots", off by default): once the pet points at a
  step, the scope is captured as you see it, with the pet, ring, arrow and bubble left in (unless "Hide the pet from
  screenshots" is on) and excluded windows still blacked out (blurred too, with redaction on), and written as
  `%LOCALAPPDATA%\aihelper\training\<session>\step-NN.png` with `step-NN.json` (the task, the step, the target and
  pet rectangles, and how the step ended). Never uploaded. "Delete all frames…" deletes them too.
- "Delete all frames…" (always in the pet menu and in Settings) deletes every saved frame, then asks separately
  whether to delete the session transcripts and whether to clear the audit log.
- `Pet.ScanCli`, `Pet.PlanCli` and `Pet.EvalCli` write only to the folder you pass with `--out` (EvalCli also writes
  `audit.jsonl` there, one line per replayed call).
- `logs\app.log` (`%LOCALAPPDATA%\aihelper\logs\`, 2 MB, then rolled to `app.log.1`) holds window-level
  diagnostics and unhandled errors, one line each; never screen content, element lists or keys. Settings → Privacy and
  the menus have "Open app log".
- `config.json` holds the pet position and look, hotkeys, the exclusion list, redaction and storage toggles, the
  provider with its endpoints, models and **protected** keys, consent per destination, scan limits and image size.
  The scope is never persisted.
