# Testing

Stub. See `PLAN.md` section 9 for the full plan.

- `tests/Pet.Engine.Tests`, `tests/Pet.Perception.Tests`, `tests/Pet.Reasoning.Tests`: xUnit projects, intentionally empty in M0.
- `tests/scenarios/`: recorded UIA snapshots and screenshots for offline replays (from M1/M2).
- Preferred mechanism for complex features is end-to-end scenario replay (`ReplayVisionModel`), not per-class unit tests.

Run: `dotnet test DesktopPet.sln`

## M0 manual checks

M0 is verified by `dotnet build DesktopPet.sln` (zero warnings, warnings are errors) plus a manual run
(`dotnet run --project src/Pet.App`). Window flags chosen in M0:

| Window | Activation | Notes |
|---|---|---|
| Pet | `WS_EX_NOACTIVATE` + `WS_EX_TOOLWINDOW` | Clicking or dragging never takes focus from the user's app. Its context menu works with the mouse; keyboard navigation of that menu is not expected. |
| Chat bubble | activates | Needs focus for typing; opened by a click on the pet, so the process is allowed to take the foreground. |
| Capture indicator | `WS_EX_NOACTIVATE` + `WS_EX_TOOLWINDOW` | Click pauses without stealing focus. |

All three use `WDA_EXCLUDEFROMCAPTURE`; check with Snipping Tool that none of them appear in a screenshot.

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
