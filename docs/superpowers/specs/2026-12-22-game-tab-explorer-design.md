# Game tab Explorer design

The chosen direction is **Option 2, Explorer**. A driver can pick a circuit layout and see every car driven there, or pick a car and see where it was driven. Each simulator keeps its own tab and browsing state. This proposal covers the contents of those tabs only.

## Approaches

- **Rankings** keeps both leaderboards visible. It is fast to scan but leaves less room to explain a selection.
- **Explorer** gives one selection a full breakdown. Switching the starting point costs a click. This is the option the user chose.
- **Combo map** compares many pairings at once but becomes sparse and wide for a large garage. It is outside this change.

## Screen

The example uses the prototype's sample data. Totals stay separate from the selected period.

```text
iRacing   All time       14,428 km       99h 19m       8 tracks   8 cars
Period [Last 30 days]    Rank by [Distance]   Show [All]   Reset    2,447 km · 15h 27m

[Tracks]  Cars            Selected track
Search tracks             Spa-Francorchamps · Grand Prix     Last driven today
                          648 km    3h 56m    4 cars           26% of distance
1  Spa GP         648     Cars driven here                    km      Time
2  Road America   391     1  Porsche 911 GT3 R  ━━━━━━━━━    312     1h 54m
3  Watkins Glen   367     2  BMW M4 GT3         ━━━━━        165     1h 03m
                          3  Porsche 963 GTP    ━━━           96     0h 30m
                          4  Ferrari 296 GT3    ━━            75     0h 29m
```

The left pane takes about 35% of the width. The right pane shows a single summary with a share ring and a read-only ranked breakdown. Use blue for tracks, amber for cars, and text labels alongside color. Replace the old per-game highlights and independent grids. Keep Overview, Driving Patterns, Settings and the SimHub navigation unchanged.

## Proposed behavior

- Start and reset to **Tracks / All time / Distance / All**, with an empty search. The mockup opens on Last 30 days to illustrate period totals. All time preserves the plugin's existing default. Keep all six period choices, all three ranking modes and All, Top 5 and Top 10.
- Select the first visible result initially. Searching affects the left pane only and matches car names or track names and layouts. Keep the current selection while it matches. Otherwise select the first visible result. Switching Tracks/Cars clears the search and selects the first entry in the new list. Keep period, ranking and limit.
- Apply the limit separately to both ranked lists. Keep total counts and percentages independent of truncation and search. The ring compares the selection with the entire game's active period, using time for Time driven and distance for both other modes. Under Recently driven, show dates, distance and time in the breakdown and omit comparison bars. Otherwise scale bars to the leading related row.
- Use existing unit, duration and game-specific circuit formatting. Use the latest recorded update in the selected period for Last driven. Show a local date, Today or Yesterday. Show an em dash for a missing date or undefined share. A zero numerator over a positive total is 0%.
- Distinguish an empty period from a search with no matches. Clear obsolete details in either case. Keep the banner and filters usable.
- Preserve the selected game, mode, query, filters and valid selection through summary refreshes and unit changes. Use the game's existing track-with-layout key or car model, never a row number or display label. State is in memory only.

## Boundaries

Use existing period summaries and profile formatting. No new history queries for search, selection, ranking or limits. No changes to tracking, database schema, game detection or the installed track map. Validate narrow and wide SimHub layouts, missing logos, long names and keyboard navigation. The implementation can use native WPF controls and existing chart geometry without depending on a browser or third-party chart package.
