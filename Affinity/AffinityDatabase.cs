using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Media;

namespace Affinity
{
    public class AffinityDatabase
    {
        public Dictionary<string, GameBucket> Games { get; set; } = new Dictionary<string, GameBucket>(StringComparer.OrdinalIgnoreCase);
    }

    public class GameBucket
    {
        public Dictionary<string, CarBucket> Cars { get; set; } = new Dictionary<string, CarBucket>(StringComparer.OrdinalIgnoreCase);
    }

    public class CarBucket
    {
        internal string CarDisplayName { get; set; }

        public Dictionary<string, TrackBucket> Tracks { get; set; } = new Dictionary<string, TrackBucket>(StringComparer.OrdinalIgnoreCase);
    }

    public class TrackBucket
    {
        internal string TrackDisplayName { get; set; }

        public string GameName { get; set; } = string.Empty;

        public string CarModel { get; set; } = string.Empty;

        public string TrackName { get; set; } = string.Empty;

        public string TrackNameWithConfig { get; set; } = string.Empty;

        public double TotalDistanceMeters { get; set; }

        public double UsedTime { get; set; }

        public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

        public DateTime LastUpdatedUtc { get; set; } = DateTime.UtcNow;
    }

    public class DistanceSummary
    {
        internal TrackDisplay Display { get; set; }

        internal string TrackSummaryKey => Display.SummaryKey ?? TrackNameWithConfig;

        internal string CarDisplayName { get; set; }

        public string GameName { get; set; } = string.Empty;

        public string CarModel { get; set; } = string.Empty;

        public string TrackName { get; set; } = string.Empty;

        public string TrackNameWithConfig { get; set; } = string.Empty;

        public string TrackDisplayName { get; set; } = string.Empty;

        public double TotalDistanceKm { get; set; }

        public double TotalDistanceMiles { get; set; }

        public double UsedTime { get; set; }

        public DateTime LastUpdatedUtc { get; set; }
    }

    public class TrackDistanceSummary
    {
        internal TrackDisplay Display { get; set; }

        internal string TrackSummaryKey => Display.SummaryKey ?? TrackName;

        public string GameName { get; set; } = string.Empty;

        public string TrackName { get; set; } = string.Empty;

        public string TrackDisplayName { get; set; } = string.Empty;

        public string CircuitNameDisplay { get; set; } = string.Empty;

        public string CircuitLayoutDisplay { get; set; } = string.Empty;

        public double DistanceKm { get; set; }

        public double DistanceMiles { get; set; }

        public double DistanceDisplay { get; set; }

        public double UsedTime { get; set; }

        public string UsedTimeDisplay { get; set; } = string.Empty;

        public DateTime LastUpdatedUtc { get; set; }
    }

    public class CarDistanceSummary
    {
        internal string CarDisplayName { get; set; }

        public string GameName { get; set; } = string.Empty;

        public string CarModel { get; set; } = string.Empty;

        public double DistanceKm { get; set; }

        public double DistanceMiles { get; set; }

        public double DistanceDisplay { get; set; }

        public double UsedTime { get; set; }

        public string UsedTimeDisplay { get; set; } = string.Empty;

        public DateTime LastUpdatedUtc { get; set; }
    }

    public class GameTabFilterOption
    {
        public GameTabFilterOption(string key, string displayName)
        {
            Key = key;
            DisplayName = displayName;
        }

        public string Key { get; }

        public string DisplayName { get; }
    }

    public class GameDistanceTab : INotifyPropertyChanged
    {
        public const string TimePeriodAllTime = "AllTime";
        public const string TimePeriodThisMonth = "ThisMonth";
        public const string TimePeriodLastMonth = "LastMonth";
        public const string TimePeriodLast7Days = "Last7Days";
        public const string TimePeriodLast30Days = "Last30Days";
        public const string TimePeriodThisYear = "ThisYear";

        public const string SortByDistance = "Distance";
        public const string SortByTimeDriven = "TimeDriven";
        public const string SortByRecentlyDriven = "RecentlyDriven";

        public const string ResultLimitAll = "All";
        public const string ResultLimitTop5 = "Top5";
        public const string ResultLimitTop10 = "Top10";

        internal static readonly IReadOnlyList<GameTabFilterOption> TimePeriodFilterOptionsValue = new List<GameTabFilterOption>
        {
            new GameTabFilterOption(TimePeriodAllTime, "All time"),
            new GameTabFilterOption(TimePeriodThisMonth, "This month"),
            new GameTabFilterOption(TimePeriodLastMonth, "Last month"),
            new GameTabFilterOption(TimePeriodLast7Days, "Last 7 days"),
            new GameTabFilterOption(TimePeriodLast30Days, "Last 30 days"),
            new GameTabFilterOption(TimePeriodThisYear, "This year")
        };

        private static readonly IReadOnlyList<GameTabFilterOption> SortModeOptionsValue = new List<GameTabFilterOption>
        {
            new GameTabFilterOption(SortByDistance, "Distance"),
            new GameTabFilterOption(SortByTimeDriven, "Time driven"),
            new GameTabFilterOption(SortByRecentlyDriven, "Recently driven")
        };

        private static readonly IReadOnlyList<GameTabFilterOption> ResultLimitOptionsValue = new List<GameTabFilterOption>
        {
            new GameTabFilterOption(ResultLimitAll, "All"),
            new GameTabFilterOption(ResultLimitTop5, "Top 5"),
            new GameTabFilterOption(ResultLimitTop10, "Top 10")
        };

        private List<TrackDistanceSummary> _visibleTrackSummaries = new List<TrackDistanceSummary>();
        private List<CarDistanceSummary> _visibleCarSummaries = new List<CarDistanceSummary>();
        private List<DistanceSummary> _timePeriodSummaries = new List<DistanceSummary>();
        private TrackDistanceSummary _topTrackSummary;
        private CarDistanceSummary _topCarSummary;
        private TrackDistanceSummary _selectedTrackSummary;
        private CarDistanceSummary _selectedCarSummary;
        private string _activeFilterDescription = "No filter";
        private string _selectedTimePeriodFilterKey = TimePeriodAllTime;
        private string _selectedSortModeKey = SortByDistance;
        private string _selectedResultLimitKey = ResultLimitAll;
        private string _trackSearchText = string.Empty;
        private string _carSearchText = string.Empty;
        private bool _isUpdatingFilterState;
        private ImageSource _gameLogo;
        private string _gameLogoPath = string.Empty;
        private double _totalDistanceDisplay;
        private string _totalUsedTimeDisplay = string.Empty;

        public event PropertyChangedEventHandler PropertyChanged;

        public string Header => GameName;

        public string GameName { get; set; } = string.Empty;

        public double TotalDistanceKm { get; set; }

        public double TotalDistanceMiles { get; set; }

        public double TotalDistanceDisplay
        {
            get => _totalDistanceDisplay;
            set
            {
                if (_totalDistanceDisplay.Equals(value))
                {
                    return;
                }

                _totalDistanceDisplay = value;
                OnPropertyChanged();
            }
        }

        public double TotalUsedTime { get; set; }

        public string TotalUsedTimeDisplay
        {
            get => _totalUsedTimeDisplay;
            set
            {
                if (string.Equals(_totalUsedTimeDisplay, value, StringComparison.Ordinal))
                {
                    return;
                }

                _totalUsedTimeDisplay = value;
                OnPropertyChanged();
            }
        }

        public bool DisplayInMiles { get; set; }

        internal AffinityGameProfileRegistry GameProfiles { get; set; }

        public ImageSource GameLogo
        {
            get => _gameLogo;
            set
            {
                if (ReferenceEquals(_gameLogo, value))
                {
                    return;
                }

                _gameLogo = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasGameLogo));
            }
        }

        public string GameLogoPath
        {
            get => _gameLogoPath;
            set
            {
                string normalizedValue = value ?? string.Empty;
                if (string.Equals(_gameLogoPath, normalizedValue, StringComparison.Ordinal))
                {
                    return;
                }

                _gameLogoPath = normalizedValue;
                OnPropertyChanged();
            }
        }

        public bool HasGameLogo => GameLogo != null;

        private bool _browseCars;
        private string _explorerSelectedKey;
        private GameExplorerView _explorer;

        public bool BrowseCars
        {
            get => _browseCars;
            set
            {
                if (_browseCars == value)
                    return;

                _browseCars = value;
                ResetExplorerSearch();
                ApplyActiveFilters();
            }
        }

        public bool BrowseTracks
        {
            get => !BrowseCars;
            set => BrowseCars = !value;
        }

        public string ExplorerSearch
        {
            get => BrowseCars ? CarSearchText : TrackSearchText;
            set
            {
                if (BrowseCars)
                    CarSearchText = value;
                else
                    TrackSearchText = value;
            }
        }

        public GameExplorerView Explorer
        {
            get
            {
                if (_explorer == null)
                {
                    _explorer = GameExplorerBuilder.Build(this, BrowseCars, _explorerSelectedKey, DateTime.Today);
                    _explorerSelectedKey = _explorer.Selected?.Key;
                }
                return _explorer;
            }
        }

        public string ExplorerSelectedKey
        {
            get => Explorer.Selected?.Key;
            set
            {
                // WPF temporarily clears SelectedValue when the item collection changes.
                if (value == null || value == ExplorerSelectedKey)
                    return;

                _explorer = GameExplorerBuilder.Select(this, Explorer, BrowseCars, value, DateTime.Today);
                _explorerSelectedKey = _explorer.Selected?.Key;
                NotifyExplorerChanged();
            }
        }

        private void NotifyExplorerChanged()
        {
            OnPropertyChanged(nameof(Explorer));
            OnPropertyChanged(nameof(ExplorerSelectedKey));
        }

        private void ResetExplorerSearch()
        {
            _explorerSelectedKey = null;
            _trackSearchText = string.Empty;
            _carSearchText = string.Empty;
            OnPropertyChanged(nameof(BrowseCars));
            OnPropertyChanged(nameof(BrowseTracks));
            OnPropertyChanged(nameof(TrackSearchText));
            OnPropertyChanged(nameof(CarSearchText));
            OnPropertyChanged(nameof(ExplorerSearch));
        }

        public IReadOnlyList<GameTabFilterOption> TimePeriodFilterOptions => TimePeriodFilterOptionsValue;

        public IReadOnlyList<GameTabFilterOption> SortModeOptions => SortModeOptionsValue;

        public IReadOnlyList<GameTabFilterOption> ResultLimitOptions => ResultLimitOptionsValue;

        public string SelectedTimePeriodFilterKey
        {
            get => _selectedTimePeriodFilterKey;
            set
            {
                string normalizedValue = NormalizeFilterKey(value, TimePeriodAllTime);
                if (string.Equals(_selectedTimePeriodFilterKey, normalizedValue, StringComparison.Ordinal))
                {
                    return;
                }

                _selectedTimePeriodFilterKey = normalizedValue;
                OnPropertyChanged();
                UpdateActiveFilterDescription();
                OnPropertyChanged(nameof(HasActiveFilter));
            }
        }

        public string SelectedSortModeKey
        {
            get => _selectedSortModeKey;
            set
            {
                string normalizedValue = NormalizeFilterKey(value, SortByDistance);
                if (string.Equals(_selectedSortModeKey, normalizedValue, StringComparison.Ordinal))
                {
                    return;
                }

                _selectedSortModeKey = normalizedValue;
                OnPropertyChanged();
                ApplyActiveFilters();
            }
        }

        public string SelectedResultLimitKey
        {
            get => _selectedResultLimitKey;
            set
            {
                string normalizedValue = NormalizeFilterKey(value, ResultLimitAll);
                if (string.Equals(_selectedResultLimitKey, normalizedValue, StringComparison.Ordinal))
                {
                    return;
                }

                _selectedResultLimitKey = normalizedValue;
                OnPropertyChanged();
                ApplyActiveFilters();
            }
        }

        public string TrackSearchText
        {
            get => _trackSearchText;
            set
            {
                string normalizedValue = value ?? string.Empty;
                if (string.Equals(_trackSearchText, normalizedValue, StringComparison.Ordinal))
                {
                    return;
                }

                _trackSearchText = normalizedValue;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ExplorerSearch));
                ApplyActiveFilters();
            }
        }

        public string CarSearchText
        {
            get => _carSearchText;
            set
            {
                string normalizedValue = value ?? string.Empty;
                if (string.Equals(_carSearchText, normalizedValue, StringComparison.Ordinal))
                {
                    return;
                }

                _carSearchText = normalizedValue;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ExplorerSearch));
                ApplyActiveFilters();
            }
        }

        public TrackDistanceSummary TopTrackSummary
        {
            get => _topTrackSummary;
            set
            {
                if (ReferenceEquals(_topTrackSummary, value))
                {
                    return;
                }

                _topTrackSummary = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasTopTrackSummary));
                OnPropertyChanged(nameof(TopTrackEmptyStateText));
            }
        }

        public CarDistanceSummary TopCarSummary
        {
            get => _topCarSummary;
            set
            {
                if (ReferenceEquals(_topCarSummary, value))
                {
                    return;
                }

                _topCarSummary = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasTopCarSummary));
                OnPropertyChanged(nameof(TopCarEmptyStateText));
            }
        }

        public bool HasTopTrackSummary => TopTrackSummary != null;

        public bool HasTopCarSummary => TopCarSummary != null;

        public string TopTrackEmptyStateText => "No matching tracks";

        public string TopCarEmptyStateText => "No matching cars";

        public List<TrackDistanceSummary> TrackSummaries { get; set; } = new List<TrackDistanceSummary>();

        public List<CarDistanceSummary> CarSummaries { get; set; } = new List<CarDistanceSummary>();

        public IReadOnlyList<GameExplorerRow> AllTimeTopTracks => GameExplorerBuilder.AllTimeTopThree(this, cars: false);

        public IReadOnlyList<GameExplorerRow> AllTimeTopCars => GameExplorerBuilder.AllTimeTopThree(this, cars: true);

        public List<DistanceSummary> RawSummaries { get; set; } = new List<DistanceSummary>();

        public List<TrackDistanceSummary> VisibleTrackSummaries
        {
            get => _visibleTrackSummaries;
            private set
            {
                _visibleTrackSummaries = value ?? new List<TrackDistanceSummary>();
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasVisibleTrackSummaries));
                OnPropertyChanged(nameof(TrackEmptyStateText));
            }
        }

        public List<CarDistanceSummary> VisibleCarSummaries
        {
            get => _visibleCarSummaries;
            private set
            {
                _visibleCarSummaries = value ?? new List<CarDistanceSummary>();
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasVisibleCarSummaries));
                OnPropertyChanged(nameof(CarEmptyStateText));
            }
        }

        public bool HasVisibleTrackSummaries => VisibleTrackSummaries.Count > 0;

        public bool HasVisibleCarSummaries => VisibleCarSummaries.Count > 0;

        public string TrackEmptyStateText => BuildEmptyStateText("tracks");

        public string CarEmptyStateText => BuildEmptyStateText("cars");

        public TrackDistanceSummary SelectedTrackSummary
        {
            get => _selectedTrackSummary;
            set
            {
                if (ReferenceEquals(_selectedTrackSummary, value))
                {
                    return;
                }

                _selectedTrackSummary = value;
                OnPropertyChanged();

                if (_isUpdatingFilterState)
                {
                    return;
                }

                if (value == null)
                {
                    if (!HasActiveFilter)
                    {
                        return;
                    }

                    ClearFilter();
                    return;
                }

                ApplyTrackFilter(value.TrackSummaryKey);
            }
        }

        public CarDistanceSummary SelectedCarSummary
        {
            get => _selectedCarSummary;
            set
            {
                if (ReferenceEquals(_selectedCarSummary, value))
                {
                    return;
                }

                _selectedCarSummary = value;
                OnPropertyChanged();

                if (_isUpdatingFilterState)
                {
                    return;
                }

                if (value == null)
                {
                    if (!HasActiveFilter)
                    {
                        return;
                    }

                    ClearFilter();
                    return;
                }

                ApplyCarFilter(value.CarModel);
            }
        }

        public string ActiveFilterDescription
        {
            get => _activeFilterDescription;
            private set
            {
                if (string.Equals(_activeFilterDescription, value, StringComparison.Ordinal))
                {
                    return;
                }

                _activeFilterDescription = value;
                OnPropertyChanged();
            }
        }

        public bool HasActiveFilter =>
            SelectedTrackSummary != null ||
            SelectedCarSummary != null ||
            !string.IsNullOrWhiteSpace(TrackSearchText) ||
            !string.IsNullOrWhiteSpace(CarSearchText) ||
            !string.Equals(SelectedTimePeriodFilterKey, TimePeriodAllTime, StringComparison.Ordinal) ||
            !string.Equals(SelectedSortModeKey, SortByDistance, StringComparison.Ordinal) ||
            !string.Equals(SelectedResultLimitKey, ResultLimitAll, StringComparison.Ordinal);

        internal void RestoreExplorerState(GameDistanceTab previous)
        {
            // The replacement tab is not bound yet. Restore all inputs before evaluating a fallback.
            _browseCars = previous._browseCars;
            _explorerSelectedKey = previous._explorerSelectedKey;
            _selectedTimePeriodFilterKey = previous.SelectedTimePeriodFilterKey;
            _selectedSortModeKey = previous.SelectedSortModeKey;
            _selectedResultLimitKey = previous.SelectedResultLimitKey;
            _trackSearchText = previous.TrackSearchText;
            _carSearchText = previous.CarSearchText;

            if (_selectedTimePeriodFilterKey != TimePeriodAllTime)
                _timePeriodSummaries = previous._timePeriodSummaries;

            // BuildSnapshot already populated both unfiltered lists for the default view.
            if (HasActiveFilter)
                ApplyActiveFilters();
        }

        public void InitializeVisibleSummaries()
        {
            _timePeriodSummaries = RawSummaries.ToList();
            ApplyActiveFilters();
        }

        public void SetTimePeriodSummaries(IEnumerable<DistanceSummary> summaries)
        {
            _timePeriodSummaries = (summaries ?? Enumerable.Empty<DistanceSummary>()).ToList();
            ApplyActiveFilters();
        }

        public void ApplyTrackFilter(string trackNameWithConfig)
        {
            if (string.IsNullOrWhiteSpace(trackNameWithConfig))
            {
                ClearFilter();
                return;
            }

            TrackDistanceSummary selectedTrack = TrackSummaries.FirstOrDefault(summary =>
                string.Equals(summary.TrackSummaryKey, trackNameWithConfig, StringComparison.OrdinalIgnoreCase) ||
                summary.Display.Aliases?.Contains(trackNameWithConfig, StringComparer.OrdinalIgnoreCase) == true);
            if (selectedTrack == null)
            {
                ClearFilter();
                return;
            }

            _isUpdatingFilterState = true;
            try
            {
                _selectedTrackSummary = selectedTrack;
                _selectedCarSummary = null;
                OnPropertyChanged(nameof(SelectedTrackSummary));
                OnPropertyChanged(nameof(SelectedCarSummary));
                ApplyActiveFilters();
            }
            finally
            {
                _isUpdatingFilterState = false;
            }
        }

        public void ApplyCarFilter(string carModel)
        {
            if (string.IsNullOrWhiteSpace(carModel))
            {
                ClearFilter();
                return;
            }

            CarDistanceSummary selectedCar = CarSummaries.FirstOrDefault(summary =>
                string.Equals(summary.CarModel, carModel, StringComparison.OrdinalIgnoreCase));
            if (selectedCar == null)
            {
                ClearFilter();
                return;
            }

            _isUpdatingFilterState = true;
            try
            {
                _selectedCarSummary = selectedCar;
                _selectedTrackSummary = null;
                OnPropertyChanged(nameof(SelectedCarSummary));
                OnPropertyChanged(nameof(SelectedTrackSummary));
                ApplyActiveFilters();
            }
            finally
            {
                _isUpdatingFilterState = false;
            }
        }

        public void ClearFilter()
        {
            _isUpdatingFilterState = true;
            try
            {
                _selectedTrackSummary = null;
                _selectedCarSummary = null;
                _selectedTimePeriodFilterKey = TimePeriodAllTime;
                _selectedSortModeKey = SortByDistance;
                _selectedResultLimitKey = ResultLimitAll;
                _browseCars = false;
                ResetExplorerSearch();
                _timePeriodSummaries = RawSummaries.ToList();
                OnPropertyChanged(nameof(SelectedTrackSummary));
                OnPropertyChanged(nameof(SelectedCarSummary));
                OnPropertyChanged(nameof(SelectedTimePeriodFilterKey));
                OnPropertyChanged(nameof(SelectedSortModeKey));
                OnPropertyChanged(nameof(SelectedResultLimitKey));
                ApplyActiveFilters();
            }
            finally
            {
                _isUpdatingFilterState = false;
            }
        }

        public override string ToString()
        {
            return GameName;
        }

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        private void ApplyActiveFilters()
        {
            if (_isUpdatingFilterState)
            {
                RebuildVisibleSummaries();
                return;
            }

            _isUpdatingFilterState = true;
            try
            {
                RebuildVisibleSummaries();
            }
            finally
            {
                _isUpdatingFilterState = false;
            }
        }

        private void RebuildVisibleSummaries()
        {
            List<DistanceSummary> activeRows = GetActiveTimePeriodRows().ToList();
            List<TrackDistanceSummary> unfilteredTrackSummaries =
                AffinitySummaryBuilder.BuildTrackSummaries(activeRows, DisplayInMiles, GameProfiles);
            List<CarDistanceSummary> unfilteredCarSummaries =
                AffinitySummaryBuilder.BuildCarSummaries(activeRows, DisplayInMiles);
            List<TrackDistanceSummary> trackSummaries = ApplyResultLimit(SortTrackSummaries(
                FilterTrackSummaries(unfilteredTrackSummaries))).ToList();
            List<CarDistanceSummary> carSummaries = ApplyResultLimit(SortCarSummaries(
                FilterCarSummaries(unfilteredCarSummaries))).ToList();

            TrackDistanceSummary selectedTrack = _selectedTrackSummary == null
                ? null
                : unfilteredTrackSummaries.FirstOrDefault(summary =>
                    string.Equals(summary.TrackSummaryKey, _selectedTrackSummary.TrackSummaryKey, StringComparison.OrdinalIgnoreCase));
            CarDistanceSummary selectedCar = _selectedCarSummary == null
                ? null
                : unfilteredCarSummaries.FirstOrDefault(summary =>
                    string.Equals(summary.CarModel, _selectedCarSummary.CarModel, StringComparison.OrdinalIgnoreCase));

            if (selectedTrack != null && !TrackSummaryMatchesSearch(selectedTrack))
            {
                selectedTrack = null;
            }

            if (!ReferenceEquals(_selectedTrackSummary, selectedTrack))
            {
                _selectedTrackSummary = selectedTrack;
                OnPropertyChanged(nameof(SelectedTrackSummary));
            }

            if (_selectedCarSummary != null && (selectedCar == null || !CarSummaryMatchesSearch(selectedCar)))
            {
                _selectedCarSummary = null;
                selectedCar = null;
                OnPropertyChanged(nameof(SelectedCarSummary));
            }

            if (selectedTrack != null)
            {
                List<DistanceSummary> filteredRows = activeRows
                    .Where(summary => string.Equals(summary.TrackSummaryKey, selectedTrack.TrackSummaryKey, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                VisibleTrackSummaries = trackSummaries;
                VisibleCarSummaries = ApplyResultLimit(SortCarSummaries(
                    FilterCarSummaries(AffinitySummaryBuilder.BuildCarSummaries(filteredRows, DisplayInMiles)))).ToList();
                TopTrackSummary = selectedTrack;
                TopCarSummary = VisibleCarSummaries.FirstOrDefault();
            }
            else if (selectedCar != null)
            {
                List<DistanceSummary> filteredRows = activeRows
                    .Where(summary => string.Equals(summary.CarModel, selectedCar.CarModel, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                VisibleCarSummaries = carSummaries;
                VisibleTrackSummaries = ApplyResultLimit(SortTrackSummaries(
                    FilterTrackSummaries(AffinitySummaryBuilder.BuildTrackSummaries(
                        filteredRows,
                        DisplayInMiles,
                        GameProfiles)))).ToList();
                TopTrackSummary = VisibleTrackSummaries.FirstOrDefault();
                TopCarSummary = selectedCar;
            }
            else
            {
                VisibleTrackSummaries = trackSummaries;
                VisibleCarSummaries = carSummaries;
                TopTrackSummary = VisibleTrackSummaries.FirstOrDefault();
                TopCarSummary = VisibleCarSummaries.FirstOrDefault();
            }

            _explorer = null;
            NotifyExplorerChanged();
            UpdateActiveFilterDescription();
            OnPropertyChanged(nameof(HasActiveFilter));
        }

        internal IEnumerable<DistanceSummary> GetActiveTimePeriodRows()
        {
            return _timePeriodSummaries ?? RawSummaries ?? Enumerable.Empty<DistanceSummary>();
        }

        internal IEnumerable<TrackDistanceSummary> SortTrackSummaries(IEnumerable<TrackDistanceSummary> summaries)
        {
            switch (SelectedSortModeKey)
            {
                case SortByTimeDriven:
                    return summaries
                        .OrderByDescending(summary => summary.UsedTime)
                        .ThenByDescending(summary => summary.DistanceDisplay)
                        .ThenBy(summary => summary.TrackDisplayName);
                case SortByRecentlyDriven:
                    return summaries
                        .OrderByDescending(summary => summary.LastUpdatedUtc)
                        .ThenByDescending(summary => summary.DistanceDisplay)
                        .ThenBy(summary => summary.TrackDisplayName);
                default:
                    return summaries
                        .OrderByDescending(summary => summary.DistanceDisplay)
                        .ThenBy(summary => summary.TrackDisplayName);
            }
        }

        internal IEnumerable<CarDistanceSummary> SortCarSummaries(IEnumerable<CarDistanceSummary> summaries)
        {
            switch (SelectedSortModeKey)
            {
                case SortByTimeDriven:
                    return summaries
                        .OrderByDescending(summary => summary.UsedTime)
                        .ThenByDescending(summary => summary.DistanceDisplay)
                        .ThenBy(summary => summary.CarModel);
                case SortByRecentlyDriven:
                    return summaries
                        .OrderByDescending(summary => summary.LastUpdatedUtc)
                        .ThenByDescending(summary => summary.DistanceDisplay)
                        .ThenBy(summary => summary.CarModel);
                default:
                    return summaries
                        .OrderByDescending(summary => summary.DistanceDisplay)
                        .ThenBy(summary => summary.CarModel);
            }
        }

        private IEnumerable<TrackDistanceSummary> FilterTrackSummaries(IEnumerable<TrackDistanceSummary> summaries)
        {
            return summaries.Where(TrackSummaryMatchesSearch);
        }

        private IEnumerable<CarDistanceSummary> FilterCarSummaries(IEnumerable<CarDistanceSummary> summaries)
        {
            return summaries.Where(CarSummaryMatchesSearch);
        }

        private bool TrackSummaryMatchesSearch(TrackDistanceSummary summary)
        {
            string searchText = (TrackSearchText ?? string.Empty).Trim();
            if (searchText.Length == 0)
            {
                return true;
            }

            if (summary == null)
            {
                return false;
            }

            return (summary.TrackDisplayName ?? string.Empty).IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0 ||
                (summary.CircuitNameDisplay ?? string.Empty).IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0 ||
                (summary.CircuitLayoutDisplay ?? string.Empty).IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private bool CarSummaryMatchesSearch(CarDistanceSummary summary)
        {
            string searchText = (CarSearchText ?? string.Empty).Trim();
            if (searchText.Length == 0)
            {
                return true;
            }

            return (summary?.CarModel ?? string.Empty).IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0 ||
                (summary?.CarDisplayName ?? string.Empty).IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        internal IEnumerable<T> ApplyResultLimit<T>(IEnumerable<T> summaries)
        {
            switch (SelectedResultLimitKey)
            {
                case ResultLimitTop5:
                    return summaries.Take(5);
                case ResultLimitTop10:
                    return summaries.Take(10);
                default:
                    return summaries;
            }
        }

        private void UpdateActiveFilterDescription()
        {
            var descriptions = new List<string>();

            if (_selectedTrackSummary != null)
            {
                descriptions.Add($"Filtered by track: {_selectedTrackSummary.TrackDisplayName}");
            }
            else if (_selectedCarSummary != null)
            {
                descriptions.Add($"Filtered by car: {_selectedCarSummary.CarModel}");
            }

            AddSearchDescription(descriptions, TrackSearchText, "Track search");
            AddSearchDescription(descriptions, CarSearchText, "Car search");
            AddFilterDescription(descriptions, SelectedTimePeriodFilterKey, TimePeriodAllTime, "Period", TimePeriodFilterOptions);
            AddFilterDescription(descriptions, SelectedSortModeKey, SortByDistance, "Sort", SortModeOptions);
            AddFilterDescription(descriptions, SelectedResultLimitKey, ResultLimitAll, "Limit", ResultLimitOptions);

            ActiveFilterDescription = descriptions.Count == 0 ? "No filter" : string.Join("; ", descriptions);
            OnPropertyChanged(nameof(TrackEmptyStateText));
            OnPropertyChanged(nameof(CarEmptyStateText));
        }

        private string BuildEmptyStateText(string summaryType)
        {
            if (HasActiveFilter)
            {
                return $"No {summaryType} match the current filters ({ActiveFilterDescription})";
            }

            return $"No {summaryType} to show";
        }

        private static void AddSearchDescription(List<string> descriptions, string searchText, string label)
        {
            string trimmedSearchText = (searchText ?? string.Empty).Trim();
            if (trimmedSearchText.Length == 0)
            {
                return;
            }

            descriptions.Add($"{label}: {trimmedSearchText}");
        }

        private static void AddFilterDescription(
            List<string> descriptions,
            string selectedKey,
            string defaultKey,
            string label,
            IEnumerable<GameTabFilterOption> options)
        {
            if (string.Equals(selectedKey, defaultKey, StringComparison.Ordinal))
            {
                return;
            }

            GameTabFilterOption option = options.FirstOrDefault(item =>
                string.Equals(item.Key, selectedKey, StringComparison.Ordinal));
            descriptions.Add($"{label}: {option?.DisplayName ?? selectedKey}");
        }

        private static string NormalizeFilterKey(string value, string defaultValue)
        {
            return string.IsNullOrWhiteSpace(value) ? defaultValue : value;
        }
    }

    public class AffinityTopSummarySection
    {
        public string Header { get; set; } = string.Empty;

        public string EmptyStateText => "No driving history yet";

        public GameDistanceTab FeaturedGameTab { get; set; }

        public bool HasFeaturedGame => FeaturedGameTab != null;

        public TrackDistanceSummary FeaturedTrackSummary { get; set; }

        public bool HasFeaturedTrack => FeaturedTrackSummary != null;

        public CarDistanceSummary FeaturedCarSummary { get; set; }

        public bool HasFeaturedCar => FeaturedCarSummary != null;
    }

    public sealed class AffinityGamesTab
    {
        public string Header => "Games";
    }

    public class AffinitySettingsTab
    {
        public string Header => "Settings";
    }
}
