# Affinity Distance And Time Tracking

This note explains how `Affinity` currently tracks cumulative distance and cumulative time, and where the distance behavior differs by game.

## Scope

Affinity stores cumulative totals by:

- `game`
- `car`
- `track`

Internally, the active bucket key is:

- `gameName | carModel | trackNameWithConfig`

That means the live context total at the top of the plugin is for the current `game / car / track` combination only.

## What Affinity Stores

Each active `game / car / track` bucket stores:

- cumulative distance
- cumulative used time
- created and last-updated timestamps

Affinity does not store lap totals anymore.

The stored identities remain the telemetry-provided game, car, track, and track-with-configuration strings after the existing trim and missing-value fallback. Resolving a game profile does not replace those values with a profile settings key, display name, or mapped track label.

## Ownership Boundary

`AffinityGameProfileRegistry.SupportedProfiles` is the catalog of the eleven shipped simulators. Each immutable `IAffinityGameProfile` owns its simulator's aliases and metadata, display rules, telemetry classification, distance capabilities, and anomaly decisions. `AffinityGameProfileBase` provides shared defaults, including stateful derived distance and the call to shared replay detection.

`AffinityPlugin` owns all mutable work: session and distance state, the lifetime and reset of AMS2's learned participant index, bucket updates, persistence, logging and other file I/O, published properties, WPF/UI refresh, and plugin lifecycle. Profiles inspect value-context snapshots and return decisions. The AMS2 telemetry rule may update the learned index through plugin-owned runtime state passed in its context, but the plugin still owns and resets that state. Profiles do not persist data, write logs, perform I/O, or update the UI.

## Distance Tracking

Most shipped profiles use `StatefulDerived` distance. AC EVO, Assetto Corsa Rally, Automobilista 2 and Richard Burns Rally can use profile-specific counters. For derived distance, Affinity reconstructs the forward path from successive positions within the lap and adjusts start/finish wraps by one track length. Only positive session-distance changes enter the current bucket. The lap counter remains available for profile decisions and RaceRoom's guarded distance floor, but it is not stored as a cumulative total.

High-level flow:

1. Resolve the profile and classify the sample before integration.
2. Establish plugin-owned session, origin, track-position, and lap-counter state.
3. Update the selected counter or derived distance, applying the profile's fallback and line-wrap rules.
4. Ask the profile about lap anomalies at the appropriate pre- and post-distance stages.
5. Add only an accepted positive delta to the bucket.

## Time Tracking

Affinity also accumulates cumulative used time for the active bucket.

High-level flow:

1. When a valid session starts, Affinity stores the current UTC sample time.
2. On each later telemetry update, it measures wall-clock elapsed time since the previous sample.
3. If the elapsed time is positive and small enough to look like normal live telemetry, Affinity adds it to the active bucket's `UsedTime`.
4. On session changes, context changes, disabled state, or shutdown, pending time is flushed to disk.

Important details:

- Time is cumulative across sessions for each `game / car / track` bucket.
- Time is inferred from telemetry update cadence, not from `CreatedUtc` / `LastUpdatedUtc`.
- Finalized sessions are persisted only after at least `1 meter` of distance was recorded, so stationary pit, monitor, or replay time does not create a zero-distance row even if telemetry time accumulated.
- Very large telemetry gaps are ignored so sleep, pauses, or missing telemetry do not create huge false time jumps.

## Inactive And Replay Telemetry Filtering

Before distance and time integration, Affinity filters telemetry samples that should not represent new driving.

Ignored samples include:

- replay telemetry detected by the shared probes listed below
- game-specific inactive telemetry such as garage or spectator state
- game-specific raw-view states where the simulator keeps emitting telemetry for a watched car or replay camera while the player's race session is still open

When a filtered sample arrives, Affinity finalizes and resets any pending active session before normal tracking continues. Rally records the disposition in its diagnostic snapshots. Other profiles report generic replay detection as `replay-ignored` and game-specific inactive or raw replay detection as `inactive-ignored`.

`AffinityReplayDetector`, called by the base profile, currently checks only these reflection-based signals:

- `GameData.IsGameReplay`
- `GameData.GameReplay`
- `GameData.ReplayMode`
- status `IsGameReplay`
- status `ReplayMode`
- raw status `IsReplayPlaying`
- nested raw `Telemetry.IsReplayPlaying`

These probes are shared by all resolved profiles, including the unsupported fallback. They are the implemented classification signals, not a guarantee that every simulator or every replay mode exposes one of them. Assetto Corsa Rally, AMS2, RaceRoom, LMU, and RBR add only the concrete classifications documented below.

## Shipped Profile Rules

Shared rules for all supported profiles:

- profile-selected distance source
- shared replay classification
- positive distance accumulation and reset/wrap protections orchestrated by the plugin
- raw persisted game and track identities; car identities are resolved by the game profile before storage (default: normalized SimHub car name); profile track display values are transient

The engine still contains internal automatic and raw-`SessionOdo` source machinery for compatibility and focused tests, but no shipped supported profile selects it. Unknown games resolve to an unsupported fallback, are rejected before session distance begins, and are not automatically tracked.

### Ownership matrix

| Profile | Telemetry and display policy | Distance capability or anomaly decision |
| --- | --- | --- |
| Assetto Corsa (`assettocorsa`) | Uses the plugin-loaded classic AC track map; duplicates the full track display into both circuit columns. | Shared stateful behavior; no profile-specific anomaly decision. |
| Assetto Corsa Competizione (`assettocorsacompetizione`) | Duplicates the full track display into both circuit columns; can promote a compact track code to a longer descriptive context in the same session. | Shared stateful behavior; no profile-specific anomaly decision. |
| Assetto Corsa EVO (`assettocorsaevo`) | Uses default circuit/layout splitting and does not use the classic AC track map. | Prefers the raw `Graphics.current_km` counter; stateful derived fallback if unavailable at session start. |
| Assetto Corsa Rally (`assettocorsarally`) | Keeps the raw car and stage or circuit identity. Shows the full stage name in both circuit columns. | Counts plausible increases in metric `StintOdo` in either gear. Route position, spline length and lap counts never add distance. |
| Automobilista 2 (`automobilista2`) | After shared replay checks, rejects garage, spectator, raw `mGameState=6`, and a raw `mViewedParticipantIndex` that differs from the plugin-owned learned player index. | Uses the native `mOdometerKM` counter with a forward track-position fallback for missing or stalled readings. |
| iRacing (`iracing`) | Uses shared replay checks, including the raw and nested `IsReplayPlaying` probes; splits on `-` and title-cases the circuit name while preserving `GP`. | Ignores a transient stopped-car reset to zero laps and zero position after material progress. |
| Le Mans Ultimate (`lmu`) | Prefers the native player vehicle model when exposed by the raw payload; otherwise retains the existing SimHub car name. Waits for reliable car/track context instead of tracking missing or `Unknown` values; duplicates the full track display into both circuit columns. `Le Mans Ultimate` is logo-only and does not broaden runtime matching beyond `LMU`. | Ignores qualifying low-speed exit-line lap increments and placeholder session starts after exit/reset telemetry. |
| Project Motor Racing (`projectmotorracing`) | Uses shared telemetry and default display behavior. | Captures the session-start position, uses the stationary startup anchor, and accepts initial-position movement. |
| rFactor 2 (`rfactor2`) | Splits circuit/layout display on `--`. | Ignores qualifying low-speed false line wraps and near-stationary false lap increments. |
| RaceRoom Racing Experience (`raceroomracingexperience`, `r3e`, `rrre`) | After shared replay checks, rejects raw finished and in-garage telemetry. Raw `Player.GameSimulationTicks` identifies fresh frames for the debug speed estimate and provides backup timing for the teleport check. | Sector Practice and Leaderboard Challenge reject implausible jumps and skip the lap-counter floor. Other modes use a segment-relative baseline and apply the floor only on a new lap increment, so garage departures do not inherit completed laps. On `Nordschleife-NLS`, a floor more than 10% of the layout ahead of observed movement disables the floor for that segment. Position tracking continues through the following full lap. |
| Richard Burns Rally (`rbr`) | Uses the raw car model and stage name; duplicates the stage name into both circuit columns. Rejects replay and explicitly inactive telemetry, and waits for known car/stage and a valid counter. | Uses positive changes in SimHub's `StintOdo` (metres), with the shared profile-counter reset behavior. Does not wrap stage positions or fall back to derived distance. |

All alias matching removes non-alphanumeric characters and ignores case. Profile settings keys are also used for per-game debug settings and log filenames, but do not replace stored game names.

### Assetto Corsa Rally

`AssettoCorsaRally` and `Assetto Corsa Rally` resolve to the same profile. Affinity keeps each reported stage name, so La Mossig and Obersteigen stay separate even though they share a road. The stage clock can stop during rollout or reset at a circuit line. Neither event ends a session. A recovery can move the car backwards along the route without adding that jump to the odometer. Driving the same ground again counts.

The first valid `StintOdo` reading, including zero, sets the baseline. A game, car, stage or session change, a restart, a disconnect or an excluded interval requires a fresh baseline. A decrease or implausible jump contributes zero and resets the baseline. Missing, negative or non-finite readings break continuity. A stalled counter contributes no distance. Affinity never fills gaps with route progress or estimated speed. The usual one-metre minimum keeps partial attempts and filters out brief reconnects.

Affinity allows 2 m of slack plus twice the higher of the two sample speeds times the elapsed time. The doubled speed is capped at 100 m/s. Gaps over five seconds contribute neither distance nor time. When present, `Physics.PacketId` distinguishes repeated frames from fresh updates. If the counter moves while the packet ID stays frozen, the next fresh packet sets a new baseline for both distance and time. A backwards packet sequence also resets the baseline.

In addition to the shared replay checks, Rally filters `AC_REPLAY`, a nonzero `ReplayTimeMultiplier`, `AC_PAUSE`, setup menus and SimHub pause, menu, garage and spectator flags. All 999 recorded samples reported `AC_OFF`, including samples taken at speed, so that value alone cannot identify inactive telemetry. Time accrues between live updates within the same attempt. Disconnects and excluded frames add no final interval.

#### Checking the units

In an isolated check of SimHub 9.13.15's Rally reader, two packets 0.5 seconds apart at 60 and 84 km/h gave an expected distance of 10 metres. Only the reader's speed setting changed between runs.

| Speed setting | `StintOdo` | `StintOdoLocalUnit` | `SessionOdo` | `SessionOdoLocalUnit` |
| --- | ---: | ---: | ---: | ---: |
| km/h | 10 | 10 | 10 | 0 |
| mph | 10 | 6.213712 | 6.213712 | 0 |

The reader integrates speed over packet time and exposes `StintOdo` in metres. The earlier [Rally captures](https://github.com/mnapoleon/AffinitySimHub/issues/67) recorded only `SessionOdo`. Converting those imperial readings gave about 4.79 km on La Mossig, 4.80 km on Obersteigen, 1.13 km and 5.41 km on the two Wales Severn attempts, and 1.87 km on Livigno. Speed integration is a consistency check because the two measurements share a source. Affinity applies no conversion to `StintOdo` before storage.

An offline check replayed all 999 samples using metre readings reconstructed from the imperial session counter and the recorded time intervals. The in-memory summary and a temporary SQLite database agreed on 17,991.02 m and 998.55 seconds across five attempts. Both Wales attempts were saved. The six single-frame connections added no rows. This check used reconstructed inputs because the original logger did not capture `StintOdo`.

The Livigno replay produced a disconnect, a gap of about 104 seconds and one zero-odometer sample. This capture cannot establish how every replay mode behaves. For a live check, enable Rally logging and compare the four counters, session IDs and telemetry states with the saved SQLite sessions and Games tab totals. Check pause, menu, spectator mode, rewind and playback speed changes on a stage and a circuit.

### Automobilista 2 distance

AMS2 can retain mileage for each car across tracks and game restarts. Affinity uses the first valid active player reading of `DataCorePlugin.GameRawData.mOdometerKM` as a baseline. A new session ID, restart, car or track change, or return from excluded telemetry starts a fresh baseline. These rules apply to both standard and mod cars. The change leaves historical rows untouched.

- Each accepted increase in kilometres adds 1,000 times that change in metres. Track position may decrease while the player reverses. A garage return that shifts track position by 11.23 m while the odometer advances 0.06 m adds only 0.06 m.
- Zero is valid. A decrease or implausible increase establishes a new baseline without adding distance. To allow for batched frames, the upper bound is 5 m plus twice the higher speed of the two samples multiplied by elapsed time. The speed term after doubling is capped at 150 m/s and elapsed time at 10 seconds.
- When SimHub's `GamePaused` changes from true to false, AMS2 can deliver several updates' worth of movement at once. At Indianapolis, five such increases arrived 266–269 ms after resume. For 400 ms after the first unpaused update, Affinity checks the first increase above the normal limit against the lower of the two sample speeds multiplied by time since resume plus 50 ms, capped at 300 ms of travel. Only the measured odometer increase can count. Time spent paused adds no allowance.
- That extra check expires after one attempt. A new session, missing or decreasing odometer, track fallback, or a stop also cancels it. The normal limit still applies to track movement.
- Missing, negative or non-finite readings allow a fallback to forward track movement, including line wraps. The car must be moving faster than 1 km/h and the position change must pass the same distance bound. The plugin keeps track position current even while the odometer works.
- Repeated equal readings trigger fallback only after at least two moving samples cover at least 5 m. Until then Affinity holds that movement in reserve. If the counter advances sooner, only its change counts. Once fallback begins, Affinity credits the buffered movement once.
- The first returning reading after missing data or a confirmed stall sets a new baseline. Only the fallback can contribute to that interval, so a delayed counter increase cannot count the same travel twice. Reverse movement requires a working native counter.

### Richard Burns Rally evidence and source choice

Live RSF telemetry on SimHub 9.13.13 identified the runtime game as `RBR`, a BMW M3 E36 and the Ponteareas 2008 stage (6,377.51 m). Stage position resets on restart; both stage position and raw `TravelledDistance` decrease in reverse. The session odometer increased in reverse. In the same live installation, `StintOdo` was approximately 904.00 while `StintOdoLocalUnit` and `SessionOdo` were approximately 561.72 (the 1.609344 conversion); the profile therefore uses the metric stint counter rather than the locally converted session value.

The shared counter integrator anchors on the first valid sample, counts only positive changes, and re-anchors on reset. Replays, inactive telemetry, missing context, and invalid readings are not integrated; resumed valid telemetry establishes a fresh baseline. This preserves partial attempts and counts reverse movement without inventing distance when restarting or changing stage/car. On 2026-12-21, the combined RBR and LMU test build was deployed to SimHub 9.13.13 after backing up the existing plugin and data. RBR displayed the correct logo, car and stage. After relaunch and another short run, all-time distance increased from 1.01 to 1.52 miles and used time increased from 1:38 to 3:15 under the same car/stage. A later run completed without restarting (including a crash, some reversing and a call for help) on the user-reported 6.2 km timed stage increased the total from 4.43 to 8.47 miles (4.04 miles / approximately 6.50 km, about 4.9% above the nominal stage length). This is a plausibility check supporting the metre conversion, not an exact calibration of actual driven path length, an isolated measurement of recovery-call repositioning, or a complete live check of every replay/menu state. The RBR-only Windows CI passed all 269 tests; the combined RBR and LMU candidate passed all 277 tests. Both builds retained the existing test dependency warnings.

### LMU car identity

The native LMU telemetry distinguishes the vehicle model (`mVehicleModel`) from the
team/livery name (`mVehicleName`). The LMU profile probes for the model in the
player raw telemetry at `PlayerNativeTelemetry.mVehicleModel` (a 30-byte array
in SimHub 9.13.13). Leading whitespace and trailing whitespace/punctuation
are removed from the decoded model, preserving punctuation within the name.
A usable model is used for persisted car identity, not just the displayed label.
If no usable model remains, the existing SimHub `CarModel` fallback still works.

Optional LMU debug logs include the original SimHub name and resolved native model name.
The member layout and populated value were confirmed with a standalone live SimHub
9.13.13 diagnostic on 2026-12-21:

- Vista AF Corse 2026 and Kessel Racing 2026 both return `Ferrari 296 LMGT3 Evo`.
- Manthey DK Engineering 2026 returns `Porsche 911 GT3 R LMGT3`.

The modified Affinity v0.5.2 build passed all 273 automated tests (including
8 new regression tests) and was live-tested with SimHub 9.13.13. A Porsche
911 GT3 R LMGT3 recorded 4.08 miles and 4:01 of driving under its model name;
a subsequent run with car #92 instead of #91 increased the same car entry.
Existing team/livery records remained visible. After a PC restart, a live
Ferrari run also recorded its own model entry, confirming the plugin continued
to work after restart and distinguished a second model. Exact mileage readback
for the earlier Porsche sessions after restart was not recorded.

No historical team/livery rows are automatically renamed or merged. A team can
run multiple models, so historical cleanup requires independent evidence of the
model for each affected session.

### Lap-decision timing

LMU and rFactor 2 implement `ShouldIgnoreLapIncrement`. The plugin deliberately evaluates that decision twice with distinct snapshots:

1. After stateful accumulation and session/delta calculation, but before the distance-acceptance branch updates the plugin's `_lastObservedSessionMeters` or `_lastIgnoredSessionMeters`, the first decision feeds the generic half-lap distance-jump guard for an invalid lap increment.
2. After the distance branch has updated `_lastObservedSessionMeters` or `_lastIgnoredSessionMeters`, the plugin constructs a fresh context and asks again whether to accept the lap-counter change and how to log it.

The post-distance decision must not reuse the pre-distance result because the decision inputs can change during the distance branch.

Telemetry thresholds and anomaly rules are evidence-driven. Change them only in separate work with simulator evidence and focused regression tests; the profile migration does not generalize one game's observed thresholds to another.

### RaceRoom evidence and source choice

RaceRoom measures distance from successive track positions. The speed integral and raw `SessionOdo` remain diagnostic.

Sector Practice and Leaderboard Challenge both report `GameMode = 1`. After accounting for a start/finish crossing, Affinity allows up to 3 m plus twice the higher of the two reported speeds (in m/s) times elapsed simulation seconds. A larger jump counts zero and sets the position for the next update. This keeps real driving on both sides of a reset. The lap counter cannot add the skipped distance back at a later crossing.

Affinity uses `Player.GameSimulationTime` for this check. If it is missing or unchanged, Affinity uses `Player.GameSimulationTicks` at the observed 400 ticks per second. A backward clock or lack of advancing timing data starts a fresh baseline without adding distance. Test Day and Race retain their existing distance rules.

The November 8, 2026 controlled logs established these limits:

- On Silverstone Stowe, two normal laps produced `2,580.03 m` of saved position distance. The freshness-unsafe speed estimate was close before telemetry froze, but a repeated `140.36 km/h` frame continued to inflate it. The installed RaceRoom reader exposes `Player.GameSimulationTicks`; repeated ticks now break the estimate chain, the first fresh frame after a freeze only re-anchors it, and a backward/reset sequence starts a new timing anchor instead of bridging timelines.
- Returning to the Stowe garage with two completed laps preserved the prior `2,580.03 m`, but the old unconditional floor created a separate `2,624.86 m` session immediately after departure while the car had not driven that distance.
- On the `24,321.31 m` Nordschleife-NLS layout, the shortcut advanced the counter near `3.28 km` of observed movement. The old floor added `21,041.56 m` in one update. A subsequent normal full lap was visible in continuous position telemetry, so the new layout-specific decision disables the untrusted counter floor while keeping position movement.
- Multiplying raw `SessionOdo` changes by `1.609344` was close to the movement estimates in the observed runs, but its units, reset behavior, provenance, and agreement with RaceRoom's in-game per-track statistic have not been established. It is therefore logged only.

Fresh live validation still needs before/after RaceRoom per-track totals for a normal multi-lap run, a partial lap returned to the garage, and an NLS shortcut followed by a normal lap. Compare those totals with saved rows, the freshness-safe speed estimate, raw and converted `SessionOdo`, and position distance before considering either diagnostic as a persisted source.

## Session Start Behavior

At session start, Affinity records:

- current session id
- active bucket key
- profile-selected distance mode and derived source
- session origin
- last track position and lap-counter state
- current telemetry sample time

AMS2 and Project Motor Racing also declare that the engine should capture the starting track position and accept their observed initial-position behavior. Project Motor Racing alone enables the stationary startup anchor.

ACC may promote an active compact track context to a longer descriptive context without ending the session when its profile confirms that the new value is an upgrade of the old one.

Unsupported fallback profiles never reach session setup.

## Reset And Wrap Handling

Affinity has a few protections for bad telemetry transitions:

- startup position snap guard
  - ignores large initial jumps while stationary
- session distance reset handling
  - if session distance drops materially, Affinity updates its local baseline instead of adding negative distance
- derived line-wrap guard
  - if derived session distance appears to move backward by about one lap before counters settle, Affinity waits for telemetry sync instead of treating the transition as a real reset
- empty-session persistence guard
  - if a finalized session has less than `1 meter` of distance, Affinity does not save it, even if telemetry time accumulated

## What The UI Shows

### Affinity Overview

The [Affinity game explorer](README.md#affinity-game-explorer) keeps lifetime totals in the header. **Period** controls the games list, the selected game's track and car combinations and Driving Patterns. It defaults to **All time** and includes **Last 90 days** in addition to the periods on the **Games** tab.

**Rank by** sets the metric for both lists. The ring divides the selected game's distance or driving time by the total across all games in that period. Each combination bar divides its value by the selected game's total. For example, 312 km at Spa in the Porsche represents about 13% of 2,447 km in iRacing.

[Driving Patterns](README.md#driving-patterns) uses completed sessions and excludes legacy imports, so its totals can differ from the explorer. **Game share** follows **Rank by**. **Track share** divides each track layout's distance in its game by distance across all games. Weekday percentages always use driving time. **All time** shows trends without a previous-period comparison.

In **Live status** at the bottom, **Session** shows the current session distance and **Current combo** shows the cumulative distance for the active game, car and track layout.

### Games Tab

The [Game Explorer walkthrough](README.md#game-explorer) shows both views with sample sessions.

Choose a game from the dropdown. The banner ranks the top three tracks and cars by lifetime distance. Each bar uses the full game distance as its denominator. Hover over the row for the exact percentage.

Explorer starts on **All time**. Shorter periods include sessions by local start time. **Last 7 days** and **Last 30 days** roll back from the time of the query. Month and year filters use calendar boundaries. Live updates retain the cached period rows until the next history refresh. Select **Refresh** on the **Affinity** tab to reload them.

**Tracks** groups the period by track and layout across all cars. The breakdown groups drives on the selected layout by car. **Cars** groups the period by car across all tracks and shows each layout driven in that car. Affinity matches the underlying game, track-with-layout and car identities even when two labels look the same.

The ring divides the selected entry's distance or driving time by the game's total for that period. Each breakdown bar and percentage uses the selected entry's total. For example, 312 km in the Porsche out of 648 km at Spa gives a 48.1% car share. Ranking by time uses the same calculation with driving time.

**Recently driven** uses distance for the ring and replaces bars and percentages with dates, newest first. Imported totals still count, but synthetic migration dates are excluded from Last driven. A missing date or a zero denominator displays an em dash. Search and Top 5 or Top 10 affect only which rows are visible.

## Practical Implications

- Affinity is cumulative, not per-run.
- If you want to validate one clean test, clear the stored data first.
- Time totals represent observed active telemetry duration for that `game / car / track` context.
- Raw distance semantics can still differ by sim, especially around pit starts, pit exits, and line-wrap behavior.

## Debug Logging

In [Settings](README.md#settings-and-debug-logging), turn on **Log telemetry**, choose games under **Per-game logging** and select **Save**. Each selected game gets its own file under the SimHub installation folder.

- `C:\Program Files (x86)\SimHub\PluginsData\Affinity\Affinity.distance.debug.<game>.log`

Each supported profile supplies the stable settings key used by its debug toggle and filename. Unsupported games have no per-game logging key.

Rally uses a separate snapshot format. At most once per second, it records the session and telemetry state, all four odometers and the raw game fields described in [Settings and debug logging](README.md#settings-and-debug-logging). File writes run in the background.

The standard log can include the following fields and events.

- selected distance source
- origin
- raw `SessionOdo`
- `TrackPositionMeters`
- `TrackPositionPercent`
- `TrackLength`
- derived session meters
- session deltas
- counter deltas used by telemetry guards
- replay and inactive-sample decisions when detected
- selected raw game-state fields for games with targeted guards
- reset and wrap events
- RaceRoom's diagnostic speed integral, raw `Player.GameSimulationTicks` freshness sequence, freshness availability, and whether the NLS lap-counter floor has been disabled for the active segment

### Automobilista 2 odometer comparison

With AMS2 logging enabled, snapshots include the raw `mOdometerKM` value in kilometres. Affinity compares raw counter changes with accepted session distance across every active player update, including frames between logged snapshots. Logging can be turned off independently of distance tracking.

Search for `reason=odometer-recovered` to see increases accepted after resume or `reason=odometer-rejected` to investigate a skipped increase. Each line carries the UTC time of the decision and both session IDs. Affinity writes these lines with the next snapshot or session summary, so several decisions can appear between snapshots.

- `cause=pause-resume` shows the normal `limitM`, the temporary `recoveryLimitM` and the actual distance counted in `creditedM`.
- `cause=above-limit` means the increase exceeded the distance allowed for that update. Compare `attemptedM` with `limitM`.
- `cause=fallback-recovery` means the odometer resumed after a stall. Affinity used track movement for this interval to avoid counting the same distance twice. `creditedM` shows how much distance the update added.
- `odoPreviousKm` and `odoCurrentKm` show the two native readings. `previousSpeedKmh`, `speedKmh`, `elapsedMs` and the raw game state help identify what happened around a pause or garage return.

Look for `reason=session-end` in `Affinity.distance.debug.automobilista2.log`. Each line identifies the car, track, SimHub session ID and Affinity session UID. A garage return, replay, car or track change, restart or game exit ends the current comparison. Ignored frames never supply its endpoints.

| Field | Meaning |
| --- | --- |
| `odoFirstKm`, `odoLastKm` | First and last valid odometer readings. Zero is valid. Missing, negative and non-finite readings are excluded. |
| `odoSamples`, `odoDrops` | Valid sample count and number of decreases between valid readings. A decrease can indicate a reset. |
| `sessM` | Full Affinity session distance in metres. |
| `affinityFirstM`, `affinityLastM` | Affinity session distances at the first and last valid odometer readings. |
| `odoDeltaM`, `affinityDeltaM` | Signed distance changes over that same interval in metres. Fewer than two valid readings produce `odoDeltaM=<missing>`. |
| `odoMinusAffinityM` | Odometer change minus Affinity change. A positive value means the odometer recorded more distance. |

To test whether the counter follows a vehicle, drive car A, switch to car B, then return to A on another track. Compare A's previous `odoLastKm` with its next `odoFirstKm`. Repeat after restarting AMS2 to check whether the reading persists.

## Extending Game Support

Add game-specific behavior to a concrete `IAffinityGameProfile`, then register that profile in `SupportedProfiles`. A complete addition covers runtime aliases, any distinct logo aliases, settings/debug key, display name, logo filename, telemetry classification, structural distance capabilities, anomaly decisions, track/circuit display, and regression tests.

Keep mutable counters, session state, persistence, logging, file access, WPF/UI, and lifecycle orchestration in `AffinityPlugin`. Do not add direct normalized game-name comparisons or `IsXGame` branches to `AffinityPlugin` or `AffinitySummaryBuilder`. Preserve raw stored identities unless separately planned migration work explicitly changes them.
