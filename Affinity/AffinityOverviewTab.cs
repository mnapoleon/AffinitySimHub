using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace Affinity
{
    public sealed class OverviewShareRow
    {
        public string Label { get; internal set; }
        public string MetricDisplay { get; internal set; }
        public double BarFraction { get; internal set; }
    }

    public class AffinityOverviewTab : INotifyPropertyChanged
    {
        internal const string TimePeriodLast90Days = "Last90Days";
        private string _sort = GameDistanceTab.SortByDistance;
        private IReadOnlyList<OverviewShareRow> _combinations;

        public event PropertyChangedEventHandler PropertyChanged;
        public string Header => "Affinity";
        public IReadOnlyList<GameTabFilterOption> PeriodOptions { get; } = GameDistanceTab.TimePeriodFilterOptionsValue
            .Append(new GameTabFilterOption(TimePeriodLast90Days, "Last 90 days")).ToArray();
        public IReadOnlyList<GameTabFilterOption> SortOptions { get; } = new[]
        {
            new GameTabFilterOption(GameDistanceTab.SortByDistance, "Distance"),
            new GameTabFilterOption(GameDistanceTab.SortByTimeDriven, "Time driven")
        };

        public string PeriodKey { get; private set; } = GameDistanceTab.TimePeriodAllTime;
        public IReadOnlyList<GameDistanceTab> Games { get; private set; } = Array.Empty<GameDistanceTab>();
        public GameDistanceTab SelectedGame { get; private set; }
        public double PeriodDistance => Games.Sum(g => g.TotalDistanceDisplay);
        public string PeriodTime => AffinitySummaryBuilder.FormatUsedTime(Games.Sum(g => g.TotalUsedTime));
        public bool ByTime => _sort == GameDistanceTab.SortByTimeDriven;

        public string SelectedSortModeKey
        {
            get => _sort;
            set
            {
                if (value == _sort || !SortOptions.Any(option => option.Key == value))
                    return;
                _sort = value;
                Changed(nameof(SelectedSortModeKey));
                Changed(nameof(ByTime));
                SetGames(PeriodKey, Games);
            }
        }

        public string SelectedGameName
        {
            get => SelectedGame?.GameName;
            set
            {
                // A ListBox clears its selection temporarily when the ranking changes.
                if (value == null || value == SelectedGameName)
                    return;
                var game = Games.FirstOrDefault(g => g.GameName == value);
                if (game != null)
                    Select(game);
            }
        }

        public double? SharePercent
        {
            get
            {
                double total = Games.Sum(Metric);
                return SelectedGame == null || total <= 0 ? (double?)null : 100 * Metric(SelectedGame) / total;
            }
        }

        // Only materialize combinations for the visible selection. RawSummaries has one
        // row per stored track / car identity, independent of the individual game's filters.
        public IReadOnlyList<OverviewShareRow> Combinations =>
            _combinations ?? (_combinations = BuildCombinations());

        internal void SetGames(string period, IEnumerable<GameDistanceTab> games)
        {
            PeriodKey = period;
            Games = games.OrderByDescending(Metric).ThenBy(g => g.GameName, StringComparer.OrdinalIgnoreCase).ToList();
            var selection = Games.FirstOrDefault(g => g.GameName == SelectedGameName) ?? Games.FirstOrDefault();
            Changed(nameof(PeriodKey));
            Changed(nameof(Games));
            Changed(nameof(PeriodDistance));
            Changed(nameof(PeriodTime));
            Select(selection);
        }

        private double Metric(GameDistanceTab game) => ByTime ? game.TotalUsedTime : game.TotalDistanceKm;

        private void Select(GameDistanceTab game)
        {
            SelectedGame = game;
            _combinations = null;
            Changed(nameof(SelectedGame));
            Changed(nameof(SelectedGameName));
            Changed(nameof(SharePercent));
            Changed(nameof(Combinations));
        }

        private IReadOnlyList<OverviewShareRow> BuildCombinations()
        {
            var game = SelectedGame;
            if (game == null)
                return Array.Empty<OverviewShareRow>();
            double total = Metric(game);
            return game.RawSummaries
                .GroupBy(row => new { row.CarModel, row.TrackSummaryKey })
                .Select(group => new
                {
                    group.Key.CarModel,
                    group.First().CarDisplayName,
                    group.First().TrackDisplayName,
                    Value = group.Sum(row => ByTime ? row.UsedTime : row.TotalDistanceKm),
                    Miles = group.Sum(row => row.TotalDistanceMiles)
                })
                .OrderByDescending(row => row.Value)
                .ThenBy(row => row.TrackDisplayName).ThenBy(row => row.CarModel)
                .Select(row => new OverviewShareRow
                {
                    Label = $"{row.TrackDisplayName} · {row.CarDisplayName ?? row.CarModel}",
                    MetricDisplay = ByTime ? AffinitySummaryBuilder.FormatUsedTime(row.Value)
                        : game.DisplayInMiles ? $"{row.Miles:N2} mi" : $"{row.Value:N2} km",
                    BarFraction = total > 0 ? row.Value / total : 0
                }).ToList();
        }

        private void Changed(string property) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
    }
}
