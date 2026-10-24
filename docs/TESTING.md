# Testing

Stub. See `PLAN.md` section 9 for the full plan.

- `tests/Pet.Engine.Tests`, `tests/Pet.Perception.Tests`, `tests/Pet.Reasoning.Tests`: xUnit projects, intentionally empty in M0.
- `tests/scenarios/`: recorded UIA snapshots and screenshots for offline replays (from M1/M2).
- Preferred mechanism for complex features is end-to-end scenario replay (`ReplayVisionModel`), not per-class unit tests.

Run: `dotnet test DesktopPet.sln`

M0 verification is `dotnet build DesktopPet.sln` with zero warnings plus a manual run of the pet.
