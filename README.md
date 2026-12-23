# AffinitySimHub

[![Buy Me a Coffee](https://img.shields.io/badge/Buy%20me%20a%20coffee-support-5F7FFF?logo=buymeacoffee&logoColor=white)](https://www.buymeacoffee.com/mnapoleon)

`Affinity` is a SimHub plugin for tracking cumulative driving distance and driving time across multiple racing sims.

Open the [Affinity overview](#driving-patterns) to compare your sims, or use the [Game Explorer walkthrough](#game-explorer) to see which cars you drove at a circuit and where you spent the most time in a car.

## What It Does

- Saves distance and driving time by game, car and track across sessions.
- Shows all-time leaders and recent driving patterns across games.
- Lets you explore each game's history by track layout or car, with search, period filters and rankings.
- Displays kilometers or miles and supports optional telemetry debug logs for each game.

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

These nine entries are the concrete profiles in `AffinityGameProfileRegistry.SupportedProfiles`, which is the supported-game catalog used by runtime tracking, settings, debug logging, logos, and summary display. Matching is alphanumeric and case-insensitive. Runtime aliases include `R3E` and `RRRE` for RaceRoom; LMU runtime telemetry must resolve as `LMU`, while `Le Mans Ultimate` is retained only as a logo lookup alias.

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
- per-game tabs
- per-game track and car summaries for Explorer
- featured cross-game summaries for game, track, and car

This separation is useful because:

- persistence stays simple and storage-oriented
- the UI binds to presentation-ready summary objects
- unit conversion and display formatting happen in one place

### Driving Patterns

Driving Patterns uses a separate snapshot built from trustworthy finalized session history.

The **Affinity** tab shows the all-time leaders by distance for game, track and car. Below them, **Driving patterns** offers `Last 30 days` (the default), `Last 90 days` and `This year`. The rolling ranges compare with the immediately preceding period of equal length. This year compares year-to-date with the equivalent period last year. Ranges and driving schedules use local time, and sessions belong to a range by their start time. The selection resets to Last 30 days when the plugin initializes.

Up to three plain-language observations describe habits such as a favorite track, a preferred driving schedule, or a meaningful change from the previous period. Supporting charts use weekday bars for time driven and a track-share donut with a distance legend for the top three tracks plus Other. The distance, completed-session count, and typical session duration (median) comparison cards each include an eight-bucket sparkline for the selected period.

Patterns need at least five non-legacy finalized sessions in the selected range. Until then, the section explains that more completed sessions are needed. Previous-period comparisons need at least three sessions; otherwise their changes are unavailable while valid current-period patterns still appear. Imported legacy rows are excluded because their migration dates do not represent when the driving happened. Those rows remain part of cumulative totals.

Pattern history is read during summary refreshes and range changes, keeping this work out of the live telemetry loop.

[View the Affinity overview with sample sessions](site/assets/screenshots/overview.png)

### Game Explorer

Open a game tab in Affinity. The **All time** banner shows lifetime distance, driving time and counts of tracks and cars for that game. The **Period total** beside the controls covers just the selected period. The screenshots below use sample sessions from the same 30 days in iRacing.

#### Which cars did I drive at Spa?

1. Set **Period** to **Last 30 days** and leave **Rank by** on **Distance**.
2. Choose **Tracks** and select the **Grand Prix** layout at **Spa**. Use **Search** to find it in a long list.
3. Read **Cars driven here**. The Porsche leads with 312 km, so it gets the longest bar. The BMW's 165 km gives it a bar just over half as long.

![Spa selected in Tracks, with 648 km across four cars and a 26% distance share](site/assets/screenshots/game-tracks.png)

The ring compares Spa with the whole game for this period. Spa accounts for 648 of 2,447 km, or **26%**. On the [Affinity overview](site/assets/screenshots/overview.png), the same 648 km account for **19.7%** of 3,290 km across all three sims.

#### Where did I spend the most time in the Porsche?

1. Switch to **Cars**. The search clears and the period stays the same.
2. Change **Rank by** to **Time driven** and select **Porsche 911 GT3 R**.
3. Read **Tracks driven in this car**. Spa leads the five layouts with about 1 hour and 49 minutes. The ring now shows the Porsche's share of all iRacing driving time in this period, **29%**.

![Porsche 911 GT3 R selected in Cars, with five tracks ranked by driving time](site/assets/screenshots/game-cars.png)

#### Explorer controls

| Control | What changes |
| --- | --- |
| **Period** | Choose All time, This month, Last month, Last 7 days, Last 30 days or This year. Sessions count by their local start time. |
| **Rank by** | Distance and Time driven set the metric for both lists, the bars and the ring. Recently driven sorts by the last drive, shows local dates in place of bars and keeps the ring on distance. |
| **Search** | Narrows the list on the left. Select a row to update the details on the right. |
| **Show** | All, Top 5 or Top 10 applies to each list independently. Neither search nor a row limit changes the period total, the ring or the related count. |
| **Reset** | Clears the search and restores Tracks, All time, Distance and All for the current game. Saved driving history stays intact. |

Use **Refresh** on the **Affinity** tab to reload the active periods for every game. Each game keeps its view through refreshes and unit changes while SimHub is open. See [how Affinity calculates shares and handles missing dates](Affinity-distance-counting.md#game-tabs).

### Track naming

Assetto Corsa track/config identifiers are mapped to friendlier display names using [ac_track_id_map.json](Affinity/ac_track_id_map.json).

That mapping is loaded at startup by the plugin and passed to the classic Assetto Corsa profile. Other profiles own their existing circuit/layout display rules; Assetto Corsa EVO does not use the classic Assetto Corsa map.

### Settings and debug logging

Affinity stores user settings separately from distance data.

Settings currently include:

- distance unit preference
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
- [Affinity\AffinityGameProfileImplementations.cs](Affinity/AffinityGameProfileImplementations.cs): the nine supported simulator profiles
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

### Beta ZIP

Manual beta packages are built by [.github/workflows/beta-package.yml](.github/workflows/beta-package.yml). Run that workflow from the Actions tab, choose the semantic version bump, and download the uploaded artifact to get a ZIP payload plus matching `.sha256` file without creating a tag or GitHub release.

### Verify and install a release

Before extracting the ZIP into your SimHub installation folder, verify its SHA-256 value in PowerShell:

```powershell
Get-FileHash .\Affinity-v0.1.2.zip -Algorithm SHA256
```

Compare that hash with `Affinity-v0.1.2.zip.sha256`, then extract the ZIP into `C:\Program Files (x86)\SimHub\` and restart SimHub. The ZIP includes both the standard `x86`/`x64` SQLite native DLL layout and backup copies under `PluginsData\Affinity\sqlite-native\`.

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

- **Affinity** shows the [cross-game overview and Driving Patterns](#driving-patterns). Below **Refresh**, the live status shows the current game, car and track, the session distance and the cumulative distance for that combination.
- **Game tabs** open [Game Explorer](#game-explorer) for each game with recorded history.
- **[Settings](site/assets/screenshots/settings-tab-v2.png)** shows the version and database path. Choose **Display miles** to switch from kilometers, or enable **Write telemetry debug log** to choose individual games. Select **Save** to keep the changes.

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
- The screenshot gallery in [site/index.html](site/index.html) and this guide share images in [site/assets/screenshots](site/assets/screenshots). Use sample sessions for new driving history screenshots and check the example totals and percentages in both places.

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
