# Privacy

Stub. The full policy lands with M5 (see `PLAN.md` section 7).

What is true today (M0):

- The app captures nothing. There is no screen capture, UI Automation, or network code in the binary yet.
- The capture indicator is wired to the session state so its behaviour can be checked before capture exists: it shows "Reading screen · Cloud" while a session is Active, "Paused" while paused, and is hidden when Idle.
- Every pet window (pet, chat bubble, indicator) is marked `WDA_EXCLUDEFROMCAPTURE`, so future screenshots never contain the pet.
- Local state: `%LOCALAPPDATA%\aihelper\config.json` holds the pet position and the click-through toggle. Nothing else is written.
