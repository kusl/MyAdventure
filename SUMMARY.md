# Change summary: auto play

## New

- 🤖 **AUTO** toggle in the bottom bar. While on, the game plays itself every 250 ms: prestige when it at least doubles income, otherwise the purchase with the lowest wait + payback time, and ▶ RUN on idle businesses. A status line shows the next goal and its ETA. See README › Auto play.
- `AutoPlayStrategy` (pure decisions) and `AutoPlayer` (cadence, telemetry) in Core. The balance bot now drives `AutoPlayStrategy`, so the balance tests pin auto play's pacing. Output of the bot is unchanged.
- `IKeepAwake`: Android keeps the screen on, desktop inhibits system sleep, only while auto is on. No background service and no notification permission.
- Metrics: `autoplay.actions` counter (`kind`: start, buy, manager, prestige) on meter `MyAdventure.AutoPlay`.

## Changed

- Bottom bar wraps instead of overflowing and shows icons only below 760 px, with 44×40 touch targets, tooltips and automation names.
- `NumberFormatter.FormatDuration` replaces the private formatter in `BusinessViewModel` (invariant culture).
- Local test command matches CI: `dotnet test --test-modules "tests/*/bin/Debug/net11.0/*.Tests.dll"`. Plain `dotnet test` on SDK 11.0.100 runs device selection for the Android head and stops with "multiple devices are available" when more than one device is attached, before any test runs.

## Apply

No files to delete. Extract the archive over the repo root, then:

```bash
dotnet build
dotnet test --test-modules "tests/*/bin/Debug/net11.0/*.Tests.dll"
```
