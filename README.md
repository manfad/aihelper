# aihelper

A Windows desktop pet that guides you through tasks on your actual screen. Click the pet, ask for help, and it moves beside the next control with a short instruction. You perform every click; the pet observes, explains, points, and verifies.

- Stack: .NET 8, C#, WPF, Windows UI Automation, vision-capable AI model behind a replaceable interface.
- Plan and architecture: [docs/PLAN.md](docs/PLAN.md).
- Privacy: the screen is captured only during an active guidance session, a visible indicator shows when capture is on, and nothing is stored to disk by default.

## Build

```
dotnet build
dotnet run --project src/Pet.App
```
