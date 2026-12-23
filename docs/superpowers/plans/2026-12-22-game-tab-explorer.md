# Game tab Explorer implementation plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace each game's two independent tables and highlights with a searchable Tracks/Cars browser and a breakdown for the selected entry.

**Architecture:** Keep `GameDistanceTab` as the WPF binding source. Project its active period into a single Explorer view with one selected key, using the existing summary builders, profile display rules and filter ordering. Build details only for the selected item and leave Overview on its existing templates.

**Tech Stack:** C#, .NET Framework 4.8, WPF/XAML, MSTest and existing SQLite summaries.

**Spec:** [Game tab Explorer design](../specs/2026-12-22-game-tab-explorer-design.md). The screen, behavior and proposed defaults are included there so implementation does not depend on the local preview server.

## Global Constraints

- Keep all six period choices, all three ranking modes and All, Top 5 and Top 10.
- Keep Overview, Driving Patterns, Settings and the SimHub navigation unchanged.
- State is in memory only. Keep raw identities separate from profile-formatted labels.
- No new history queries for search, selection, ranking or limits. Keep work out of `DataUpdate()` and avoid computing unused details for hidden games.
- No changes to tracking, database schema, game detection or the installed track map.
- Follow [project practices](../../../.codex/project-practices.md). Run tests and builds serially. Use the no-deploy override throughout.

## Review Focus

1. Two layouts with the same circuit label must stay distinct when selected or refreshed (tasks 1–3).
2. A Top 5 cutoff, search or small period must never inflate the selected share or reduce true related counts (task 1).
3. A vanished result or empty period must clear stale detail and display the correct reason (task 2).
4. A live refresh with an unavailable history store must preserve a filtered tab and never query SQLite (task 3).
5. A missing date, zero total or full circle must render without misleading dates, invalid geometry or division by zero (tasks 1 and 4).

## File map

| Area | Files and responsibility |
| --- | --- |
| Projection | Create `Affinity/GameExplorer.cs` for display rows, totals, share and related list. Reuse `Affinity/AffinitySummaryBuilder.cs` for grouping and time formatting. |
| Interaction | Update `Affinity/AffinityDatabase.cs` in the `GameDistanceTab` section for mode, search, selection and invalidation. Leave persisted bucket types unchanged. |
| Refresh | Update `Affinity/AffinityPlugin.cs` for restoring state. Update `Affinity/AffinitySimHub.xaml.cs` for the period handler. |
| Presentation | Replace the game template in `Affinity/AffinitySimHub.xaml`. Create `Affinity/ExplorerShareRing.cs` for the percentage arc. Reuse geometry in `Affinity/AffinityPatternChartControls.cs`. |
| Coverage | Extend existing tests listed below and document the UI in `README.md` and `Affinity-distance-counting.md`. |

Use this PowerShell variable for the focused runs below. Each red run should fail for the named missing behavior or missing interface only. Resolve unrelated build failures before proceeding.

```powershell
$testProject = '.\Affinity.Tests\Affinity.Tests.csproj'
```

### Task 1 — Project one game's active period

**Files:** `Affinity/GameExplorer.cs`, `Affinity/AffinitySummaryBuilder.cs`, `Affinity/AffinityDatabase.cs`, `Affinity.Tests/GameDistanceTabTimeFilterTests.cs`.

**Interfaces:** Consume `GameDistanceTab.GetActiveTimePeriodRows()`, `AffinitySummaryBuilder.BuildTrackSummaries` and `BuildCarSummaries`. Produce `internal static GameExplorerView GameExplorerBuilder.Build(GameDistanceTab tab, bool browseCars, string preferredKey, DateTime localToday)`. Expose a public, read-only `GameExplorerView` with `IReadOnlyList<GameExplorerRow> Items` and `Related`, nullable reference `Selected`, `int RelatedCount`, `double PeriodDistanceDisplay`, `double PeriodSeconds`, `string PeriodUsedTimeDisplay`, `bool ShowBars` and `double? SharePercent` on a 0–100 scale. Rows expose `string Key, Name, Layout, LastDrivenDisplay, UsedTimeDisplay`, `double DistanceDisplay, UsedTime, BarFraction` and `int Rank`.

- [ ] **Write projection tests** in `GameDistanceTabTimeFilterTests` using its existing five-row `BuildTab()` fixture. Example for `Explorer_UsesFullPeriodForSharesAndSelectedPairsForDetails`:

```csharp
var tab = BuildTab();
tab.TrackSearchText = "monza";
var view = GameExplorerBuilder.Build(tab, false, "monza_gp", new DateTime(2026, 6, 21));
Assert.AreEqual(21d, view.PeriodDistanceDisplay, 1e-6);
Assert.AreEqual(3240d, view.PeriodSeconds, 1e-6);
Assert.AreEqual(7d, view.Selected.DistanceDisplay, 1e-6);
Assert.AreEqual(100d * 7 / 21, view.SharePercent.Value, 1e-6);
Assert.AreEqual(2, view.RelatedCount);
CollectionAssert.AreEqual(new[] { "BMW M3 GT2", "Ferrari 488 GT3" },
    view.Related.Select(r => r.Key).ToArray());
Assert.AreEqual(0.4, view.Related[1].BarFraction, 1e-6);
```

- [ ] **Pin the other inputs** with these independent cases.

| Test | Setup and assertions |
| --- | --- |
| `Explorer_CarTimeAndRecentRanking` | Select Ferrari 488 GT3. Assert 12 km, 1,440 seconds, Spa then Monza. Time share is 1,440/3,240. Recently driven ranks by latest timestamp, hides bars and uses 12/21 for distance share. |
| `Explorer_SeparatesLayouts` | Supply two distinct track keys with the same mapped name and different cars. Each key shows only its own car. |
| `Explorer_TopFiveKeepsFullCount` | Give one track six cars at 1–6 km and another track 9 km. Top 5 shows five related rows, count six, selected 21 km, period 30 km and 70% share. |
| `Explorer_HandlesUnitsDatesAndZeros` | Rebuild in miles and assert the same ratio. Use local noon converted to UTC for today and yesterday. Assert Today, Yesterday, a local short date for older values and — for default timestamps. Zero denominator gives null share, zero numerator over a positive total gives 0. |

- [ ] **Run red** with `dotnet test $testProject /p:SimHubInstallPath=C:\does-not-exist --filter FullyQualifiedName~GameDistanceTabTimeFilterTests`.
- [ ] **Implement the projection.** Reuse the active mode's existing searched, sorted and limited visible list for Items. Resolve the preferred key against that list or take its first row. Filter the full period by `TrackNameWithConfig` or `CarModel` for Related. Use the existing opposite summary builder and sort helpers, count before limiting and divide each bar value by the largest related value, with zero for an empty denominator. Share the existing sort and limit helpers via internal access. Make `FormatUsedTime(double)` internal for period totals. Never group by a formatted label.
- [ ] **Run green** with the same command and confirm the existing time filter tests still pass.
- [ ] **Commit the task files only** with `patch: calculate per-game Explorer breakdowns`.

### Task 2 — Make browsing predictable

**Files:** `Affinity/AffinityDatabase.cs`, `Affinity/GameExplorer.cs`, `Affinity.Tests/GameDistanceTabFilterTests.cs`, `Affinity.Tests/GameDistanceTabTimeFilterTests.cs`.

**Interfaces:** Expose `bool BrowseCars`, `string ExplorerSearch`, `string ExplorerSelectedKey` and read-only `GameExplorerView Explorer` on `GameDistanceTab`. Add `string EmptyMessage` to the projection. Use one key for the active mode. Bind the new UI only to this selection, keeping the old two-way filter setters out of the new selection path.

- [ ] **Write** `Explorer_ModeSearchAndReset` using `BuildSnapshot().GameTabs.Single()` from `GameDistanceTabFilterTests`.

```csharp
var tab = BuildSnapshot().GameTabs.Single();
Assert.AreEqual("spa", tab.Explorer.Selected.Key);
tab.ExplorerSearch = "Monza";
Assert.AreEqual("monza_gp", tab.Explorer.Selected.Key);
tab.BrowseCars = true;
Assert.AreEqual("", tab.ExplorerSearch);
Assert.AreEqual("Ferrari 488 GT3", tab.Explorer.Selected.Key);
tab.ExplorerSearch = "missing";
Assert.IsNull(tab.Explorer.Selected);
Assert.AreEqual(0, tab.Explorer.Related.Count);
Assert.AreEqual("No matching cars", tab.Explorer.EmptyMessage);
tab.ClearFilter();
Assert.IsFalse(tab.BrowseCars);
Assert.AreEqual("spa", tab.Explorer.Selected.Key);
Assert.IsFalse(tab.HasActiveFilter);
```

- [ ] **Test selection boundaries.** In `Explorer_ResolvesSelectionAfterFilters`, keep Monza after sorting by time if visible, then search Spa and assert the fallback. With six items select rank six, choose Top 5 and assert rank one. In `Explorer_EmptyPeriod`, call `SetTimePeriodSummaries(Array.Empty<DistanceSummary>())` and expect “No driving in this period”, no selection, no ring and zero period totals. Assert property notifications for Explorer and its resolved key.
- [ ] **Run red** with `dotnet test $testProject /p:SimHubInstallPath=C:\does-not-exist --filter FullyQualifiedName~GameDistanceTab`.
- [ ] **Implement state transitions.** Delegate search to the active mode's existing search property. Clear both searches on a mode change. Invalidate the cached projection after rebuilding visible summaries, or when the selected key changes. Rebuild lazily on first access. Store the resolved key after fallback so clearing search keeps the current choice. Ignore transient null selection writes from WPF during item replacement. Reset clears mode, key, query and all filters before a single refresh. Automatic first-row focus must not count as an active filter.
- [ ] **Run green** with the same command. Keep the pre-existing filter and search tests passing.
- [ ] **Commit the task files only** with `patch: add track and car browsing state`.

### Task 3 — Keep the driver’s place through refreshes

**Files:** `Affinity/AffinityPlugin.cs`, `Affinity/AffinityDatabase.cs`, `Affinity.Tests/AffinityPluginTabRefreshTests.cs`, `Affinity.Tests/AffinityPluginLiveStatusTests.cs`.

**Interfaces:** Add `internal void GameDistanceTab.RestoreExplorerState(GameDistanceTab previous)`. Call it from `ApplySummarySnapshot` for the same game, replacing the existing per-property copy block. Retain the current top-level tab reuse and resolution helpers.

- [ ] **Add a separate All time refresh test** for both values of `structureChanges` using the existing `InvokeApplySummarySnapshot` helper. Seed a real two-car snapshot with BMW M4 and BMW M8, search BMW, and explicitly select the second car. Reverse their ranks in the replacement snapshot. Verify the new object is selected and the breakdown reflects its new values.

```csharp
Assert.AreSame(refreshed, plugin.SelectedTopLevelTab);
Assert.IsTrue(refreshed.BrowseCars);
Assert.AreEqual("BMW", refreshed.ExplorerSearch);
Assert.AreEqual("BMW M8", refreshed.Explorer.Selected.Key);
Assert.AreNotSame(previous.Explorer.Selected, refreshed.Explorer.Selected);
```

- [ ] **Cover cached periods and isolation.** In the existing closed-repository live refresh test, assert 14 km all time and 1 km / 60 seconds in Explorer. Exercise sort, limit, mode and search without a query. Use the separate working-repository fixture to verify an explicit history refresh picks up new period data. Add `Explorer_UnitChangeAndGameSwitch` with a second game, asserting keys and search stay per game, distances convert once and share stays constant.
- [ ] **Run red** with `dotnet test $testProject /p:SimHubInstallPath=C:\does-not-exist --filter "FullyQualifiedName~AffinityPluginTabRefreshTests|FullyQualifiedName~AffinityPluginLiveStatusTests"`.
- [ ] **Restore in one batch** before replacing tabs. Use new raw rows for All time and the previous cached rows for a bounded period until the normal history refresh supplies newer rows. Restore filter keys, mode, search and preferred identity before resolving selection. Retain the existing UI dispatcher boundary. Do not copy old row instances, query history on live refresh or force lazy projections for every tab.
- [ ] **Run green** with the same command. Confirm Overview and Settings selection tests still pass.
- [ ] **Commit the task files only** with `patch: preserve Explorer selection across game refreshes`.

### Task 4 — Replace the per-game WPF layout and verify it in SimHub

**Files:** `Affinity/AffinitySimHub.xaml`, `Affinity/AffinitySimHub.xaml.cs`, `Affinity/ExplorerShareRing.cs`, `Affinity.Tests/AffinityUiStructureTests.cs`, `README.md`, `Affinity-distance-counting.md`.

**Interfaces:** Bind to tasks 1–3. Add `public sealed class ExplorerShareRing : FrameworkElement` with a `double?` dependency property `SharePercent`, and a separate `internal static double ExplorerRingGeometry.SweepDegrees(double? percent)` in the same file so geometry tests need no WPF control instance. Bind the adjacent text label separately. Keep the existing Overview donut and its track-specific center unchanged.

- [ ] **Replace the obsolete game template assertion** in `GameTab_ShowsAllTimeTotalsBeforeTopTrackAndCar` with `GameTab_ShowsExplorerBelowLifetimeTotals`. Scope it to the `GameDistanceTab` template. Preserve the shared Overview checks in their own test. Verify the lifetime header, search, mode switch, one selectable list, read-only details, empty message, ring and absence of old per-game highlight presenters. For a parsed `template` and WPF namespace `wpf`, include:

```csharp
var selectors = template.Descendants(wpf + "ComboBox").ToArray();
Assert.AreEqual(3, selectors.Length);
var period = selectors.Single(e => e.Attribute("SelectionChanged") != null);
Assert.AreEqual("{Binding TimePeriodFilterOptions}", (string)period.Attribute("ItemsSource"));
StringAssert.Contains(template.ToString(), "Explorer.Related");
StringAssert.Contains(template.ToString(), "ExplorerSelectedKey");
```

- [ ] **Test ring boundaries** with `ExplorerRingGeometry_SweepDegrees`. Assert null and 0 give 0°, 25 gives 90°, and 100 gives 360°. Verify the full-circle rendering separately during visual inspection.
- [ ] **Run red** with `dotnet test $testProject /p:SimHubInstallPath=C:\does-not-exist --filter FullyQualifiedName~AffinityUiStructureTests`.
- [ ] **Build the header and controls.** Use a compact game-only template with logo fallback, name, lifetime distance/time and counts from `TrackSummaries.Count` and `CarSummaries.Count`. Keep the shared Overview banner intact. Add Period, Rank by, Show, Reset and period totals. Only Period should request history. Guard its handler against initialization, tab rebinding and unchanged values. Keep explicit full refresh working.
- [ ] **Build the two panes.** Use a 35/65 star grid, a keyboard-accessible Tracks/Cars switch, immediate search and a virtualized single-selection list with `SelectedValuePath="Key"`. Bind the right pane to the effective selection and related rows. Include circuit layout, local last driven, metrics, count, label and ring. Use “Cars driven here” or “Tracks driven in this car”. Keep long labels readable, bound list heights for scrolling and show the selected item after a refresh. Use the existing geometry conventions for the ring, draw a complete ellipse at 100%, and hide it for undefined shares.
- [ ] **Run green** with the focused command. Review both UI documentation sections in README and replace the separate track/car table descriptions in the distance guide with the new browsing and share rules.
- [ ] **Run the complete suite, then the build** in this order. Require all tests to pass, a successful build and review any warnings.

```powershell
dotnet test .\Affinity.Tests\Affinity.Tests.csproj /p:SimHubInstallPath=C:\does-not-exist
dotnet build .\Affinity\Affinity.csproj /p:SimHubInstallPath=C:\does-not-exist
```

- [ ] **Inspect WPF at 900 and 1,400 px widths** with long circuit/layout names, a missing logo, 100+ entries, zero matches, one pairing and km/mi. Check tab order, arrow navigation, scrolling, 100% ring, readable values and clear selection. Verify changing the selected item never changes the period totals.
- [ ] **Deploy only after validation** using [Live deploy into SimHub](../../../README.md#live-deploy-into-simhub). Copy and compare hashes of the six documented binaries. Preserve the installed `ac_track_id_map.json`. If locked, stop copying, report the lock and request a SimHub close or restart before retrying.
- [ ] **Smoke-test when SimHub is available.** Switch games, change period, select a non-leading row and refresh. Confirm the selection and panel stay aligned, check Overview and Settings, and inspect `Logs\simhub.txt` for new exceptions. Record any unverified runtime checks.
- [ ] **Review the diff and commit only task files** with `patch: replace game breakdowns with Explorer`. Report tests, build, deployment status, manual validation and remaining changes.
