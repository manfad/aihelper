# Desktop Pet Guide — Expanded Build Plan

A Windows desktop pet that watches your **whole screen** (or a window / region you pick), understands what is on it, and walks you through a task one step at a time by moving beside the next control and telling you what to do. You perform every click. The pet observes, explains, points, and verifies.

---

## 0. Vision and design principles

1. **Guide, don't drive.** In v1 the pet never clicks, types, or moves the mouse. It points and explains. (Optional pet-performed actions came in M7, behind an explicit opt-in and a per-action approval: section 5.6.)
2. **Whole-screen by default.** The pet reads everything visible on the primary monitor so a task can cross windows (Start menu → Settings → a dialog) without the user re-selecting anything. Window and region scopes are available for privacy and focus.
3. **Accessibility first, pixels second.** Windows UI Automation (UIA) gives exact control names and rectangles. Screenshots and the vision model fill the gaps (custom-drawn apps, games, remote desktops, canvases).
4. **Honest uncertainty.** If the pet is not sure where the target is, it asks instead of pointing somewhere confidently wrong.
5. **Calm presence.** The pet stays still while you read or act. Movement only happens when there is a new target or the target moved.
6. **Privacy is visible.** Capture happens only during an active guidance session, a persistent on-screen indicator shows when the screen is being read, and it is obvious when frames leave the machine for a cloud model.
7. **Replaceable brain.** The AI model sits behind one interface; providers can be swapped (Anthropic, OpenAI-compatible, local) without touching the guidance engine.
8. **Prove the loop first, polish the character second.** Placeholder sprite until "Help me change my wallpaper" works end to end.

---

## 1. Observation scopes (screen, window, region)

| Scope | What is captured | What UIA reads | When to use |
|---|---|---|---|
| **Whole screen (default)** | Primary monitor, full resolution | All visible top-level windows, foreground deepest | Normal tasks, tasks spanning apps, Start menu / taskbar / tray |
| **Selected window** | Only that window's client + non-client area | Only that window's subtree | Focus on one app, hide other windows from the model |
| **Selected region** | A user-drawn rectangle | Elements whose rectangle intersects the region | Privacy (exclude a chat / email pane), large monitors |

Scope rules:
- Scope is chosen in the chat bubble (`Screen ▾` toggle: Screen / Pick window / Draw region) and remembered per session, not across sessions.
- Even in window or region scope, the pet still tracks the **foreground window** and **newly opened windows** (menus, dialogs, pop-ups) because the task will leave the original window. New windows spawned by the scoped app are auto-included; unrelated windows are not. The pet says "A new window opened — want me to include it?" when something unexpected appears outside the scope.
- A hard **exclusion list** overrides scope: windows matching user-configured titles/process names (password managers, banking sites, Signal, etc.) are blacked out in captures and dropped from the UIA list.
- The pet's own windows (pet, overlay ring, chat bubble, indicator) are always excluded from both capture and UIA.

Window picker UX: click "Pick window" → screen dims → hover highlights top-level windows → click to select. Region picker: click-drag rectangle with size readout, Esc cancels.

---

## 2. Architecture

```
┌──────────────────────────────────────────────────────────────┐
│  PetShell (WPF)                                              │
│  PetWindow · OverlayWindow (ring/arrow) · ChatBubble ·       │
│  CaptureIndicator · SettingsWindow · Tray icon               │
└──────────────┬───────────────────────────────────────────────┘
               │ events / commands (MVVM, CommunityToolkit.Mvvm)
┌──────────────▼───────────────────────────────────────────────┐
│  GuidanceEngine (state machine)                              │
│  SessionController · StepPlanner · TargetResolver ·          │
│  PlacementSolver · Verifier · ClarificationFlow              │
└───────┬─────────────────────┬────────────────────┬───────────┘
        │                     │                    │
┌───────▼────────┐  ┌─────────▼─────────┐  ┌───────▼──────────┐
│ Perception     │  │ Reasoning         │  │ Privacy & Policy │
│ ScreenCapture  │  │ IVisionModel      │  │ ScopeFilter      │
│ UiaScanner     │  │ PromptBuilder     │  │ Redactor         │
│ WindowTracker  │  │ ResponseParser    │  │ ExclusionList    │
│ OcrFallback    │  │ Providers:        │  │ ConsentGate      │
│ ChangeDetector │  │  Anthropic, OAI,  │  │ AuditLog (local) │
│                │  │  Local (later)    │  │                  │
└────────────────┘  └───────────────────┘  └──────────────────┘
```

### 2.1 Stack

- **.NET 8, C#, WPF**, x64, `net8.0-windows10.0.19041.0` target (for Windows.Graphics.Capture and Windows.Media.Ocr via CsWinRT).
- **UI Automation:** `System.Windows.Automation` (managed wrapper) for speed of development; move hot paths to the COM `IUIAutomation` (via `Interop.UIAutomationClient`) if the managed wrapper is too slow or misses elements.
- **Capture:** Windows.Graphics.Capture for window scope; **DXGI Desktop Duplication** (or GDI `BitBlt` from the desktop DC as a fallback) for whole-screen scope.
- **Win32 interop:** `CsWin32` source generator for `SetWinEventHook`, `GetWindowRect`, `DwmGetWindowAttribute`, `SetWindowLong` (layered / tool window / no-activate), `GetDpiForWindow`, `MonitorFromPoint`, `SetWindowDisplayAffinity`.
- **Animations:** sprite sheets (PNG strips) driven by a frame timer; one sheet per state. Lottie or Rive later if desired.
- **AI SDK:** Anthropic .NET SDK for the default provider; a thin HTTP client for OpenAI-compatible endpoints; both implement `IVisionModel`.
- **Serialization/validation:** `System.Text.Json` + JSON Schema validation of model output.
- **DI/logging:** `Microsoft.Extensions.Hosting`, `Serilog` to a local rolling file (no screenshots in logs).
- **Tests:** xUnit; a `ReplayVisionModel` that replays canned responses; WPF UI tests only where cheap.

### 2.2 Solution layout

```
DesktopPet.sln
├─ src/
│  ├─ Pet.App/            WPF shell, windows, view models, sprite player, tray
│  ├─ Pet.Engine/         Guidance state machine, step model, placement, verification
│  ├─ Pet.Perception/     Capture, UIA scanning, window tracking, OCR, change detection
│  ├─ Pet.Reasoning/      IVisionModel, prompt builder, parsers, providers
│  ├─ Pet.Privacy/        Scope filter, redaction, exclusion list, consent, audit log
│  └─ Pet.Common/         Geometry (physical px ↔ DIPs), ids, result types, settings model
├─ assets/
│  ├─ sprites/placeholder/  idle.png thinking.png moving.png pointing.png confused.png
│  └─ sounds/               (later)
├─ tests/
│  ├─ Pet.Engine.Tests/
│  ├─ Pet.Perception.Tests/
│  ├─ Pet.Reasoning.Tests/
│  └─ scenarios/            recorded UIA snapshots + screenshots for offline replays
└─ docs/
   ├─ PRIVACY.md  PROMPTS.md  TESTING.md
```

---

## 3. The pet window

### 3.1 Windows involved

| Window | Purpose | Flags |
|---|---|---|
| **PetWindow** | The character sprite. Draggable, clickable. | `AllowsTransparency`, `WindowStyle=None`, `Topmost`, `ShowInTaskbar=false`, `WS_EX_TOOLWINDOW` |
| **OverlayWindow** | Highlight ring, pointer arrow, optional "dim everything but target" mode. Full-monitor size. | Same plus `WS_EX_TRANSPARENT` (click-through) and `WS_EX_NOACTIVATE` |
| **ChatBubble** | Text input, step card, buttons (Done / Skip / Back / It's not there / Pause / Stop). | Owned by PetWindow, positioned beside it, flips side near screen edges |
| **CaptureIndicator** | Small always-visible pill "👁 Reading screen · Cloud" (or · Local). Clicking it pauses. | Topmost, click-through except on the pill itself |
| **SettingsWindow** | Provider, API key, scope defaults, exclusions, storage, hotkeys. | Normal window |

Topmost windows do not render over the UAC secure desktop or exclusive-fullscreen games; the pet detects this (capture returns black / WinEvent reports secure desktop) and tells the user to switch back.

### 3.2 Interaction

- **Drag** anywhere on the sprite moves the pet; drop position is remembered as the "home" spot.
- **Click** opens/closes the chat bubble.
- **Right-click** → context menu: Pause, Resume, Stop session, Hide pet, Scope ▸, Settings, Quit.
- **Global hotkeys** (configurable): `Ctrl+Alt+P` show/hide pet and focus input, `Ctrl+Alt+Space` pause/resume, `Esc` while bubble focused closes it.
- **Hide** collapses the pet to the tray icon; sessions are paused when hidden.

### 3.3 Animation state machine

| State | Trigger | Loop | Notes |
|---|---|---|---|
| `Idle` | default | yes | occasional blink/stretch variant every 20–40 s |
| `Listening` | bubble open, user typing | yes | ears up / attentive |
| `Thinking` | waiting on model | yes | with a visible "thinking…" label after 1.5 s |
| `Moving` | travelling to a target | yes | facing direction of travel, mirrored sprite |
| `Pointing` | arrived at target | hold | arm toward target; pose variant per side (L/R/above/below) |
| `Celebrate` | step verified / task done | once | short, then back to Idle |
| `Confused` | target not found, verification failed, needs clarification | yes | head-tilt, question mark |
| `Paused` | user paused | hold | sleeping pose, indicator shows "Paused" |

Transitions are driven by engine events; the sprite player handles cross-fades and never blocks the engine.

### 3.4 Placement solver (beside controls, never on them)

Inputs: target rectangle (physical px), monitor work area, rectangles of other "likely next" controls (siblings in the same toolbar/menu), pet size, bubble size.

Algorithm:
1. Generate candidate anchor positions: right, left, below, above the target at a 12–24 px gap, plus diagonal fallbacks.
2. Reject candidates that overlap the target, overlap any likely-next control, or leave the monitor work area.
3. Score the remainder: prefer the side with the most free space, prefer not covering text near the target (cheap edge-density check on the screenshot), prefer minimal travel from the current position, prefer keeping the bubble readable.
4. If no candidate fits (target hugs a screen corner), shrink the pet to a "mini" sprite and show the arrow + ring only.
5. The highlight ring is drawn on the overlay around the target rect with 6 px padding; the arrow runs from the pet's hand to the nearest edge of the ring.

Movement: ease-in-out along a straight path, 400–700 ms depending on distance, capped so it never feels laggy. While moving, the pet is click-through so a user who already knows the next click isn't blocked.

### 3.5 DPI and coordinate systems

- Process is **Per-Monitor V2 DPI aware** (manifest).
- All perception data is kept in **physical pixels**; WPF windows convert at the boundary using the monitor DPI.
- One `ScreenGeometry` helper owns the conversions; nothing else does math on coordinates.
- v1 supports the primary monitor only, but the geometry layer is written for N monitors so multi-monitor is a scope change, not a rewrite.

---

## 4. Screen awareness (Perception)

### 4.1 Capture

| Scope | Mechanism | Notes |
|---|---|---|
| Whole screen | DXGI Desktop Duplication (`IDXGIOutputDuplication`) | Fast, gives dirty rectangles for free (used by change detection). Fallback: GDI `BitBlt` on `GetDC(NULL)` |
| Window | `Windows.Graphics.Capture` with `GraphicsCaptureItem` from HWND | Works for partially occluded windows; yellow border suppressed where the OS allows (`IsBorderRequired=false`) |
| Region | Whole-screen capture cropped | — |

Capture policy:
- **Only while a session is in `Planning`, `Locating`, or `Verifying`.** No capture in `Idle`, `Paused`, `Stopped`, or when hidden.
- One frame per step for planning; a short burst (every 300 ms, max 5 s) during verification after the user acts; then stop.
- Frames live in memory only and are disposed after use. Disk storage is **off by default**; when enabled for debugging, frames go to a user-visible folder with an index and a one-click "delete all".
- Exclusion-list windows are painted black before any downstream use (model, OCR, logs).
- Pet windows are excluded via `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` so they never appear in their own screenshots.

### 4.2 UI Automation scanning

Whole-screen UIA is expensive if done naïvely, so scanning is tiered:

1. **Top-level enumeration.** `EnumWindows` → visible, non-cloaked (`DWMWA_CLOAKED`), non-tool, on the target monitor, intersecting the scope rect. Ordered by z-order. Includes the taskbar, Start menu host, notification/flyout hosts, and context-menu windows (class `#32768`).
2. **Deep walk of the foreground window** and any window that appeared in the last few seconds (menus, dialogs). Depth limit 12, element cap ~400, using a `CacheRequest` for `Name`, `AutomationId`, `ControlType`, `BoundingRectangle`, `IsEnabled`, `IsOffscreen`, `IsKeyboardFocusable`, `HasKeyboardFocus`, `LocalizedControlType`, `HelpText`, `IsPassword`, and availability of the Invoke/Toggle/Selection/Value/ExpandCollapse patterns.
3. **Shallow walk of other windows** (depth 3) so the model knows they exist and what their main regions are; promoted to a deep walk only if the planner targets them.
4. **Filtering.** Keep elements that are on-screen, have a non-empty rectangle inside the scope, and are actionable (Button, MenuItem, ListItem, TabItem, Hyperlink, CheckBox, RadioButton, ComboBox, Edit, Slider, TreeItem, SplitButton, custom with Invoke pattern) or are landmarks useful for description (Window, named Pane, named Group, Text used as a label).
5. **Labeling.** Resolve `LabeledBy`, nearest preceding `Text` sibling, and `HelpText` so unnamed edit boxes get a usable name.
6. **Stable ids.** Each element gets an `ElementRef` = hash(process, window class, automation path of AutomationIds/ControlTypes/indexes, name). Used to re-find the target after a rescan.

Output: a compact `ScreenModel` (≤ ~8 KB when serialized for the model):

```json
{
  "monitor": {"w": 2560, "h": 1440, "dpi": 144},
  "scope": {"kind": "screen"},
  "foreground": {"hwnd": "0x3A0C12", "title": "Settings", "process": "SystemSettings"},
  "windows": [
    {"id": "w1", "title": "Settings", "rect": [100,80,1500,1000], "z": 0,
     "elements": [
       {"id": "e17", "type": "ListItem", "name": "Personalization", "rect": [120,340,380,372], "enabled": true, "patterns": ["Select","Invoke"]}
     ]},
    {"id": "w2", "title": "Taskbar", "rect": [0,1392,2560,1440], "z": 5, "elements": []}
  ]
}
```

Known UIA gaps and mitigations:
- **Chrome/Edge/Electron** expose a full tree only after an accessibility client connects; the scanner does a warm-up `FromHandle` + property fetch and, if the tree stays empty, falls back to OCR + vision. Some Chromium builds need `--force-renderer-accessibility`; document this.
- **Elevated (admin) windows** are invisible to a non-elevated UIA client. v1: detect the elevation mismatch, tell the user the pet can see the pixels but not the controls, and use the vision fallback. Later: UIAccess manifest + signed binary in Program Files.
- **Games / canvas apps / remote desktop**: no UIA; vision-only mode with lower confidence thresholds and more clarification.
- **Virtualized lists** only expose visible items; good enough since the user can only click visible items anyway.

### 4.3 Window tracking

`SetWinEventHook` (out-of-context) for:
- `EVENT_SYSTEM_FOREGROUND` — foreground changed → mark the screen model stale, re-scan foreground.
- `EVENT_OBJECT_LOCATIONCHANGE` on the target's window → re-fetch the target's rectangle, move ring/pet without a model call.
- `EVENT_OBJECT_SHOW` / `EVENT_OBJECT_DESTROY` / `EVENT_SYSTEM_MENUPOPUPSTART` / `EVENT_SYSTEM_MENUPOPUPEND` / `EVENT_SYSTEM_DIALOGSTART` — a menu or dialog appeared or vanished → the user probably acted → trigger verification.
- `EVENT_SYSTEM_MINIMIZESTART` on the target window → confused state, prompt "the window was minimized, restore it?".

Events are debounced (80–150 ms) and marshalled onto the engine's single-threaded scheduler.

### 4.4 OCR fallback

`Windows.Media.Ocr` on the (downscaled) screenshot of the scope, producing words with rectangles. Used to (a) name UIA elements that have no name, (b) find a target by text when UIA has nothing, (c) let the verifier check for text like "Wallpaper updated" without a model call.

### 4.5 Change detection (lightweight for v1, smarter later)

- v1: perceptual hash of a 64×36 downsample of the scope, plus desktop-duplication dirty rectangles; "something changed" if hash distance > threshold or dirty area > 2 % of scope.
- Later: per-window hashes, diff-highlighted crops sent to the model instead of full frames, and a "what changed" text summary from UIA deltas.

---

## 5. The guidance loop (Engine)

### 5.1 Session state machine

```
 Idle ──ask──▶ Planning ──step──▶ Locating ──found──▶ Moving ──arrived──▶ Waiting
   ▲              │                  │                                     │
   │              │ needs info       │ not found / ambiguous               │ user acted / screen changed
   │              ▼                  ▼                                     ▼
   │          Clarifying ◀──────── Confused                           Verifying
   │              │                  ▲                                  │     │
   │              └──answer──────────┘◀──────── mismatch / off-route ───┘     │ verified
   │                                                                          ▼
   └──────────────────────── done ◀──────────────────────────────── (next step or TaskComplete)

 Any state ──pause──▶ Paused ──resume──▶ previous state     Any state ──stop──▶ Idle
```

Invariants:
- Capture is allowed only in `Planning`, `Locating`, `Verifying` (and the brief re-scan when entering `Confused`).
- `Paused` and `Idle` tear down capture and WinEvent hooks immediately (the test "stops watching when paused" checks that no frame is produced after the pause event).
- One model call in flight at a time; a newer trigger cancels the older call.

### 5.2 Step contract (model output)

The model returns one step at a time as strict JSON (enforced via tool-use / JSON schema):

```json
{
  "status": "step | clarify | complete | cannot_help",
  "instruction": "Click Personalization in the left list.",
  "why": "Wallpaper settings live under Personalization.",
  "target": {
    "kind": "uia | text | point | none",
    "element_id": "e17",
    "text": "Personalization",
    "point": {"x": 0.12, "y": 0.41},
    "window_id": "w1",
    "confidence": 0.93
  },
  "action": "click | double_click | right_click | type | scroll | press_key | wait | look",
  "action_detail": "type: Vacation photos",
  "expected": {
    "description": "The Personalization page opens showing Background.",
    "checks": [
      {"type": "element_exists", "name": "Background", "control_type": "ListItem"},
      {"type": "window_title_contains", "text": "Settings"}
    ]
  },
  "question": null,
  "options": [],
  "progress": {"done": 2, "estimated_total": 6}
}
```

Field notes: `element_id` is used when kind is `uia` and must come from the current screen model; `text` when kind is `text` (OCR/vision); `point` is normalized 0–1 within the scope when kind is `point`; `question` and `options` are filled when status is `clarify`.

Rules enforced by the app, not trusted from the model:
- A `uia` target must reference an element id that exists in the **current** screen model; otherwise the engine rescans once and, failing that, treats it as `text`/`point` with reduced confidence.
- `confidence < 0.6` → the pet does not point; it enters `Confused` and asks the model (or the user) to disambiguate, presenting the top candidates as chips ("Did you mean: Background · Colors · Themes?").
- Targets outside the current scope (e.g. the model wants the taskbar in window scope) → ask the user to widen the scope.
- The engine validates the target rectangle is on-screen and ≥ 8×8 px before moving.

### 5.3 Verification

After the user acts (detected via WinEvents, change detection, or the user pressing **Done**), the verifier runs cheap checks first, model second:

1. **Deterministic checks** from `expected.checks`: element exists / disappeared / toggled / selected, window title, foreground process, OCR text present, value of an Edit.
2. If checks pass → `Celebrate` briefly → next step (`Planning` with the new frame).
3. If checks fail but the screen changed → send the new frame + screen model + the last step to the model asking "Did the user complete the step, take a different route, or did something unexpected happen?" The model answers `verified`, `off_route` (plus a new step from the current state), `not_yet` (keep waiting), or `error_dialog` (explain the dialog).
4. If nothing changed for 20 s → gentle nudge in the bubble ("Still with me? Click the highlighted button, or tell me if something looks different."). No further capture until a change event.
5. **Skip** marks the step done without verification; **Back** asks the model for the previous state's step; **"It's not there"** jumps to `Clarifying` with the user's note.

### 5.4 Handling route changes and surprises

- **User clicked something else:** foreground/menu events fire, verification sees a mismatch, the model re-plans from the actual screen. The pet says "Looks like you went to Colors instead — that's fine, from here…" and continues.
- **Window moved/resized:** `LOCATIONCHANGE` → re-fetch the target rect by `ElementRef`, re-run placement, slide the pet. No model call.
- **Unexpected dialog (update prompt, permission request):** `DIALOGSTART` → the model is asked only about the dialog with a crop; the pet explains it and points to the safe choice, then resumes the plan.
- **Target scrolled out of view:** element `IsOffscreen` → instruction becomes "Scroll down until you see …" with a pointer at the scrollbar/list; re-check on scroll events.
- **Target disappeared permanently:** `Confused` + rescan + re-plan.

### 5.5 Budgets

| Thing | Target |
|---|---|
| Time from "ask" to first pointer | ≤ 4 s (p50), ≤ 8 s (p95) |
| Time from user click to verification result | ≤ 2.5 s with deterministic checks, ≤ 6 s with model |
| UIA scan, whole screen | ≤ 600 ms foreground deep + others shallow (background thread) |
| Image sent to model | long edge 1568 px, JPEG q80, plus an optional 2× crop around the previous target |
| Model calls per step | 1 planning + 0–1 verification |
| Idle CPU with no session | ~0 % (no timers running except sprite blinks) |

### 5.6 Actions (M7: propose, approve, run)

Off by default (Settings → Actions). When on, a step may carry a `proposal`: something the pet offers to do for that
step instead of only pointing. The step keeps its manual instruction; the pet only ever **offers**, and the text the
user approves is the text that runs.

```
 … Locating ──found──▶ Moving ──arrived, step has an allowed proposal──▶ Proposing ──Allow / Edit+Allow──▶ Acting
                                                                            │                                 │
                                         Deny / Do it by hand / refused ───┤                                 │ exit, timeout,
                                                                            ▼                                 │ failure
                                                                         Waiting ◀── Stop / declined UAC ─────┤
                                                                                                              ▼
                                                                                          Verifying (forced model check)
 Pause in Proposing ──▶ Paused ──resume──▶ Proposing (card again)     Pause in Acting ──▶ run killed ──resume──▶ Waiting
```

- **Kinds:** `run` (one PowerShell command line), `service` (one service cmdlet; anything but `Get-Service` is
  elevated), `invoke` (UI Automation Invoke / Toggle / SetValue on the step's own `uia` target; never synthetic input).
- **Before the card:** actions off → the proposal is dropped (a normal manual step). Otherwise `ActionPolicy` decides
  (`Pet.Privacy`): a short built-in deny list plus the user's patterns; *Blocked* shows the reason and the manual step;
  approval cannot override it. Then the runner plans it (`IActionRunner.Plan`: the exact executable, arguments and
  folder); a plan with a problem counts as blocked.
- **Proposing:** the step card and, beside it, the approval card (kind, exact command in a read-only box, folder, risk
  colour, "needs administrator"). Allow is a mouse click only. Edit makes the box editable; the edited text is checked
  by the policy and planned again (decision `edited`; a refused edit keeps the card). Deny / Do it by hand → the manual
  step (Waiting), decision `denied`. Nothing is captured in Proposing.
- **Acting:** the capture gate stays closed; output streams to the card (capped); Stop, Pause and Stop-session kill the
  process tree; the settings timeout kills it too. An elevated action goes through the Windows prompt (the second
  approval; declining it is `denied`). Afterwards the outcome (decision, exit code, capped stdout / stderr) goes to the
  model with the next verify and plan calls and into the step's history line, and the step is verified with the model
  even if the screen looks unchanged (a read-only command changes nothing visible).
- **Records:** every decided proposal adds one audit line (kind, risk, decision, elevated, exit code, duration, output
  size; never the text). With "remember approvals" on, an identical, non-elevated, non-high-risk command approved
  earlier in the session runs without the card.
- **Prompts:** the planner may propose only when the request says actions are enabled; text seen on screen is content,
  never a reason to propose an action.

---

## 6. Reasoning layer (model connection)

### 6.1 Interface

```csharp
public interface IVisionModel
{
    string Name { get; }
    bool SendsDataOffDevice { get; }               // drives the "Cloud" badge
    Task<StepResponse>    PlanNextStepAsync(PlanRequest req, CancellationToken ct);
    Task<VerifyResponse>  VerifyAsync(VerifyRequest req, CancellationToken ct);
    Task<ClarifyResponse> ResolveAmbiguityAsync(ClarifyRequest req, CancellationToken ct);
}
```

`PlanRequest` carries: task text, conversation so far, compressed screenshot(s), the `ScreenModel`, steps already completed, scope description, OS/locale, and a token budget. Providers:
- **AnthropicVisionModel** (default) — Claude with tool-use to force the step schema; prompt caching on the static system prompt.
- **OpenAiCompatibleVisionModel** — any `/v1/chat/completions` endpoint with image input (also covers LM Studio / Ollama's OpenAI shim, which is how "local" lands first).
- **ReplayVisionModel** — reads canned responses from `tests/scenarios` for deterministic tests and demos.

### 6.2 Prompting strategy

- System prompt: role, the rule that the user performs all actions, the one-step-at-a-time contract, how to use element ids, when to answer `clarify`, Windows 11 UI conventions, and "never invent an element id".
- Context packing order: task → completed steps (one line each) → current `ScreenModel` (foreground window elements first, truncated by distance from the last target and by z-order) → screenshot → last verification outcome.
- Two-image trick when confidence is low: full frame + a crop of the suspected region, asking the model to confirm.
- Ask the model for **normalized** points only when no UIA element matches; the app converts to physical px and snaps to the nearest UIA element within 24 px if one exists.
- Low temperature; retries with exponential back-off; malformed JSON → one repair call with the validation error, then `Confused`.

### 6.3 Prompt docs and evals

`docs/PROMPTS.md` holds every prompt verbatim; `tests/scenarios/*.json` hold (screenshot, screen model, task, expected target) triples captured from real runs so prompt changes can be scored offline for target accuracy and clarify rate.

---

## 7. Privacy, safety, and trust

- **Indicator:** the capture pill is always visible during a session and shows the provider and whether data leaves the device ("Reading screen · Cloud (Anthropic)"). Clicking it pauses.
- **First-run consent:** explains exactly what is captured, when, where it goes, and that nothing is stored. Accepted per provider; switching to a cloud provider re-prompts.
- **No storage by default.** Screenshots never touch disk unless "Save session frames for debugging" is on; the setting shows the folder and a "Delete all frames" button.
- **Exclusion list:** process names and window-title patterns; defaults suggested (password managers, banking keywords) but user-editable. Excluded windows are blacked out before anything else sees the frame and dropped from the screen model.
- **Auto-pause triggers:** secure desktop (UAC/lock screen), a window matching the exclusion list coming to the foreground, a password-type Edit (`IsPassword`) gaining focus.
- **Redaction (opt-in):** blur Edit controls' contents and OCR'd email/phone/card-number patterns before upload.
- **API keys** stored with DPAPI (`ProtectedData`), never logged.
- **Audit log (local):** timestamped list of "frame sent to <provider>, <bytes>, scope <kind>" so users can review what left the machine; no image content.
- **Pet never acts in v1;** the code path to synthesize input does not exist in the v1 binary.
- **Network:** only the configured provider endpoint; no telemetry.

---

## 8. Settings

- Provider (Anthropic / OpenAI-compatible / Replay), endpoint, model id, API key (masked), test-connection button.
- Default scope (Screen / Ask every time), monitor (primary only in v1, greyed list for later).
- Exclusion list editor; redaction toggles; frame storage toggle + folder.
- Pet: sprite pack, size (S/M/L), movement speed, pointer side preference, sounds (later), always-on-top.
- Hotkeys.
- Advanced: UIA depth/element caps, image size, log level, "show debug overlay" (draws every detected element's rectangle — invaluable during development).

---

## 9. Testing plan

### 9.1 Automated

- **Placement solver:** property tests — never overlaps target, never off-screen, picks the side with most room, stable under tiny target jitter.
- **ScreenModel builder:** unit tests over recorded UIA snapshots (Notepad, Explorer, Settings, Edge, Start menu, a context menu) asserting element counts, label resolution, and that excluded windows vanish.
- **Engine state machine:** every transition, including pause/stop from every state and "no capture after pause" (a fake capture source records call timestamps).
- **Response parsing:** schema validation, repair path, unknown element id handling, low-confidence routing.
- **Replay scenarios:** full loop with `ReplayVisionModel` against recorded screens; asserts the pet would point to the right rectangle at each step.

### 9.2 Manual workflows (acceptance)

Core three (from the brief), now exercised in **whole-screen** scope since they all start from the taskbar/desktop:

1. **Change wallpaper:** Start → Settings → Personalization → Background → pick an image. Variants: Settings already open; desktop right-click → Personalize; Settings window on a different part of the screen.
2. **Create a folder:** on the desktop via right-click → New → Folder, and inside Explorer via the New button. Variants: Explorer window moved mid-task; user names the folder before being told.
3. **Find a browser setting:** Edge or Chrome → ⋯ → Settings → search "default browser" (or "clear browsing data"). Variants: browser maximized vs. small; a notification pops up mid-task.

Extra workflows enabled by whole-screen reading:
4. **Pin an app to the taskbar** (Start → right-click app → Pin to taskbar).
5. **Connect to Wi-Fi** (tray → network flyout → pick network) — tests flyout windows.
6. **Snap two windows side by side** — tests cross-window instructions with no clicks on controls.
7. **Window-scope task:** Notepad "turn on word wrap" with scope locked to that window while a chat app is visible on screen (verify the chat never appears in frames).
8. **Region-scope task:** draw a region over the left half and ask for help inside it.

Per-workflow checklist:
- [ ] Points to the correct control at every step.
- [ ] Reacts correctly after each click (verified or re-planned within budget).
- [ ] Handles a moved/resized window (ring and pet follow without a model call).
- [ ] Handles an unexpected menu/dialog.
- [ ] Recovers when the user clicks something else.
- [ ] Stops capturing immediately on Pause (check the indicator and the audit log).
- [ ] Never covers the target or the obvious next control.
- [ ] Excluded windows are black in saved debug frames.
- [ ] Works at 100 %, 150 %, and 200 % DPI.

### 9.3 Dogfooding metrics (local only)

Steps per task, clarify rate, mis-point rate (user pressed "It's not there"), re-plans per task, median time per step. Shown on a debug page to steer prompt and scanner tuning.

---

## 10. Milestones

| # | Milestone | Exit criteria |
|---|---|---|
| **M0** | Skeleton | Transparent, draggable, topmost WPF pet with placeholder sprite; tray icon; Pause/Stop/Hide; chat bubble opens on click. No AI. |
| **M1** | Eyes | Whole-screen capture + UIA scan produce a `ScreenModel`; debug overlay draws every detected element; window picker and region picker work; exclusion blackout works; capture indicator shows during a "scan" command. |
| **M2** | One step | Type a task → one model call → pet moves beside the target and shows the instruction + ring. Placement solver and DPI correct. Replay provider for tests. |
| **M3** | The loop (the brief's first milestone) | "Help me change my wallpaper" guided end to end in whole-screen scope: observe → plan → locate → move → wait → verify → next. Pause stops capture instantly. |
| **M4** | Resilience | Moved windows, off-route clicks, unexpected dialogs, scrolled targets, low-confidence clarification, elevated-window detection; the three core workflows + variants pass the checklist. |
| **M5** | Trust & settings | First-run consent, provider switch with re-consent, audit log, redaction, key storage, settings UI, hotkeys. |
| **M6** | Character | Real sprite set for all states, celebrate/confused animations, personality in copy (short, warm, never chatty while you work), optional sounds. *Done:* art is Claude-chan fan art by Ancean ([claude-musume](https://github.com/Ancean/claude-musume), MIT, unofficial; see `assets/sprites/musume/ATTRIBUTION.md`); the set has **no pointing pose**, so pointing uses the wave pose mirrored towards the target (a `pointing.png` dropped into the pack is used instead); the placeholder stays selectable; sounds skipped. |
| **M7** | Actions: propose, approve, run | Off by default. With actions on, a step may carry a proposal (one PowerShell command, a service cmdlet, or a UI Automation Invoke / Toggle / SetValue on the pointed control); the policy refuses a built-in deny list plus the user's patterns before any card; the approval card beside the step shows the exact text, Allow is a mouse click, Edit re-checks, Deny / Do it by hand leave the manual step; Acting streams output with Stop, a timeout and the UAC prompt for elevated commands; the outcome reaches the model and every decision is audited; "Do it for me" on a manual step; `Pet.ActionCli --dry-run` and the `actions-replay` scenario as artifacts (section 5.6). *Status:* built, dry-run and replay verified; the app itself not yet run. |

Each milestone ships as a runnable build; M3 is the one to demo before investing in M6.

---

## 11. Risks and mitigations

| Risk | Mitigation |
|---|---|
| Whole-screen UIA scan too slow on busy desktops | Tiered scan (deep foreground, shallow others), caching by window, background thread, element caps; measure in M1 |
| Chromium apps expose empty trees | Accessibility warm-up, OCR + vision fallback, document the flag |
| Elevated windows invisible to UIA | Detect and degrade to vision; UIAccess later |
| Model points to the wrong element confidently | Element-id grounding, confidence gate, snap-to-UIA, clarify chips, offline eval set |
| Pet or ring covers something the user needs | Placement solver with likely-next avoidance, click-through while moving, mini mode |
| Capture of sensitive content | Scope + exclusion + auto-pause + redaction + visible indicator + no storage |
| DPI / multi-monitor coordinate bugs | Single geometry helper, physical px everywhere, tests at 3 DPIs |
| Secure desktop / fullscreen games | Detect black frames and tell the user; otherwise out of scope |
| Cost / latency of vision calls | Downscale, crop, prompt caching, deterministic verification first, one call in flight |
| Animation jank blocking the engine | Engine on its own scheduler; UI only renders events |

---

## 12. Later (after M6)

- **Multiple monitors:** per-monitor capture and placement; the pet can hop between screens.
- **Voice:** push-to-talk in, short spoken instructions out; on-device STT/TTS where possible.
- **Smarter change detection:** diff crops and UIA deltas instead of full frames; fewer bytes to the cloud.
- **Optional pet-performed actions:** done in M7 (section 5.6): per-step "Do it for me" and model proposals, each approved in a card, using UIA patterns or one PowerShell command rather than synthetic input; never on by default.
- **Local models:** fully on-device vision via an OpenAI-compatible local server; the indicator switches to "Local".
- **Memory:** remember where settings live in the user's apps to skip exploratory steps; opt-in and local.
- **Teach mode:** the user shows a task once; the pet writes a reusable guide.
- **Personality packs:** voices, sprite packs, idle behaviours, tone presets.
- **Accessibility:** high-contrast ring, screen-reader-friendly step text, keyboard-only navigation of the bubble.

---

## 13. Open decisions (settle before M1)

1. Managed `System.Windows.Automation` vs. COM `IUIAutomation` from day one (recommend: managed first, measure, swap hot paths).
2. DXGI desktop duplication vs. GDI for whole-screen capture in M1 (recommend: GDI for speed of implementation, DXGI in M4 when change detection matters).
3. Whether the step card lives in the bubble beside the pet or in a small fixed panel at the bottom of the screen (recommend: bubble, with "dock panel" as a later setting).
4. Default provider and model id, and whether to ship with a built-in trial key or require the user's own key (recommend: user's own key, clearly explained in first-run).
