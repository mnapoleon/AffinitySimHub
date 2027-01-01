using System;
using System.Collections.Generic;
using System.Linq;

namespace Affinity
{
    public sealed class GameExplorerRow
    {
        public string Key { get; internal set; }
        public string Name { get; internal set; }
        public string Layout { get; internal set; }
        public string DisplayName => string.IsNullOrWhiteSpace(Layout) ? Name : $"{Name} · {Layout}";
        public string AllTimeToolTip => $"{DisplayName}{Environment.NewLine}{BarFraction:0.0%} of this game's all-time distance";
        public string LastDrivenDisplay { get; internal set; }
        public string UsedTimeDisplay { get; internal set; }
        public double DistanceDisplay { get; internal set; }
        public double UsedTime { get; internal set; }
        public double BarFraction { get; internal set; }
        public int Rank { get; internal set; }
    }

    public sealed class GameExplorerView
    {
        public IReadOnlyList<GameExplorerRow> Items { get; internal set; }
        public IReadOnlyList<GameExplorerRow> Related { get; internal set; } = Array.Empty<GameExplorerRow>();
        public GameExplorerRow Selected { get; internal set; }
        public int RelatedCount { get; internal set; }
        internal DateTime LocalToday { get; set; }
        public string EmptyMessage { get; internal set; }
        public double PeriodDistanceDisplay { get; internal set; }
        public double PeriodSeconds { get; internal set; }
        public string PeriodUsedTimeDisplay => AffinitySummaryBuilder.FormatUsedTime(PeriodSeconds);
        public bool ShowBars { get; internal set; }
        public double? SharePercent { get; internal set; }
    }

    internal static class GameExplorerBuilder
    {
        internal static IReadOnlyList<GameExplorerRow> AllTimeTopThree(GameDistanceTab tab, bool cars)
        {
            // The lifetime summaries are already ordered by distance, independently of explorer filters.
            var rows = (cars ? Cars(tab.CarSummaries, DateTime.Today) : Tracks(tab.TrackSummaries, DateTime.Today))
                .Take(3).ToArray();
            if (tab.TotalDistanceDisplay > 0)
                foreach (var row in rows)
                    row.BarFraction = Math.Min(1, row.DistanceDisplay / tab.TotalDistanceDisplay);
            return rows;
        }

        internal static GameExplorerView Build(GameDistanceTab tab, bool browseCars, string preferredKey, DateTime localToday)
        {
            var period = tab.GetActiveTimePeriodRows();
            var view = new GameExplorerView
            {
                LocalToday = localToday,
                Items = browseCars
                    ? Cars(tab.VisibleCarSummaries, localToday).ToList()
                    : Tracks(tab.VisibleTrackSummaries, localToday).ToList(),
                PeriodDistanceDisplay = period.Sum(r => tab.DisplayInMiles ? r.TotalDistanceMiles : r.TotalDistanceKm),
                PeriodSeconds = period.Sum(r => r.UsedTime),
                ShowBars = tab.SelectedSortModeKey != GameDistanceTab.SortByRecentlyDriven
            };

            if (view.Items.Count == 0)
            {
                view.EmptyMessage = !period.Any() ? "No driving in this period"
                    : browseCars ? "No matching cars" : "No matching tracks";
                return view;
            }

            return Select(tab, view, browseCars, preferredKey, localToday);
        }

        // Retain the same list while navigating so WPF keeps keyboard focus and scroll position.
        internal static GameExplorerView Select(GameDistanceTab tab, GameExplorerView source, bool browseCars,
            string preferredKey, DateTime localToday)
        {
            if (source.LocalToday != localToday)
                return Build(tab, browseCars, preferredKey, localToday);

            var period = tab.GetActiveTimePeriodRows();
            bool byTime = tab.SelectedSortModeKey == GameDistanceTab.SortByTimeDriven;
            var view = new GameExplorerView
            {
                LocalToday = localToday,
                Items = source.Items,
                PeriodDistanceDisplay = source.PeriodDistanceDisplay,
                PeriodSeconds = source.PeriodSeconds,
                ShowBars = source.ShowBars,
                EmptyMessage = source.EmptyMessage
            };
            // Search and Top N affect the browser, never the share denominator.
            var selected = view.Items.FirstOrDefault(r => r.Key == preferredKey) ?? view.Items.FirstOrDefault();
            if (selected == null)
                return view;

            view.Selected = selected;
            double total = byTime ? view.PeriodSeconds : view.PeriodDistanceDisplay;
            double selectedTotal = Metric(selected);
            if (total > 0)
                view.SharePercent = Math.Min(100, 100 * selectedTotal / total);

            var pairs = period.Where(r => (browseCars ? r.CarModel : r.TrackSummaryKey) == selected.Key);
            if (browseCars)
            {
                var tracks = AffinitySummaryBuilder.BuildTrackSummaries(pairs, tab.DisplayInMiles, tab.GameProfiles);
                view.RelatedCount = tracks.Count;
                view.Related = Tracks(tab.ApplyResultLimit(tab.SortTrackSummaries(tracks)), localToday).ToList();
            }
            else
            {
                var cars = AffinitySummaryBuilder.BuildCarSummaries(pairs, tab.DisplayInMiles);
                view.RelatedCount = cars.Count;
                view.Related = Cars(tab.ApplyResultLimit(tab.SortCarSummaries(cars)), localToday).ToList();
            }

            // Related rows share the selection's full period total, including rows outside the result limit.
            if (view.ShowBars && selectedTotal > 0)
                foreach (var row in view.Related)
                    row.BarFraction = Math.Min(1, Metric(row) / selectedTotal);

            return view;

            double Metric(GameExplorerRow row) => byTime ? row.UsedTime : row.DistanceDisplay;
        }

        private static IEnumerable<GameExplorerRow> Cars(IEnumerable<CarDistanceSummary> cars, DateTime today)
        {
            return cars.Select((car, index) => new GameExplorerRow
            {
                Rank = index + 1,
                Key = car.CarModel,
                Name = car.CarDisplayName ?? car.CarModel,
                Layout = string.Empty,
                DistanceDisplay = car.DistanceDisplay,
                UsedTime = car.UsedTime,
                UsedTimeDisplay = car.UsedTimeDisplay,
                LastDrivenDisplay = LastDriven(car.LastUpdatedUtc, today)
            });
        }

        private static IEnumerable<GameExplorerRow> Tracks(IEnumerable<TrackDistanceSummary> tracks, DateTime today)
        {
            return tracks.Select((track, index) => new GameExplorerRow
            {
                Rank = index + 1,
                Key = track.TrackSummaryKey,
                Name = track.CircuitNameDisplay,
                Layout = track.CircuitLayoutDisplay == track.CircuitNameDisplay
                    ? string.Empty : track.CircuitLayoutDisplay ?? string.Empty,
                DistanceDisplay = track.DistanceDisplay,
                UsedTime = track.UsedTime,
                UsedTimeDisplay = track.UsedTimeDisplay,
                LastDrivenDisplay = LastDriven(track.LastUpdatedUtc, today)
            });
        }

        private static string LastDriven(DateTime utc, DateTime today)
        {
            if (utc == default)
                return "—";

            DateTime date = utc.ToLocalTime().Date;
            if (date == today)
                return "Today";
            return date == today.AddDays(-1) ? "Yesterday" : date.ToShortDateString();
        }
    }
}
