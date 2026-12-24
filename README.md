# AffinitySimHub

[![Buy Me a Coffee](https://img.shields.io/badge/Buy%20me%20a%20coffee-support-5F7FFF?logo=buymeacoffee&logoColor=white)](https://www.buymeacoffee.com/mnapoleon)

`Affinity` is a SimHub plugin for tracking cumulative driving distance and driving time across multiple racing sims.

It keeps long-lived totals by:

- game
- car
- track

The plugin is aimed at a simple question: "What have I actually driven over time?" Instead of focusing on single-session lap stats, Affinity persists all-time usage totals and turns them into a browsable summary inside SimHub.

## What It Does

Affinity currently:

- tracks cumulative distance
- tracks cumulative driving time
- groups totals by `game / car / track`
- ranks games by distance or time on the Affinity tab
- shows per-game track and car breakdowns
- supports both kilometers and miles in the UI
- writes optional per-game telemetry debug logs

Affinity defaults to the distance overlays' lime green (`#C2FB57`) for the active tab, track highlights, and charts. Lavender (`#C4ADFF`) highlights cars. The theme applies only to Affinity.

The current SimHub UI includes:

- an all-time distance, time, and game count header
- a game explorer with period totals, share of driving, and ranked track and car combinations
- Driving Patterns with observations, charts, and previous-period comparisons
- one Period selector for the Affinity game explorer and Driving Patterns
- a Games tab with a game dropdown beside the logo and all-time totals
- the selected game's top three tracks and cars by all-time distance
- a track and car explorer for the selected game
- per-game period, sort, and top-count filters with a clear action

## Dashboard and overlay distance

### Affinity Distance overlays

**Affinity Distance** shows the active game, car, and track names with all three distance totals.

![Affinity Distance overlay with sample values](DashTemplates/Affinity%20Distance/Affinity%20Distance.djson.png)

**Affinity Distance Slim** fits the same totals into one row at one-third the height. **Combo** covers the current car and layout, **Car** covers all tracks, and **Track** covers all cars in the active game.

![Affinity Distance Slim overlay with sample values](DashTemplates/Affinity%20Distance%20Slim/Affinity%20Distance%20Slim.djson.png)

Both templates install with the [release or beta ZIP](#verify-and-install-a-release). In SimHub, enable Affinity, open **Dash Studio → Overlays**, and add either template to a new or existing layout. Position the overlay and save the layout. **Distance units** defaults to kilometers and can be switched to miles independently of the plugin display settings.

For a manual template update, close SimHub and copy the complete [Affinity Distance](DashTemplates/Affinity%20Distance) or [Affinity Distance Slim](DashTemplates/Affinity%20Distance%20Slim) folder into the SimHub `DashTemplates` directory. Keep the artwork and metadata files alongside each `.djson` file.

### Custom dashboards

In SimHub Dash Studio, search for `AffinityPlugin` in the property picker or paste one of these NCalc expressions into a text binding. All totals are scoped to the active game.

| Distance | Kilometers | Miles |
| --- | --- | --- |
| Current car on this track layout, all sessions | `[AffinityPlugin.Affinity.ComboDistanceKm]` | `[AffinityPlugin.Affinity.ComboDistanceMiles]` |
| Current car across all tracks | `[AffinityPlugin.Affinity.CarDistanceKm]` | `[AffinityPlugin.Affinity.CarDistanceMiles]` |
| Current track layout across all cars | `[AffinityPlugin.Affinity.TrackDistanceKm]` | `[AffinityPlugin.Affinity.TrackDistanceMiles]` |
| Current session only | `[AffinityPlugin.Affinity.SessionDistanceKm]` | `[AffinityPlugin.Affinity.SessionDistanceMiles]` |

For example, `round([AffinityPlugin.Affinity.ComboDistanceKm], 2)` rounds the total to two decimal places. Use `[AffinityPlugin.Affinity.GameName]`, `[AffinityPlugin.Affinity.TrackName]`, and `[AffinityPlugin.Affinity.CarModel]` to label the distance.

The combo, car, and track totals include saved distance and live progress. They follow game, layout, and car changes automatically and return zero when tracking is inactive. Both units are available regardless of Affinity's display settings or period filters. Existing `CurrentContextDistanceKm` and `CurrentContextDistanceMiles` bindings continue to work.

## Supported Games

The plugin currently recognizes:

- Assetto Corsa
- Assetto Corsa Competizione
- Assetto Corsa EVO
- Automobilista 2
- iRacing
- Le Mans Ultimate
- Project Motor Racing
- rFactor 2
- RaceRoom Racing Experience
- Richard Burns Rally (RallySimFans)

These ten entries are the concrete profiles in `AffinityGameProfileRegistry.SupportedProfiles`, which is the supported-game catalog used by runtime tracking, settings, debug logging, logos, and summary display. Matching is alphanumeric and case-insensitive. Runtime aliases include `R3E` and `RRRE` for RaceRoom; LMU runtime telemetry must resolve as `LMU`, while `Le Mans Ultimate` is retained only as a logo lookup alias.

## How It Works

### High-level flow

At runtime, the plugin follows this loop:

1. SimHub calls `Init()`.
2. Affinity loads settings, persisted totals, and the Assetto Corsa track-name map.
3. SimHub repeatedly calls `DataUpdate()` with live telemetry.
4. Affinity resolves the active `game / car / track` context.
5. It computes session progress, adds only valid forward distance deltas, and accumulates used time.
6. It periodically upserts SQLite session totals, refreshes UI summaries, and writes a rolling database backup when SimHub shuts down cleanly.

The main entry point is [AffinityPlugin.cs](Affinity/AffinityPlugin.cs).

### Data model

Affinity persists data in a nested structure:

- `AffinityDatabase`
- `GameBucket`
- `CarBucket`
- `TrackBucket`

The effective bucket key is:

- `gameName | carModel | trackNameWithConfig`

Each `TrackBucket` stores:

- raw game name
- car model
- track name
- track name with config/variation
- cumulative distance in meters
- cumulative used time in seconds
- created timestamp
- last updated timestamp

These models live in [AffinityDatabase.cs](Affinity/AffinityDatabase.cs).

Profiles do not canonicalize persistence identities. The telemetry-provided `GameName`, `CarModel`, `TrackName`, and `TrackNameWithConfig` values, after the existing missing-value fallback and trimming, continue to define storage buckets and context keys. Profile settings keys, display names, and mapped track labels are routing or presentation metadata only.

### Distance tracking

Affinity does not blindly trust one telemetry source for every game. The resolved profile selects the distance mode for each session; the plugin establishes the origin and then adds only accepted positive forward deltas to the active bucket.

The distance engine retains support for these internal session sources:

- `Derived`
- `SessionOdoMeters`
- `SessionOdoKilometers`
- `ProfileCounter`

AC EVO uses raw `Graphics.current_km` when a valid reading is available at session start, including zero. Affinity accumulates positive changes in the counter and re-anchors after a decrease, so garage returns and session restarts do not erase previously recorded distance. Missing or invalid samples during a counter-based session cause a new baseline on the next valid sample; distance during that gap is not estimated. If the counter is unavailable at session start, that session uses stateful derived distance instead. The source does not switch mid-session, avoiding double counting. Replays remain subject to the normal replay filter.

Richard Burns Rally uses SimHub's metric `StintOdo` as a profile counter, so reverse movement and unfinished attempts count without interpreting a stage restart as a circuit lap. Invalid counter readings suspend tracking until a fresh baseline is available. Live RSF validation confirmed cumulative mileage across a relaunch and a completed 6.2 km stage that recorded approximately 6.50 km of driving. This supports the distance units; it is not a precision calibration.

Other shipped supported profiles select stateful derived distance. Affinity integrates forward track-position movement across line wraps and applies profile decisions for simulator-specific anomalies instead of relying on raw `SessionOdo`.

Shipped stateful derived distance is based on successive positions within the lap. The lap-derived formula remains available to the engine for RaceRoom's guarded floor and diagnostic/source calculations. RaceRoom garage departures establish a new segment baseline without inheriting completed-lap distance. On Nordschleife-NLS, a shortcut-driven counter jump that materially outruns observed position movement disables the counter floor for that segment while normal position movement continues to count.

RaceRoom debug logging also records a speed-based estimate guarded by raw `Player.GameSimulationTicks`. It is diagnostic only: repeated/frozen frames, backward or reset tick sequences, pause, replay, garage state, invalid speed, and long gaps cannot bridge the estimate across stale telemetry. Raw `SessionOdo` and its converted values remain diagnostics until live comparisons establish their units and reset behavior.

Important protections in the runtime logic include:

- ignoring negative resets instead of subtracting from totals
- handling lap-wrap transitions
- ignoring transient zero drops in iRacing
- guarding against false wrap behavior near the line in rFactor 2
- handling startup snaps and session restarts

The detailed distance and time rules are documented in [Affinity-distance-counting.md](Affinity-distance-counting.md).

### Game profiles

Each supported simulator has an `IAffinityGameProfile`. A profile owns immutable game-specific policy: runtime and logo aliases; settings key, display name, and logo filename; track and circuit display rules; telemetry eligibility and replay exceptions; structural distance capabilities; and anomaly decisions. `AffinityGameProfileBase` supplies the shared defaults, including stateful derived distance and the call into `AffinityReplayDetector` for the replay probes that Affinity actually implements.

`AffinityPlugin` remains the lifecycle and orchestration boundary. It owns mutable session and distance state, the AMS2 runtime participant state lifetime and reset, persistence, logging and file I/O, published SimHub properties, WPF/UI refresh, and session finalization/reset. Profiles receive snapshot contexts and return classifications or decisions; the AMS2 rule may learn the player index through the plugin-owned runtime state supplied in that context, but the state and its lifetime remain plugin-owned. Profiles do not perform storage, logging, file, or UI work. The Assetto Corsa track map is likewise loaded by the plugin and passed to the classic Assetto Corsa profile for display lookup.

Resolution is total: null, blank, and unknown game names return an unsupported fallback profile. The fallback participates only in shared replay classification; otherwise `DataUpdate()` reports the game as unsupported and does not start distance or time tracking. It is not a generic-support path for arbitrary simulators.

### Time tracking

Used time is inferred from telemetry cadence, not from file timestamps.

On each valid update:

- the plugin measures elapsed wall-clock time since the previous telemetry sample
- ignores very large gaps that look like pauses or missing telemetry
- adds the elapsed time to the active `TrackBucket`

This keeps time cumulative per `game / car / track` while avoiding huge false jumps after interruptions.

### Summary building

The raw persisted buckets are not bound to the UI directly. Instead, Affinity builds a snapshot view model through [AffinitySummaryBuilder.cs](Affinity/AffinitySummaryBuilder.cs).

That snapshot produces:

- all-games total distance
- all-games total used time
- per-game totals in the Games tab
- per-game top track and top car summaries
- featured cross-game summaries for game, track, and car

This separation is useful because:

- persistence stays simple and storage-oriented
- the UI binds to presentation-ready summary objects
- unit conversion and display formatting happen in one place

### Affinity game explorer

The Affinity header always shows all-time totals. **Period** controls both the game explorer and Driving Patterns. It defaults to **All time** and also offers **This month**, **Last month**, **Last 7 days**, **Last 30 days**, **Last 90 days**, and **This year**. The Games tab keeps independent filters for each game.

**Rank by** orders games and their track and car combinations by distance or driving time. The ring shows the selected game's share of that metric across all games in the chosen period. Each bar below it shows a combination's share within that game.

The explorer keeps the selected game when it is still available. Otherwise it selects the first game in the ranking. **Refresh** reloads period history and driving patterns. Live updates refresh all-time totals without querying session history.

### Driving Patterns

Driving Patterns uses a separate snapshot built from trustworthy finalized session history.

Driving Patterns uses the **Period** selected at the top of the Affinity tab. Sessions belong to a period by their local start time.

- **All time** shows trends from the first eligible session with no previous-period comparison.
- **Last 7 days**, **Last 30 days**, and **Last 90 days** compare with the immediately preceding window of the same length.
- **This month** compares month-to-date with the same portion of last month, capped at the end of that month. **Last month** compares two complete calendar months.
- **This year** compares year-to-date with the equivalent period last year.

**Game share** follows the explorer's **Rank by** setting for the pattern range. **Track share** shows the distance donut for the top three tracks plus Other. Both views reserve the same height so switching between them keeps the charts and observations in place. Weekday bars show the percentage of driving time on each day, with exact durations on hover, the weekend share, and the busiest day.

Up to three observations describe driving habits or changes. The distance, completed-session count, and typical session duration (median) comparison cards each include an eight-bucket sparkline for the selected range.

Patterns need at least five non-legacy finalized sessions in the selected range. Until then, the section explains that more completed sessions are needed. Previous-period comparisons need at least three sessions; otherwise their changes are unavailable while valid current-period patterns still appear. Imported legacy rows are excluded because their migration dates do not represent when the driving happened. Those rows remain part of cumulative totals.

### Track naming

Assetto Corsa track/config identifiers are mapped to friendlier display names using [ac_track_id_map.json](Affinity/ac_track_id_map.json).

That mapping is loaded at startup by the plugin and passed to the classic Assetto Corsa profile. Other profiles own their existing circuit/layout display rules; Assetto Corsa EVO does not use the classic Assetto Corsa map.

### Settings and debug logging

Affinity stores user settings separately from distance data.

Settings currently include:

- distance unit preference
- color theme
- debug logging enabled/disabled
- per-game debug logging toggles

When debug logging is enabled, Affinity writes separate telemetry logs per supported game. This is useful when investigating session resets, lap-wrap behavior, or title-specific telemetry quirks.

AC EVO debug snapshots include raw `Graphics.current_km` and `Graphics.DistanceTraveled`, graphics status and pit/location fields, session state and session identifiers. Assetto Corsa debug snapshots also include `Graphics.DistanceTraveled`. Missing fields are shown as `<missing>`; these raw values are recorded without unit conversion. When derived distance is unavailable, rate-limited `distance-unavailable` snapshots continue to capture these values.

## Repository Layout

Key files and folders:

- [Affinity\Affinity.csproj](Affinity/Affinity.csproj): main SimHub plugin project
- [Affinity\AffinityPlugin.cs](Affinity/AffinityPlugin.cs): plugin runtime, persistence, telemetry handling
- [Affinity\AffinitySummaryBuilder.cs](Affinity/AffinitySummaryBuilder.cs): summary aggregation and UI-facing snapshot creation
- [Affinity\AffinityGameProfiles.cs](Affinity/AffinityGameProfiles.cs): profile contract, shared defaults, normalization, and registry
- [Affinity\AffinityGameProfileImplementations.cs](Affinity/AffinityGameProfileImplementations.cs): the ten supported simulator profiles
- [Affinity\AffinityReplayDetector.cs](Affinity/AffinityReplayDetector.cs): shared reflection-based replay probes
- [Affinity\AffinityDatabase.cs](Affinity/AffinityDatabase.cs): persisted storage and summary models
- [Affinity\AffinitySimHub.xaml](Affinity/AffinitySimHub.xaml): SimHub settings/data UI
- [Affinity\AffinitySimHub.xaml.cs](Affinity/AffinitySimHub.xaml.cs): save/reset/refresh handlers
- [Affinity.Tests](Affinity.Tests): MSTest coverage for summary building, settings, and game logic
- [lib/SimHub](lib/SimHub): committed SimHub reference assemblies used by local builds and GitHub Actions

## Developer Setup

### Prerequisites

Recommended local setup:

- Windows
- .NET SDK with MSBuild support for `net48`
- SimHub installed at `C:\Program Files (x86)\SimHub\` for live plugin deployment

### Open the solution

Use [Affinity.sln](Affinity.sln).

### Build for local validation

For a clean build that does not try to copy into a live SimHub install:

```powershell
dotnet build .\Affinity\Affinity.csproj /p:SimHubInstallPath=C:\does-not-exist
```

### Run tests

```powershell
dotnet test .\Affinity.Tests\Affinity.Tests.csproj /p:SimHubInstallPath=C:\does-not-exist
```

### Live deploy into SimHub

`Affinity.csproj` has a `CopyPluginToSimHub` post-build target that copies every file under `$(TargetDir)` when `SimHubInstallPath` exists. Because the build output includes `ac_track_id_map.json`, a normal build against the default live path also overwrites the installed map. Reserve that broad build/copy path for an explicit request to refresh the map.

For routine deployment, first run the no-deploy build above. Then, from an elevated PowerShell prompt, copy the same six-file runtime manifest validated by the release and beta workflows:

```powershell
$affinityBuildOutput = (Resolve-Path '.\Affinity\bin\Debug\net48').Path
$affinitySimHubInstall = 'C:\Program Files (x86)\SimHub'
$affinityRuntimeFiles = @(
    'Affinity.dll'
    'System.Data.SQLite.dll'
    'x64\SQLite.Interop.dll'
    'x86\SQLite.Interop.dll'
    'PluginsData\Affinity\sqlite-native\x64\SQLite.Interop.dll'
    'PluginsData\Affinity\sqlite-native\x86\SQLite.Interop.dll'
)

foreach ($affinityRuntimeFile in $affinityRuntimeFiles) {
    $affinitySourcePath = Join-Path $affinityBuildOutput $affinityRuntimeFile
    $affinityDestinationPath = Join-Path $affinitySimHubInstall $affinityRuntimeFile
    $affinityDestinationDirectory = Split-Path -Path $affinityDestinationPath -Parent

    if (-not (Test-Path -LiteralPath $affinitySourcePath)) {
        throw "Validated build output is missing: $affinitySourcePath"
    }

    New-Item -ItemType Directory -Path $affinityDestinationDirectory -Force | Out-Null
    Copy-Item -LiteralPath $affinitySourcePath -Destination $affinityDestinationPath -Force
}
```

This manifest updates the plugin and SQLite binaries while deliberately excluding `ac_track_id_map.json`; the installed map remains intact. It also excludes `Affinity.pdb`, which is not part of the release workflow's required runtime payload.

If SimHub is open and a DLL is locked, do not force the copy. Close or restart SimHub, then rerun the explicit copy. Use a normal build with the live `SimHubInstallPath` only when the user explicitly asks to refresh `ac_track_id_map.json` along with the full output.

### Release ZIP

GitHub releases are built by [.github/workflows/release.yml](.github/workflows/release.yml). The release workflow builds the plugin and uploads a ZIP payload plus a matching `.sha256` file as release assets.

Release, beta, and CI use [New-AffinityPackage.ps1](.github/scripts/New-AffinityPackage.ps1) to package the six runtime files and both overlays. Each template includes the `.djson`, `.metadata`, `.ressources`, and two PNG previews. Screen positions are personal, so the package leaves `OverlayLayouts` untouched. It also excludes the track map, settings, and driving history.

### Beta ZIP

Manual beta packages are built by [.github/workflows/beta-package.yml](.github/workflows/beta-package.yml). Run that workflow from the Actions tab, choose the semantic version bump, and download the uploaded artifact to get a ZIP payload plus matching `.sha256` file without creating a tag or GitHub release.

### Verify and install a release

Before extracting the ZIP into your SimHub installation folder, verify its SHA-256 value in PowerShell:

```powershell
Get-FileHash .\Affinity-v0.1.2.zip -Algorithm SHA256
```

Compare the hash with `Affinity-v0.1.2.zip.sha256`. For a beta, unpack the GitHub artifact first and verify the ZIP inside it.

1. Close SimHub. If you customized either bundled template, back it up before upgrading. Extracting the ZIP can replace files with the same names.
2. Extract the ZIP contents directly into the SimHub installation folder, usually `C:\Program Files (x86)\SimHub\`. Preserve the folder structure. `Affinity.dll` should sit beside `SimHubWPF.exe`, with both overlay folders under `DashTemplates\`.
3. Start SimHub and enable Affinity if prompted. Choose an [overlay](#affinity-distance-overlays) in Dash Studio and save your layout.

### Stub-based development and tests

The project builds against committed SimHub reference assemblies under [lib/SimHub](lib/SimHub) so local development and GitHub Actions use the same compile-time SDK surface.

## Runtime Files

During normal SimHub use, the important files are typically:

- settings JSON
- cumulative SQLite distance database and rotating backups
- optional debug logs

Common locations:

- SimHub log: `C:\Program Files (x86)\SimHub\Logs\simhub.txt`
- plugin data: `C:\Program Files (x86)\SimHub\PluginsData\Affinity\`

Affinity resolves its runtime data under `PluginsData\Affinity\` and migrates older Common-based files automatically when they are found. On clean shutdown, it keeps up to five SQLite backups as `Affinity.distance.db.bak.1` through `.bak.5`, where `.bak.1` is the latest backup.

## UI Overview

The plugin uses `IWPFSettingsV2` and a WPF-based settings view.

The plugin has three tabs. **Affinity** shows the overview.

- live tracking status with current game, car, and track context
- current-session and current-context distance totals
- all-time totals and a game explorer with selectable periods
- Driving Patterns observations, game and track shares, and weekday charts
- full-width trend lines below the values and previous-period comparisons for distance, session count, and median session duration

Open **Games** and choose a game from the dropdown in the **All time** banner. The list includes games with recorded history. If two histories share a display name, the dropdown includes their telemetry names to tell them apart.

Below the totals, **Top 3 tracks** and **Top 3 cars** rank the selected game's tracks and cars by all-time distance. Each row shows distance and driving time. The bar under each name shows how much of the game's all-time distance you drove on that track or in that car. Hover anywhere on a row to see the full name and percentage. The total includes entries outside the top three. If you've driven fewer than three tracks or cars, the banner shows the entries available.

Use **Tracks** or **Cars** to explore that game. Period, ranking, search, and result limits only affect the explorer below the banner. Switching games, visiting another tab, or refreshing the data keeps each game's filters and selection during the session. If the selected game disappears, Affinity selects the first available game.

Select a track to see each car's share of the distance or driving time on that track. Select a car to see each track's share of that car's distance or driving time. The bars and percentages follow **Rank by** and use the selected period's full total, including rows hidden by **Top 5** or **Top 10**. **Recently driven** shows dates in place of the bars and percentages.

The Settings tab shows the plugin version and database path in the header. Choose **Kilometers** or **Miles** to refresh the distance displays immediately. Turn on **Log telemetry** to select games in the per-game logging panel. Turning logging off preserves those selections.

Under **Settings → Color theme**, choose **Lime and lavender** or **Classic blue and orange**. The change takes effect immediately. Older settings files use lime and lavender until you choose a theme.

**Save** writes the current preferences and shows the result beside the buttons. **Restore Defaults** saves lime and lavender, selects kilometers, and turns off logging for all games.

The UI implementation lives in [AffinitySimHub.xaml](Affinity/AffinitySimHub.xaml) and [AffinitySimHub.xaml.cs](Affinity/AffinitySimHub.xaml.cs).

## Testing Strategy

The current tests focus on stable logic that benefits from deterministic coverage:

- summary aggregation
- unit conversion for display
- profile aliases, metadata, display rules, telemetry classifications, and distance decisions
- profile routing and source-boundary enforcement
- plugin session, persistence, replay, and distance orchestration
- settings reset behavior

Representative test files:

- [AffinitySummaryBuilderTests.cs](Affinity.Tests/AffinitySummaryBuilderTests.cs)
- [AffinityGameProfileTests.cs](Affinity.Tests/AffinityGameProfileTests.cs)
- [AffinityGameProfileBoundaryTests.cs](Affinity.Tests/AffinityGameProfileBoundaryTests.cs)
- [AffinityPluginDistanceSourceTests.cs](Affinity.Tests/AffinityPluginDistanceSourceTests.cs)
- [AffinityPluginReplayTests.cs](Affinity.Tests/AffinityPluginReplayTests.cs)
- [AffinitySettingsTests.cs](Affinity.Tests/AffinitySettingsTests.cs)

For runtime telemetry debugging, unit tests are complemented by:

- SimHub runtime logs
- persisted SQLite session and summary inspection
- optional Affinity telemetry debug logs

## Documentation Map

This README is the top-level guide. The deeper repo notes are useful when you need implementation detail:

- [Affinity-distance-counting.md](Affinity-distance-counting.md): exact distance and used-time rules, game-specific handling, and UI interpretation
- [simhub-plugin-development-guide.md](simhub-plugin-development-guide.md): SimHub plugin lifecycle, telemetry access, and project structure background
- [simhub-plugin-ui-guide.md](simhub-plugin-ui-guide.md): WPF settings UI patterns and SimHub-specific UI conventions
- [simhub-plugin-data-storage-guide.md](simhub-plugin-data-storage-guide.md): persistence patterns and storage tradeoffs for SimHub plugins
- [simhub-plugin-everything-else.md](simhub-plugin-everything-else.md): packaging, debugging, performance, compatibility, and release considerations

## GitHub Pages

The repository includes a dedicated GitHub Pages site under [site](site).

- The deployment workflow is [.github/workflows/pages.yml](.github/workflows/pages.yml).
- It publishes only `site/`, which keeps the existing internal planning notes under `docs/` out of the public Pages output.
- Future screenshots for the landing page should be added under `site/assets/screenshots/`.

## Contributing Notes

A few repo conventions matter when working here:

- prefer short kebab-case branch names
- use PR titles in the form `<type>: <summary>`
- keep `DataUpdate()` lightweight
- avoid unnecessary file I/O in telemetry hot paths
- update tests when summary logic or persisted shapes change
- extend a concrete `IAffinityGameProfile` for game-specific aliases, metadata, display, telemetry, distance rules, logging identity, and logo behavior; do not add normalized game-name branches to `AffinityPlugin` or `AffinitySummaryBuilder`

When adding a simulator, add one concrete profile to `SupportedProfiles` and cover the complete surface: distinct runtime and logo aliases where needed, settings/debug key, display name, logo filename, telemetry classification, structural distance capabilities, anomaly decisions, track/circuit presentation, and regression tests. Keep thresholds evidence-driven and change them in separate regression-tested work. Preserve raw storage identities unless a separately designed data migration explicitly says otherwise.

The repo-specific working agreement is in [AGENTS.md](AGENTS.md).

## Quick Start

If you only need the shortest path to productive work:

1. Open [Affinity.sln](Affinity.sln).
2. Run `dotnet test .\Affinity.Tests\Affinity.Tests.csproj /p:SimHubInstallPath=C:\does-not-exist`.
3. Run `dotnet build .\Affinity\Affinity.csproj /p:SimHubInstallPath=C:\does-not-exist`.
4. Make your change.
5. Re-run tests and build.
6. Use the explicit map-safe copy workflow above when you want to deploy the plugin locally.
