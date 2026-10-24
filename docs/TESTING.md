# Testing

See `PLAN.md` section 9 for the full plan.

- `tests/Pet.Engine.Tests`, `tests/Pet.Perception.Tests`, `tests/Pet.Reasoning.Tests`: xUnit projects, still empty.
- `tests/scenarios/`: recorded screen models for offline replays (from M2).
- The preferred mechanism for complex features is an end-to-end run that leaves a repeatable artifact, not
  per-class unit tests. For M1 that artifact comes from `tools/Pet.ScanCli`.

Build (the typecheck; zero warnings, warnings are errors): `dotnet build DesktopPet.sln`
Run tests: `dotnet test DesktopPet.sln`

## M1: Pet.ScanCli (the E2E artifact)

`Pet.ScanCli` runs the whole M1 pipeline once — top-level enumeration, tiered UI Automation scan, scope and
exclusion filtering, GDI capture, blackout — through a one-shot `CaptureGate` permit, and writes:

- `model.json` — the filtered screen model (indented; the summary reports the compact size),
- `frame.png` — the captured scope area after blackout,
- `summary.txt` — one line: scope, window and element counts, scan and capture ms, JSON bytes, excluded and
  redacted counts, timed-out / truncated / UIA-unavailable windows, frame size.

It captures your screen, so run it only when you mean to. Write into the git-ignored `frames\` folder (or
outside the repo); captured frames must never be committed.

```
dotnet run --project tools/Pet.ScanCli -- --screen --out frames\scan-screen
dotnet run --project tools/Pet.ScanCli -- --window "Settings" --out frames\scan-settings
dotnet run --project tools/Pet.ScanCli -- --region 0,0,1280,720 --out frames\scan-region
dotnet run --project tools/Pet.ScanCli -- --screen --delay 5 --out frames\scan-menu   # open a context menu meanwhile
```

What to check in the artifact:

- `frame.png` and the rectangles in `model.json` line up (open the PNG and compare a few element rects; both are
  physical pixels relative to the screen, the frame starts at `area[0], area[1]`).
- Excluded windows are black in `frame.png` and absent from `model.json`; the pet's windows never appear.
- `scanMs` stays around the plan budget (≤ 600 ms for a typical screen); windows marked `timedOut`,
  `truncated` or `uiaUnavailable` are expected only for hung, very large or elevated apps.
- Running it twice on an unchanged screen gives the same element `id`s.

## M1 manual checklist (Pet.App)

Run `dotnet run --project src/Pet.App`. Debug tools live in the pet's right-click menu and the tray menu:
"Scan now (debug)", "Debug overlay", "Save debug frames". In the bubble, `/scan` scans now and `/scan 5` waits
five seconds first (time to open a menu).

Debug overlay accuracy — scan each and check that element rectangles sit on the real controls, the labels are
sensible, the foreground window has the orange outline, and the legend is readable:

- [ ] Settings (Personalization page)
- [ ] File Explorer (a folder with files; ribbon / command bar)
- [ ] Edge (a normal page; first scan after launch may need a second try while Chromium builds its tree)
- [ ] Start menu (`/scan 3`, then open Start)
- [ ] A context menu (`/scan 3`, then right-click the desktop or a file)
- [ ] Move a scanned window: its outline and elements follow; close it: they vanish.

Scope:

- [ ] The bubble shows "Watching [Screen ▾]"; the menu offers Screen / Pick window… / Draw region….
- [ ] Pick window: the screen dims, the window under the cursor is highlighted with its title, click selects,
      Esc and right-click cancel; the toggle then reads "Window: <title>". A scan only covers that window, and a
      window overlapping it is black in the saved frame.
- [ ] Draw region: drag shows a live size readout; release or Enter commits; Esc / right-click cancel;
      anything under 32 × 32 px is refused. A scan only covers the region.
- [ ] Closing a picked window and scanning resets the scope to Screen with a message.

Privacy:

- [ ] The indicator shows "Reading screen · Local (debug scan)" only while a scan runs (not during the
      `/scan N` countdown) and disappears afterwards when no session is active.
- [ ] Pause, Stop, Hide, or clicking the indicator during `/scan 5` or a running scan cancels it ("Scan
      cancelled") and clears the overlay.
- [ ] With "Save debug frames" off, `%LOCALAPPDATA%\aihelper\frames` gains nothing. Turn it on: each scan adds
      `frame-*.png` and `model-*.json`; "Open frames folder" and "Delete all frames" appear and work.
- [ ] Exclusion blackout: open a window whose title contains "password" (e.g. a Notepad file named
      `password.txt`), scan with frames on: it is black in the PNG and missing from the JSON.
- [ ] The pet, bubble and indicator never appear in saved frames.

DPI:

- [ ] Repeat a Settings scan and both pickers at 100 %, 150 % and 200 % scaling: rectangles stay aligned.

The M0 checklist below still applies.

## M0 manual checks

M0 is verified by `dotnet build DesktopPet.sln` (zero warnings, warnings are errors) plus a manual run
(`dotnet run --project src/Pet.App`). Window flags chosen in M0:

| Window | Activation | Notes |
|---|---|---|
| Pet | `WS_EX_NOACTIVATE` + `WS_EX_TOOLWINDOW` | Clicking or dragging never takes focus from the user's app. Its context menu works with the mouse; keyboard navigation of that menu is not expected. |
| Chat bubble | activates | Needs focus for typing; opened by a click on the pet, so the process is allowed to take the foreground. |
| Capture indicator | `WS_EX_NOACTIVATE` + `WS_EX_TOOLWINDOW` | Click pauses without stealing focus. |
| Debug overlay (M1) | `WS_EX_TRANSPARENT` + `WS_EX_NOACTIVATE` + `WS_EX_TOOLWINDOW` | Full monitor, click-through. |
| Picker overlay (M1) | activates, `WS_EX_TOOLWINDOW` | Full monitor, takes mouse and keyboard until a pick or cancel. |

All of them use `WDA_EXCLUDEFROMCAPTURE`; check with Snipping Tool that none of them appear in a screenshot.

Checklist:

- [ ] Pet appears bottom-right of the primary work area on first run; drag it, quit, relaunch: it returns to the drop spot (clamped on-screen).
- [ ] Left click toggles the bubble; bubble flips left/above near screen edges and follows the pet while dragging.
- [ ] Typing and Enter (or Send) shows the "not connected" reply, the pet thinks for 1.5 s, and the indicator shows "Reading screen · Cloud".
- [ ] Pause (menu, bubble, or clicking the indicator) shows "Paused" and the sleeping pose; Stop hides the indicator and returns to Idle.
- [ ] Hide collapses to the tray; tray "Show pet" or a left click on the tray icon brings it back.
- [ ] Click-through: clicks pass through the pet; holding Ctrl allows drag and right-click.
- [ ] A full-screen video or game on the pet's monitor hides the pet; it returns afterwards.
- [ ] A second launch does not start another pet and shows the existing one.
- [ ] Works at 100 %, 150 % and 200 % scaling.
