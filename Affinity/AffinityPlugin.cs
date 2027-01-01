using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GameReaderCommon;
using Newtonsoft.Json;
using SimHub.Plugins;

namespace Affinity
{
    [PluginName("Affinity")]
    [PluginDescription("Tracks cumulative distance and time by game, car, and track across sessions.")]
    [PluginAuthor("Affinity")]
    public class AffinityPlugin : IPlugin, IDataPlugin, IWPFSettings, IWPFSettingsV2, INotifyPropertyChanged
    {
        private enum SessionDistanceSource
        {
            Unknown = 0,
            Derived = 1,
            SessionOdoMeters = 2,
            SessionOdoKilometers = 3,
            ProfileCounter = 4
        }

        private const string SettingsFileName = "Affinity.settings.json";
        private const string SqliteDataFileName = "Affinity.distance.db";
        private const string LegacyDataFileName = "Affinity.distance.json";
        private const string DebugLogFileName = "Affinity.distance.debug.log";
        private const string SqliteInteropFileName = "SQLite.Interop.dll";
        private const string SqliteNativeRecoveryFolderName = "sqlite-native";
        private const string SqliteUnavailableStatusMessage = "Affinity install incomplete; reinstall plugin to load data";
        private const double MetersPerKilometer = 1000.0;
        private const double MetersPerMile = 1609.344;
        private const double SaveThresholdMeters = 50.0;
        private const double SaveThresholdUsedTimeSeconds = 30.0;
        private const double MinimumPersistedSessionMeters = 1.0;
        private const double MaxCountedTelemetryGapSeconds = 5.0;
        private static readonly string Version = ResolvePluginVersion();
        private static readonly AffinityGameProfileRegistry DefaultGameProfiles =
            AffinityGameProfileRegistry.CreateDefault();
        private static readonly string[] GameDataDebugMemberNames =
        {
            "IsGameReplay",
            "GameReplay",
            "ReplayMode",
            "SessionId",
            "SessionType",
            "SessionState",
            "SessionNum",
            "SessionTime",
            "SessionTimeRemain",
            "SessionTimeLeft",
            "ReplayPlaySpeed",
            "ReplayFrameNum",
            "ReplayFrameNumEnd",
            "ReplaySessionNum",
            "ReplaySessionTime",
            "IsSpectator",
            "CameraState"
        };
        private static readonly string[] StatusDebugMemberNames =
        {
            "IsGameReplay",
            "ReplayMode",
            "SessionType",
            "SessionState",
            "SessionNum",
            "SessionTick",
            "SessionTickCount",
            "SessionTime",
            "SessionTimeRemain",
            "SessionTimeLeft",
            "RaceTime",
            "CurrentLapTime",
            "LapTimeCurrent",
            "ReplayPlaySpeed",
            "ReplayFrameNum",
            "ReplayFrameNumEnd",
            "ReplaySessionNum",
            "ReplaySessionTime",
            "IsSpectator",
            "IsOnTrack",
            "IsInPit",
            "IsInGarage",
            "PitLimiterOn",
            "PlayerTrackSurface",
            "PlayerCarPosition"
        };
        private static readonly string[] RawDataDebugMemberNames =
        {
            "FinishStatus",
            "GamePlayerInGarage",
            "GamePaused",
            "LapDistance",
            "LapDistanceFraction",
            "CarSpeed",
            "mViewedParticipantIndex",
            "mGameState",
            "mSessionState",
            "mRaceState",
            "mPitMode"
        };

        private bool _hasLoggedDataError;
        private readonly AffinityGameProfileRegistry _gameProfiles = DefaultGameProfiles;
        private readonly AffinityGameRuntimeState _gameRuntimeState = new AffinityGameRuntimeState();
        private readonly AffinitySpeedDistance _debugSpeedDistance = new AffinitySpeedDistance();
        private AffinityOdometerComparison _debugOdometer;
        private AffinityOdometerState _odometerState;
        private bool _lapCounterDistanceFloorDisabled;
        private double _sessionLapCounterDistanceBaselineMeters;
        private double _profileCounterLastMeters = -1.0;
        private double _profileCounterSessionMeters;
        private ILiveCounterProfile _liveCounterProfile;
        private long? _liveCounterSequence;
        private bool _liveCounterNeedsBaseline;
        private double _liveCounterSpeedKmh;
        private string _settingsPath = string.Empty;
        private string _databasePath = string.Empty;
        private string _legacyDatabasePath = string.Empty;
        private string _debugLogPath = string.Empty;
        private AffinityDatabase _database = new AffinityDatabase();
        private AffinitySqliteRepository _sqliteRepository;
        private AffinityTrackDisplayContext _trackDisplayContext = new AffinityTrackDisplayContext(null);
        private string _currentGameName = "No active game";
        private string _currentCarModel = "Unknown car";
        private string _currentTrackName = "Unknown track";
        private string _currentTrackNameWithConfig = "Unknown track variation";
        private string _dataStatus = "Waiting for telemetry";
        private string _settingsStatus = "Settings not saved in this session";
        private double _currentContextDistanceKm;
        private double _carDistanceOnOtherTracksKm;
        private double _trackDistanceInOtherCarsKm;
        private double _aliasDistanceMeters;
        private double _aliasUsedTime;
        private double _sessionDistanceKm;
        private double _totalDistanceKm;
        private double _currentContextUsedTime;
        private double _totalUsedTime;
        private GameDistanceTab _featuredGameTab;
        private TrackDistanceSummary _featuredTrackSummary;
        private CarDistanceSummary _featuredCarSummary;
        private bool _isTelemetryActive;
        private object _selectedTopLevelTab;
        private GameDistanceTab _selectedGameTab;
        private readonly Dictionary<string, ImageSource> _gameLogoCache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        private AffinityPatternSnapshot _drivingPatternSnapshot = new AffinityPatternSnapshot();
        private Guid _activeSessionId = Guid.Empty;
        private string _activeContextKey = string.Empty;
        private SessionDistanceSource _sessionDistanceSource = SessionDistanceSource.Unknown;
        private double _sessionStartTrackPositionMeters = -1.0;
        private double _sessionStatefulAbsoluteMeters;
        private AffinityTrackPositionSample _previousTrackPositionSample;
        private double _lastTrackPositionWithinLapMeters = -1.0;
        private double _sessionDistanceOriginMeters;
        private double _lastObservedSessionMeters = -1.0;
        private double _lastIgnoredSessionMeters = -1.0;
        private int _lastObservedCompletedLaps = -1;
        private string _activeStorageSessionUid = string.Empty;
        private DateTime _activeSessionStartedUtc = DateTime.MinValue;
        private double _activeSessionUsedTimeSeconds;
        private double _pendingMetersSinceSave;
        private double _pendingUsedTimeSecondsSinceSave;
        private DateTime _lastTelemetryDebugLogUtc = DateTime.MinValue;
        private DateTime _lastDiagnosticSampleUtc = DateTime.MinValue;
        private Task _diagnosticWrite = Task.CompletedTask;
        private DateTime _lastSessionSampleUtc = DateTime.MinValue;
        private readonly AffinityOverviewTab _overviewTab = new AffinityOverviewTab();

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadLibrary(string fileName);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandle(string moduleName);

        public event PropertyChangedEventHandler PropertyChanged;

        public AffinityPlugin()
        {
            TopLevelTabs = new object[] { _overviewTab, new AffinityGamesTab(), new AffinitySettingsTab() };
            SelectedTopLevelTab = _overviewTab;
        }

        public PluginManager PluginManager { get; set; }

        public AffinitySettings Settings { get; private set; } = new AffinitySettings();

        public ImageSource PictureIcon => AffinityPalette.GetMark(UseClassicTheme);

        public string LeftMenuTitle => "Affinity";

        public string DatabasePath => _databasePath;

        public bool DisplayInMiles
        {
            get => Settings.DisplayInMiles;
            set
            {
                if (Settings.DisplayInMiles == value)
                    return;

                Settings.DisplayInMiles = value;
                RefreshDisplaySettings();
            }
        }

        public bool DisplayInKilometers
        {
            get => !DisplayInMiles;
            set => DisplayInMiles = !value;
        }

        public bool UseClassicTheme
        {
            get => Settings.UseClassicTheme;
            set
            {
                if (Settings.UseClassicTheme == value)
                    return;

                Settings.UseClassicTheme = value;
                NotifyThemeChanged();
            }
        }

        private void NotifyThemeChanged()
        {
            OnPropertyChanged(nameof(UseClassicTheme));
            OnPropertyChanged(nameof(PictureIcon));
        }

        public bool IsDebugLoggingEnabled
        {
            get => Settings.EnableDebugLogging;
            set
            {
                if (Settings.EnableDebugLogging == value)
                {
                    return;
                }

                Settings.EnableDebugLogging = value;
                OnPropertyChanged();
            }
        }

        public string SettingsStatus
        {
            get => _settingsStatus;
            private set
            {
                if (_settingsStatus == value)
                {
                    return;
                }

                _settingsStatus = value;
                OnPropertyChanged();
            }
        }

        public string PluginVersionDisplay => FormatPluginVersion(Version);

        internal static string FormatPluginVersion(string version)
        {
            string displayVersion = version.Split('+')[0];
            if (displayVersion.Contains("-beta."))
            {
                return displayVersion;
            }

            string versionCore = displayVersion.Split('-')[0];
            return System.Version.TryParse(versionCore, out System.Version parsedVersion)
                ? $"{parsedVersion.Major}.{parsedVersion.Minor}.{parsedVersion.Build}"
                : versionCore;
        }

        public IReadOnlyList<GameDistanceTab> GameTabs { get; private set; } = Array.Empty<GameDistanceTab>();

        public IReadOnlyList<GameTabFilterOption> GameOptions { get; private set; } = Array.Empty<GameTabFilterOption>();

        public AffinityTopSummarySection OverallTopSummarySection { get; private set; } =
            new AffinityTopSummarySection { Header = "Top Overall" };

        public IReadOnlyList<object> TopLevelTabs { get; }

        public ObservableCollection<GameDebugLoggingOption> GameDebugLoggingOptions { get; } = new ObservableCollection<GameDebugLoggingOption>();

        public GameDistanceTab FeaturedGameTab
        {
            get => _featuredGameTab;
            private set
            {
                if (ReferenceEquals(_featuredGameTab, value))
                {
                    return;
                }

                _featuredGameTab = value;
                OnPropertyChanged();
            }
        }

        public TrackDistanceSummary FeaturedTrackSummary
        {
            get => _featuredTrackSummary;
            private set
            {
                if (ReferenceEquals(_featuredTrackSummary, value))
                {
                    return;
                }

                _featuredTrackSummary = value;
                OnPropertyChanged();
            }
        }

        public CarDistanceSummary FeaturedCarSummary
        {
            get => _featuredCarSummary;
            private set
            {
                if (ReferenceEquals(_featuredCarSummary, value))
                {
                    return;
                }

                _featuredCarSummary = value;
                OnPropertyChanged();
            }
        }

        public AffinityPatternSnapshot DrivingPatternSnapshot
        {
            get => _drivingPatternSnapshot;
            private set
            {
                if (ReferenceEquals(_drivingPatternSnapshot, value))
                {
                    return;
                }

                _drivingPatternSnapshot = value ?? new AffinityPatternSnapshot();
                OnPropertyChanged();
            }
        }

        public string CurrentContext => $"{CurrentGameName} / {CurrentCarModel} / {GetDisplayTrackNameWithConfig(CurrentGameName, CurrentTrackNameWithConfig)}";

        public string DistanceUnitLabel => Settings.DisplayInMiles ? "mi" : "km";

        public string DistanceColumnHeader => Settings.DisplayInMiles ? "Distance (mi)" : "Distance (km)";

        public string LiveStatusLabel => IsTelemetryActive ? "Tracking" : "Standby";

        public double CurrentContextDistanceDisplay => Settings.DisplayInMiles
            ? CurrentContextDistanceKm * MetersPerKilometer / MetersPerMile
            : CurrentContextDistanceKm;

        public string CurrentContextTotalDisplay => $"{CurrentContextDistanceDisplay:F2} {DistanceUnitLabel}";

        public double SessionDistanceDisplay => Settings.DisplayInMiles
            ? SessionDistanceKm * MetersPerKilometer / MetersPerMile
            : SessionDistanceKm;

        public string CurrentSessionDistanceDisplay => $"{SessionDistanceDisplay:F2} {DistanceUnitLabel}";

        public double TotalDistanceDisplay => Settings.DisplayInMiles
            ? TotalDistanceKm * MetersPerKilometer / MetersPerMile
            : TotalDistanceKm;

        public string CurrentContextUsedTimeDisplay => FormatUsedTime(_currentContextUsedTime);

        public string TotalUsedTimeDisplay => FormatUsedTime(_totalUsedTime);

        public Brush StatusSectionForeground => IsTelemetryActive ? Brushes.LimeGreen : Brushes.Red;

        public string CurrentGameName
        {
            get => _currentGameName;
            private set
            {
                if (_currentGameName == value)
                {
                    return;
                }

                _currentGameName = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CurrentContext));
            }
        }

        public string CurrentCarModel
        {
            get => _currentCarModel;
            private set
            {
                if (_currentCarModel == value)
                {
                    return;
                }

                _currentCarModel = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CurrentContext));
            }
        }

        public string CurrentTrackName
        {
            get => _currentTrackName;
            private set
            {
                if (_currentTrackName == value)
                {
                    return;
                }

                _currentTrackName = value;
                OnPropertyChanged();
            }
        }

        public string CurrentTrackNameWithConfig
        {
            get => _currentTrackNameWithConfig;
            private set
            {
                if (_currentTrackNameWithConfig == value)
                {
                    return;
                }

                _currentTrackNameWithConfig = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CurrentContext));
            }
        }

        public string DataStatus
        {
            get => _dataStatus;
            private set
            {
                if (_dataStatus == value)
                {
                    return;
                }

                _dataStatus = value;
                OnPropertyChanged();
            }
        }

        public double CurrentContextDistanceKm
        {
            get => _currentContextDistanceKm;
            private set
            {
                if (_currentContextDistanceKm == value ||
                    (_odometerState == null && Math.Abs(_currentContextDistanceKm - value) < 0.0001))
                {
                    return;
                }

                _currentContextDistanceKm = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CurrentContextDistanceDisplay));
                OnPropertyChanged(nameof(CurrentContextTotalDisplay));
            }
        }

        public double SessionDistanceKm
        {
            get => _sessionDistanceKm;
            private set
            {
                if (_sessionDistanceKm == value ||
                    (_odometerState == null && Math.Abs(_sessionDistanceKm - value) < 0.0001))
                {
                    return;
                }

                _sessionDistanceKm = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(SessionDistanceDisplay));
                OnPropertyChanged(nameof(CurrentSessionDistanceDisplay));
            }
        }

        public string SelectedGameName
        {
            get => SelectedGameTab?.GameName;
            set
            {
                // WPF can temporarily clear the selection when the available games change.
                var game = GameTabs.FirstOrDefault(tab => tab.GameName == value);
                if (game != null)
                    SelectedGameTab = game;
            }
        }

        public GameDistanceTab SelectedGameTab
        {
            get => _selectedGameTab;
            private set
            {
                if (ReferenceEquals(_selectedGameTab, value))
                {
                    return;
                }

                _selectedGameTab = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(SelectedGameName));
            }
        }

        public object SelectedTopLevelTab
        {
            get => _selectedTopLevelTab;
            set
            {
                if (ReferenceEquals(_selectedTopLevelTab, value))
                {
                    return;
                }

                _selectedTopLevelTab = value;
                OnPropertyChanged();
            }
        }

        public double TotalDistanceKm
        {
            get => _totalDistanceKm;
            private set
            {
                if (Math.Abs(_totalDistanceKm - value) < 0.0001)
                {
                    return;
                }

                _totalDistanceKm = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(TotalDistanceDisplay));
            }
        }

        public bool IsTelemetryActive
        {
            get => _isTelemetryActive;
            private set
            {
                if (_isTelemetryActive == value)
                {
                    return;
                }

                _isTelemetryActive = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(LiveStatusLabel));
                OnPropertyChanged(nameof(StatusSectionForeground));
            }
        }

        public double CurrentContextUsedTime
        {
            get => _currentContextUsedTime;
            private set
            {
                if (Math.Abs(_currentContextUsedTime - value) < 0.0001)
                {
                    return;
                }

                _currentContextUsedTime = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(CurrentContextUsedTimeDisplay));
            }
        }

        public double TotalUsedTime
        {
            get => _totalUsedTime;
            private set
            {
                if (Math.Abs(_totalUsedTime - value) < 0.0001)
                {
                    return;
                }

                _totalUsedTime = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(TotalUsedTimeDisplay));
            }
        }

        public void Init(PluginManager pluginManager)
        {
            PluginManager = pluginManager;
            InitializeStoragePaths(pluginManager);
            Settings = LoadSettings();
            NotifyThemeChanged();
            EnsureDefaultGameDebugLoggingSettings();
            _trackDisplayContext = LoadTrackMaps(AppDomain.CurrentDomain.BaseDirectory, Path.GetDirectoryName(_databasePath));
            EnsureSqliteNativeLibraryReady();
            InitializeDatabase();
            _database = LoadRuntimeDatabase();

            RegisterProperties(pluginManager);
            RefreshDistanceSummaries();
            RefreshGameDebugLoggingOptions();
            SimHub.Logging.Current.Info($"Affinity v{Version} - Initialised");
        }

        private void RegisterProperties(PluginManager pluginManager)
        {
            pluginManager.AddProperty("Affinity.Version", GetType(), Version);
            pluginManager.AddProperty("Affinity.IsGameRunning", GetType(), false);
            pluginManager.AddProperty("Affinity.GameName", GetType(), string.Empty);
            pluginManager.AddProperty("Affinity.TrackName", GetType(), string.Empty);
            pluginManager.AddProperty("Affinity.CarModel", GetType(), string.Empty);
            pluginManager.AddProperty("Affinity.ComboDistanceKm", GetType(), 0.0);
            pluginManager.AddProperty("Affinity.ComboDistanceMiles", GetType(), 0.0);
            pluginManager.AddProperty("Affinity.CarDistanceKm", GetType(), 0.0);
            pluginManager.AddProperty("Affinity.CarDistanceMiles", GetType(), 0.0);
            pluginManager.AddProperty("Affinity.TrackDistanceKm", GetType(), 0.0);
            pluginManager.AddProperty("Affinity.TrackDistanceMiles", GetType(), 0.0);
            pluginManager.AddProperty("Affinity.CurrentContextDistanceKm", GetType(), 0.0);
            pluginManager.AddProperty("Affinity.CurrentContextDistanceMiles", GetType(), 0.0);
            pluginManager.AddProperty("Affinity.SessionDistanceKm", GetType(), 0.0);
            pluginManager.AddProperty("Affinity.SessionDistanceMiles", GetType(), 0.0);
            pluginManager.AddProperty("Affinity.DataFilePath", GetType(), _databasePath);
            pluginManager.AddProperty("Affinity.DebugLogPath", GetType(), GetDebugLogPathForSettingsKey(string.Empty));
        }

        public void DataUpdate(PluginManager pluginManager, ref GameData data)
        {
            try
            {
                DateTime now = DateTime.UtcNow;
                if (!data.GameRunning)
                {
                    _gameRuntimeState.Reset();
                }

                pluginManager.SetPropertyValue("Affinity.IsGameRunning", GetType(), data.GameRunning);
                pluginManager.SetPropertyValue("Affinity.DataFilePath", GetType(), _databasePath);
                pluginManager.SetPropertyValue("Affinity.DebugLogPath", GetType(), GetDebugLogPathForSettingsKey(string.Empty));

                if (!data.GameRunning || data.NewData == null)
                {
                    DataStatus = "Waiting for telemetry";
                    IsTelemetryActive = false;
                    bool finalizedTime = AccumulateActiveSessionTime(now);
                    FinalizeActiveSession(refreshSummaries: finalizedTime);
                    ResetActiveSession(clearContext: false);
                    PublishProperties(pluginManager, string.Empty, string.Empty, string.Empty, 0.0, 0.0);
                    _hasLoggedDataError = false;
                    return;
                }

                string gameName = NormalizeContextValue(data.GameName, "Unknown Game");
                IAffinityGameProfile profile = _gameProfiles.Resolve(gameName);
                string carModel = profile.ResolveCarModel(data.NewData, NormalizeContextValue(data.NewData.CarModel, "Unknown Car"));
                string trackName = NormalizeContextValue(data.NewData.TrackName, "Unknown Track");
                string trackNameWithConfig = NormalizeContextValue(data.NewData.TrackNameWithConfig, trackName);
                TelemetryDisposition disposition = profile.EvaluateTelemetry(new AffinityTelemetryContext
                {
                    GameData = data,
                    Status = data.NewData,
                    CarModel = carModel,
                    TrackNameWithConfig = trackNameWithConfig,
                    RuntimeState = _gameRuntimeState
                });
                if (profile.UsesDiagnosticSamples)
                {
                    string path = GetDebugLogPathForSettingsKey(profile.SettingsKey);
                    pluginManager.SetPropertyValue("Affinity.DebugLogPath", GetType(), path);
                    LogDiagnosticSample(profile, data, disposition, path, now);
                }
                if (disposition == TelemetryDisposition.Replay ||
                    disposition == TelemetryDisposition.Inactive)
                {
                    string ignoreReason = disposition == TelemetryDisposition.Replay
                        ? "replay-ignored"
                        : "inactive-ignored";
                    LogTelemetryDebugSnapshot(ignoreReason, data, profile, gameName, carModel, trackNameWithConfig, data.SessionId, data.NewData, -1.0, 0.0, 0, false);
                    DataStatus = disposition == TelemetryDisposition.Replay
                        ? $"Ignoring replay telemetry for {gameName}"
                        : $"Ignoring inactive telemetry for {gameName}";
                    IsTelemetryActive = false;
                    bool finalizedTime = AccumulateActiveSessionTime(now);
                    FinalizeActiveSession(refreshSummaries: finalizedTime);
                    ResetActiveSession(clearContext: false);
                    PublishProperties(pluginManager, gameName, string.Empty, string.Empty, 0.0, 0.0);
                    _hasLoggedDataError = false;
                    return;
                }

                if (!profile.IsSupported)
                {
                    DataStatus = $"Unsupported game: {gameName}";
                    IsTelemetryActive = false;
                    bool finalizedTime = AccumulateActiveSessionTime(now);
                    FinalizeActiveSession(refreshSummaries: finalizedTime);
                    ResetActiveSession(clearContext: false);
                    PublishProperties(pluginManager, gameName, string.Empty, string.Empty, 0.0, 0.0);
                    _hasLoggedDataError = false;
                    return;
                }

                if (disposition == TelemetryDisposition.WaitingForContext)
                {
                    DataStatus = $"Waiting for {gameName} car/track telemetry";
                    IsTelemetryActive = false;
                    bool finalizedTime = AccumulateActiveSessionTime(now);
                    FinalizeActiveSession(refreshSummaries: finalizedTime);
                    ResetActiveSession(clearContext: false);
                    PublishProperties(pluginManager, gameName, string.Empty, string.Empty, 0.0, 0.0);
                    _hasLoggedDataError = false;
                    return;
                }

                if (EnsureGameDebugLoggingConfigured(profile))
                {
                    RefreshGameDebugLoggingOptions();
                }
                pluginManager.SetPropertyValue("Affinity.DebugLogPath", GetType(), GetDebugLogPathForSettingsKey(profile.SettingsKey));

                string contextKey = BuildContextKey(gameName, carModel, trackNameWithConfig);
                TrackDisplay trackDisplay = profile.ResolveTrackDisplay(trackNameWithConfig, _trackDisplayContext);
                Guid sessionId = data.SessionId;
                double absoluteSessionMeters = -1.0;
                int completedLaps = Math.Max(0, data.NewData.CompletedLaps);
                bool shouldDebugTelemetry = ShouldDebugTelemetry(profile);
                DateTime previousSampleUtc = _lastSessionSampleUtc;
                bool activeContextChanged =
                    !string.Equals(_activeContextKey, contextKey, StringComparison.OrdinalIgnoreCase) ||
                    _activeSessionId != sessionId ||
                    data.NewData.IsSessionRestart;
                if (profile is ILiveCounterProfile)
                {
                    long? sequence = profile.TryGetTelemetrySampleSequence(data.NewData, out long packet)
                        ? packet : (long?)null;
                    if (!activeContextChanged && sequence.HasValue && sequence == _liveCounterSequence)
                    {
                        // SimHub can integrate the last speed while physics is frozen.
                        // Don't credit that movement or its time when packets resume.
                        if (!profile.TryGetDistanceCounterMeters(data.NewData, out double repeatedMeters) ||
                            repeatedMeters != _profileCounterLastMeters)
                        {
                            _liveCounterNeedsBaseline = true;
                        }
                        return;
                    }
                    if (!activeContextChanged && (_liveCounterNeedsBaseline || sequence < _liveCounterSequence))
                    {
                        _profileCounterLastMeters = -1;
                        _lastSessionSampleUtc = now;
                    }
                    _liveCounterNeedsBaseline = false;
                    _liveCounterSequence = sequence;
                }

                bool bucketTimeUpdated = AccumulateActiveSessionTime(now, continuingSession: !activeContextChanged);
                bool promotedAccTrackContext = false;
                if (activeContextChanged && !data.NewData.IsSessionRestart)
                {
                    promotedAccTrackContext = TryPromoteAccTrackContext(sessionId, profile, gameName, carModel, trackName, trackNameWithConfig);
                }

                if ((activeContextChanged && !promotedAccTrackContext) || !shouldDebugTelemetry)
                {
                    _debugSpeedDistance.Reset();
                }

                var odometerProfile = profile as IOdometerProfile;
                object rawStatus = shouldDebugTelemetry || odometerProfile != null
                    ? AffinityReplayDetector.GetRawStatusDataObject(data.NewData) : null;
                double? odometerKm = odometerProfile?.ReadOdometerKm(rawStatus);
                if (shouldDebugTelemetry)
                {
                    bool paused = AffinityReplayDetector.TryGetIntegerMemberValue(rawStatus, "GamePaused", out int gamePaused) && gamePaused == 1;
                    long? sampleSequence = profile.TryGetTelemetrySampleSequence(data.NewData, out long resolvedSampleSequence)
                        ? (long?)resolvedSampleSequence
                        : null;
                    _debugSpeedDistance.Update(
                        data.NewData.SpeedKmh,
                        (double)System.Diagnostics.Stopwatch.GetTimestamp() / System.Diagnostics.Stopwatch.Frequency,
                        paused,
                        sampleSequence);
                }

                if (activeContextChanged && !promotedAccTrackContext)
                {
                    FinalizeActiveSession(refreshSummaries: bucketTimeUpdated);

                    double placeholderTrackLengthMeters = data.NewData.TrackLength > 0.0
                        ? data.NewData.TrackLength
                        : data.NewData.ReportedTrackLength;
                    AffinityDistanceSampleContext placeholderStartContext = new AffinityDistanceSampleContext
                    {
                        Status = data.NewData,
                        DistanceMode = profile.DistanceMode,
                        CompletedLaps = completedLaps,
                        TrackLengthMeters = placeholderTrackLengthMeters,
                        SessionStatefulAbsoluteMeters = _sessionStatefulAbsoluteMeters,
                        SessionStartTrackPositionMeters = _sessionStartTrackPositionMeters,
                        LastTrackPositionWithinLapMeters = _lastTrackPositionWithinLapMeters,
                        LastObservedSessionMeters = _lastObservedSessionMeters,
                        LastIgnoredSessionMeters = _lastIgnoredSessionMeters,
                        LastObservedCompletedLaps = _lastObservedCompletedLaps
                    };
                    if (profile.ShouldIgnorePlaceholderSessionStart(placeholderStartContext))
                    {
                        double lastIgnoredSessionMeters = _lastIgnoredSessionMeters;
                        ResetActiveSession(clearContext: false);
                        _lastIgnoredSessionMeters = lastIgnoredSessionMeters;
                        DataStatus = "Waiting for LMU telemetry reset after exit";
                        IsTelemetryActive = false;

                        PublishProperties(
                            pluginManager,
                            CurrentGameName,
                            CurrentTrackName,
                            CurrentCarModel,
                            CurrentContextDistanceKm,
                            SessionDistanceKm);
                        return;
                    }

                    _activeContextKey = contextKey;
                    _activeSessionId = sessionId;
                    _activeStorageSessionUid = Guid.NewGuid().ToString("N");
                    _activeSessionStartedUtc = now;
                    _lapCounterDistanceFloorDisabled = false;
                    _sessionDistanceSource = ResolveSessionDistanceSource(profile, data.NewData);
                    _liveCounterProfile = profile as ILiveCounterProfile;
                    _liveCounterSpeedKmh = data.NewData.SpeedKmh;
                    _odometerState = odometerProfile == null ? null : new AffinityOdometerState
                    {
                        PreviousKm = odometerKm,
                        PreviousSpeedKmh = data.NewData.SpeedKmh,
                        WasPaused = data.GamePaused
                    };
                    _profileCounterSessionMeters = 0.0;
                    _profileCounterLastMeters = _sessionDistanceSource == SessionDistanceSource.ProfileCounter &&
                        profile.TryGetDistanceCounterMeters(data.NewData, out double initialCounterMeters)
                        ? initialCounterMeters : -1.0;
                    _sessionStartTrackPositionMeters = GetSessionStartTrackPositionMeters(profile, data.NewData);
                    _sessionStatefulAbsoluteMeters = 0.0;
                    double sessionTrackLengthMeters = data.NewData.TrackLength > 0.0
                        ? data.NewData.TrackLength
                        : data.NewData.ReportedTrackLength;
                    _lastTrackPositionWithinLapMeters = AffinityGameProfileBase.GetTrackPositionWithinLapMeters(
                        data.NewData,
                        sessionTrackLengthMeters);
                    _previousTrackPositionSample = default;
                    if (_sessionDistanceSource == SessionDistanceSource.Derived &&
                        profile.DistanceMode == AffinityDistanceMode.StatefulDerived)
                    {
                        profile.UpdateTrackPositionDeltaMeters(data.NewData, 0.0, ref _previousTrackPositionSample);
                    }
                    _sessionLapCounterDistanceBaselineMeters = GetLapCounterDistanceBaselineMeters(
                        completedLaps,
                        sessionTrackLengthMeters,
                        _lastTrackPositionWithinLapMeters);
                    _sessionDistanceOriginMeters = ShouldUseZeroSessionOrigin(profile, _sessionDistanceSource)
                        ? 0.0
                        : GetAbsoluteSessionDistanceMeters(profile, data.NewData, _sessionDistanceSource);
                    _lastObservedSessionMeters = 0.0;
                    _lastObservedCompletedLaps = completedLaps;
                    _lastSessionSampleUtc = now;
                    _activeSessionUsedTimeSeconds = 0.0;
                    SessionDistanceKm = 0.0;
                    TrackBucket activeBucket = GetOrCreateTrackBucket(gameName, carModel, trackName, trackNameWithConfig);
                    CacheOtherComboDistances(activeBucket, trackDisplay.Aliases);
                    UpdateCurrentContextTotals(activeBucket);
                    DataStatus = "Tracking session distance and time";
                    IsTelemetryActive = true;

                    if (shouldDebugTelemetry)
                    {
                        LogTelemetryDebugSnapshot("session-start", data, profile, gameName, carModel, trackNameWithConfig, sessionId, data.NewData, -1.0, 0.0, 0, false);
                    }
                }
                else
                {
                    double trackLengthMeters = data.NewData.TrackLength > 0.0 ? data.NewData.TrackLength : data.NewData.ReportedTrackLength;
                    bool usesStatefulDerivedDistance = profile.DistanceMode == AffinityDistanceMode.StatefulDerived &&
                        _sessionDistanceSource == SessionDistanceSource.Derived;
                    AffinityDistanceSampleContext transientResetContext = new AffinityDistanceSampleContext
                    {
                        Status = data.NewData,
                        DistanceMode = profile.DistanceMode,
                        CompletedLaps = completedLaps,
                        TrackLengthMeters = trackLengthMeters,
                        SessionStatefulAbsoluteMeters = _sessionStatefulAbsoluteMeters,
                        SessionStartTrackPositionMeters = _sessionStartTrackPositionMeters,
                        LastTrackPositionWithinLapMeters = _lastTrackPositionWithinLapMeters,
                        LastObservedSessionMeters = _lastObservedSessionMeters,
                        LastIgnoredSessionMeters = _lastIgnoredSessionMeters,
                        LastObservedCompletedLaps = _lastObservedCompletedLaps
                    };

                    if (usesStatefulDerivedDistance && profile.ShouldIgnoreTransientReset(transientResetContext))
                    {
                        SessionDistanceKm = _lastObservedSessionMeters / MetersPerKilometer;
                        DataStatus = "Ignoring transient iRacing telemetry reset";
                        IsTelemetryActive = true;

                        if (shouldDebugTelemetry)
                        {
                            LogTelemetryDebugSnapshot("transient-zero-drop", data, profile, gameName, carModel, trackNameWithConfig, sessionId, data.NewData, 0.0, _lastObservedSessionMeters, completedLaps - _lastObservedCompletedLaps, false);
                        }

                        PublishProperties(
                            pluginManager,
                            CurrentGameName,
                            CurrentTrackNameWithConfig,
                            CurrentCarModel,
                            CurrentContextDistanceKm,
                            SessionDistanceKm);
                        return;
                    }

                    if (odometerProfile != null)
                    {
                        // Keep the fallback aligned on every frame, even when the counter is healthy.
                        double previousTrackMeters = _sessionStatefulAbsoluteMeters;
                        UpdateStatefulDerivedAbsoluteSessionDistanceMeters(profile, data.NewData, trackLengthMeters);
                        double previousSpeedKmh = _odometerState.PreviousSpeedKmh;
                        double elapsedSeconds = (now - previousSampleUtc).TotalSeconds;
                        double creditedMeters = odometerProfile.UpdateOdometerMeters(
                            _odometerState, odometerKm, _sessionStatefulAbsoluteMeters - previousTrackMeters,
                            data.NewData.SpeedKmh, elapsedSeconds, data.GamePaused, out AffinityOdometerDecision? decision);
                        _profileCounterSessionMeters += creditedMeters;
                        if (shouldDebugTelemetry && decision.HasValue)
                        {
                            _debugOdometer ??= new AffinityOdometerComparison();
                            _debugOdometer.RecordDecision(now, sessionId, _activeStorageSessionUid, decision.Value,
                                creditedMeters, previousSpeedKmh, data.NewData.SpeedKmh, elapsedSeconds,
                                GetDebugMemberValues(rawStatus, RawDataDebugMemberNames));
                        }
                        absoluteSessionMeters = _profileCounterSessionMeters;
                    }
                    else if (_sessionDistanceSource == SessionDistanceSource.ProfileCounter)
                    {
                        absoluteSessionMeters = UpdateProfileCounterDistance(profile, data.NewData, (now - previousSampleUtc).TotalSeconds);
                        // Keep short reconnects out of both the live summaries and SQLite.
                        // Release the whole run, including startup time, at the first metre.
                        if (_liveCounterProfile != null && _lastObservedSessionMeters < MinimumPersistedSessionMeters)
                        {
                            if (absoluteSessionMeters < MinimumPersistedSessionMeters)
                            {
                                absoluteSessionMeters = 0;
                            }
                            else
                            {
                                RecordBucketTime(now, _activeSessionUsedTimeSeconds);
                            }
                        }
                    }
                    else if (usesStatefulDerivedDistance)
                    {
                        absoluteSessionMeters = UpdateStatefulDerivedAbsoluteSessionDistanceMeters(profile, data.NewData, trackLengthMeters);
                    }
                    else
                    {
                        absoluteSessionMeters = GetAbsoluteSessionDistanceMeters(profile, data.NewData, _sessionDistanceSource);
                    }

                    if (absoluteSessionMeters < 0.0)
                    {
                        if (shouldDebugTelemetry && ShouldLogTelemetryHeartbeat())
                        {
                            LogTelemetryDebugSnapshot("distance-unavailable", data, profile, gameName, carModel, trackNameWithConfig, sessionId, data.NewData, -1.0, _lastObservedSessionMeters, completedLaps - _lastObservedCompletedLaps, false);
                        }
                        return;
                    }

                    double sessionMeters = Math.Max(0.0, absoluteSessionMeters - _sessionDistanceOriginMeters);
                    double deltaMeters = sessionMeters - _lastObservedSessionMeters;
                    int lapDelta = completedLaps - _lastObservedCompletedLaps;
                    AffinityDistanceSampleContext preDistanceSampleContext = new AffinityDistanceSampleContext
                    {
                        Status = data.NewData,
                        DistanceMode = profile.DistanceMode,
                        CompletedLaps = completedLaps,
                        LapDelta = lapDelta,
                        TrackLengthMeters = trackLengthMeters,
                        SessionMeters = sessionMeters,
                        DeltaMeters = deltaMeters,
                        SessionStatefulAbsoluteMeters = _sessionStatefulAbsoluteMeters,
                        SessionStartTrackPositionMeters = _sessionStartTrackPositionMeters,
                        LastTrackPositionWithinLapMeters = _lastTrackPositionWithinLapMeters,
                        LastObservedSessionMeters = _lastObservedSessionMeters,
                        LastIgnoredSessionMeters = _lastIgnoredSessionMeters,
                        LastObservedCompletedLaps = _lastObservedCompletedLaps
                    };
                    bool shouldIgnorePreDistanceLapIncrement = profile.ShouldIgnoreLapIncrement(preDistanceSampleContext);
                    bool shouldIgnoreDistanceJumpForIgnoredLapIncrement = ShouldIgnoreDistanceJumpForIgnoredLapIncrement(
                        shouldIgnorePreDistanceLapIncrement,
                        preDistanceSampleContext);
                    bool shouldIgnoreRepeatedIgnoredDistanceJump = ShouldIgnoreRepeatedIgnoredDistanceJump(sessionMeters);
                    bool looksLikeDerivedLapBoundaryWrap = _sessionDistanceSource == SessionDistanceSource.Derived &&
                        trackLengthMeters > 0.0 &&
                        lapDelta == 0 &&
                        _lastObservedSessionMeters > 0.0 &&
                        sessionMeters + (trackLengthMeters * 0.75) < _lastObservedSessionMeters &&
                        sessionMeters + (trackLengthMeters * 1.25) > _lastObservedSessionMeters;
                    bool looksLikeInitialPositionSnap = _sessionDistanceSource != SessionDistanceSource.ProfileCounter &&
                        deltaMeters > 0.0 &&
                        lapDelta == 0 &&
                        completedLaps == 0 &&
                        _lastObservedSessionMeters <= 25.0 &&
                        sessionMeters >= Math.Max(200.0, trackLengthMeters * 0.25) &&
                        !profile.AcceptsInitialPositionSnap &&
                        data.NewData.SpeedKmh < 5.0;
                    TrackBucket bucket = GetOrCreateTrackBucket(gameName, carModel, trackName, trackNameWithConfig);
                    bool bucketUpdated = false;

                    if (looksLikeDerivedLapBoundaryWrap)
                    {
                        _lastIgnoredSessionMeters = -1.0;
                        SessionDistanceKm = _lastObservedSessionMeters / MetersPerKilometer;
                        DataStatus = "Waiting for telemetry sync at line";
                        IsTelemetryActive = true;

                        if (shouldDebugTelemetry)
                        {
                            LogTelemetryDebugSnapshot("lap-wrap-wait", data, profile, gameName, carModel, trackNameWithConfig, sessionId, data.NewData, deltaMeters, sessionMeters, lapDelta, false);
                        }
                    }
                    else if (looksLikeInitialPositionSnap)
                    {
                        _lastIgnoredSessionMeters = -1.0;
                        _lastObservedSessionMeters = sessionMeters;
                        SessionDistanceKm = sessionMeters / MetersPerKilometer;
                        DataStatus = "Ignoring initial telemetry position snap";
                        IsTelemetryActive = true;

                        if (shouldDebugTelemetry)
                        {
                            LogTelemetryDebugSnapshot("initial-snap", data, profile, gameName, carModel, trackNameWithConfig, sessionId, data.NewData, deltaMeters, sessionMeters, lapDelta, true);
                        }
                    }
                    else if (shouldIgnoreDistanceJumpForIgnoredLapIncrement || shouldIgnoreRepeatedIgnoredDistanceJump)
                    {
                        _lastIgnoredSessionMeters = sessionMeters;
                        SessionDistanceKm = _lastObservedSessionMeters / MetersPerKilometer;
                        DataStatus = "Ignoring low-speed telemetry distance jump at line";
                        IsTelemetryActive = true;

                        if (shouldDebugTelemetry)
                        {
                            LogTelemetryDebugSnapshot("lap-distance-ignored", data, profile, gameName, carModel, trackNameWithConfig, sessionId, data.NewData, deltaMeters, sessionMeters, lapDelta, false);
                        }
                    }
                    else if (deltaMeters > 0.0)
                    {
                        _lastIgnoredSessionMeters = -1.0;
                        bucket.TotalDistanceMeters += deltaMeters;
                        bucket.LastUpdatedUtc = DateTime.UtcNow;
                        _pendingMetersSinceSave += deltaMeters;
                        _lastObservedSessionMeters = sessionMeters;
                        SessionDistanceKm = sessionMeters / MetersPerKilometer;
                        bucketUpdated = true;

                        if (shouldDebugTelemetry && ShouldLogTelemetryProgress(deltaMeters, lapDelta, trackLengthMeters))
                        {
                            LogTelemetryDebugSnapshot("progress", data, profile, gameName, carModel, trackNameWithConfig, sessionId, data.NewData, deltaMeters, sessionMeters, lapDelta, false);
                        }
                    }
                    else if (sessionMeters + 1.0 < _lastObservedSessionMeters)
                    {
                        _lastIgnoredSessionMeters = -1.0;
                        _lastObservedSessionMeters = sessionMeters;
                        SessionDistanceKm = sessionMeters / MetersPerKilometer;
                        DataStatus = "Session distance reset detected";
                        IsTelemetryActive = true;

                        if (shouldDebugTelemetry)
                        {
                            LogTelemetryDebugSnapshot("distance-reset", data, profile, gameName, carModel, trackNameWithConfig, sessionId, data.NewData, deltaMeters, sessionMeters, lapDelta, false);
                        }
                    }

                    AffinityDistanceSampleContext postDistanceSampleContext = new AffinityDistanceSampleContext
                    {
                        Status = data.NewData,
                        DistanceMode = profile.DistanceMode,
                        CompletedLaps = completedLaps,
                        LapDelta = lapDelta,
                        TrackLengthMeters = trackLengthMeters,
                        SessionMeters = sessionMeters,
                        DeltaMeters = deltaMeters,
                        SessionStatefulAbsoluteMeters = _sessionStatefulAbsoluteMeters,
                        SessionStartTrackPositionMeters = _sessionStartTrackPositionMeters,
                        LastTrackPositionWithinLapMeters = _lastTrackPositionWithinLapMeters,
                        LastObservedSessionMeters = _lastObservedSessionMeters,
                        LastIgnoredSessionMeters = _lastIgnoredSessionMeters,
                        LastObservedCompletedLaps = _lastObservedCompletedLaps
                    };
                    bool shouldIgnorePostDistanceLapIncrement = profile.ShouldIgnoreLapIncrement(postDistanceSampleContext);

                    if (lapDelta > 0 && shouldIgnorePostDistanceLapIncrement)
                    {
                        _lastObservedCompletedLaps = completedLaps;
                        DataStatus = "Ignoring low-speed telemetry transition at line";
                        IsTelemetryActive = true;

                        if (shouldDebugTelemetry)
                        {
                            LogTelemetryDebugSnapshot("lap-increment-ignored", data, profile, gameName, carModel, trackNameWithConfig, sessionId, data.NewData, deltaMeters, sessionMeters, lapDelta, false);
                        }
                    }
                    else if (lapDelta > 0)
                    {
                        bucket.LastUpdatedUtc = DateTime.UtcNow;
                        _lastObservedCompletedLaps = completedLaps;
                        bucketUpdated = true;

                        if (shouldDebugTelemetry)
                        {
                            LogTelemetryDebugSnapshot("lap-change", data, profile, gameName, carModel, trackNameWithConfig, sessionId, data.NewData, deltaMeters, sessionMeters, lapDelta, false);
                        }
                    }
                    else if (completedLaps < _lastObservedCompletedLaps)
                    {
                        _lastObservedCompletedLaps = completedLaps;
                        DataStatus = "Session counter reset detected";
                        IsTelemetryActive = true;

                        if (shouldDebugTelemetry)
                        {
                            LogTelemetryDebugSnapshot("lap-reset", data, profile, gameName, carModel, trackNameWithConfig, sessionId, data.NewData, deltaMeters, sessionMeters, lapDelta, false);
                        }
                    }

                    if (bucketUpdated)
                    {
                        UpdateCurrentContextTotals(bucket);
                        DataStatus = $"Recorded {CurrentContextDistanceKm:F2} km for {CurrentGameName} / {CurrentCarModel} / {trackDisplay.Name}";
                        IsTelemetryActive = true;

                        RefreshLiveSummariesIfNeeded(force: false);
                    }
                    else if (shouldDebugTelemetry && ShouldLogTelemetryHeartbeat())
                    {
                        LogTelemetryDebugSnapshot("heartbeat", data, profile, gameName, carModel, trackNameWithConfig, sessionId, data.NewData, deltaMeters, sessionMeters, lapDelta, false);
                    }
                }

                ObserveDebugOdometer(profile, shouldDebugTelemetry, odometerKm);
                if (bucketTimeUpdated)
                {
                    RefreshLiveSummariesIfNeeded(force: false);
                }

                CurrentGameName = gameName;
                CurrentCarModel = carModel;
                CurrentTrackName = trackName;
                CurrentTrackNameWithConfig = trackNameWithConfig;
                TrackBucket currentBucket = GetOrCreateTrackBucket(gameName, carModel, trackName, trackNameWithConfig);
                UpdateCurrentContextTotals(currentBucket);
                IsTelemetryActive = true;
                PublishProperties(
                    pluginManager,
                    gameName,
                    trackDisplay.Name,
                    carModel,
                    CurrentContextDistanceKm,
                    SessionDistanceKm);
                _hasLoggedDataError = false;
            }
            catch (Exception ex)
            {
                if (_hasLoggedDataError)
                {
                    return;
                }

                SimHub.Logging.Current.Error($"Affinity - DataUpdate error: {ex}");
                _hasLoggedDataError = true;
            }
        }

        public void End(PluginManager pluginManager)
        {
            _diagnosticWrite.Wait(TimeSpan.FromSeconds(2));
            AccumulateActiveSessionTime(DateTime.UtcNow);
            FinalizeActiveSession(refreshSummaries: false);
            _sqliteRepository?.Dispose();
            _sqliteRepository = null;
            BackupDatabaseFile();
            SaveSettings();
            SimHub.Logging.Current.Info("Affinity - Shutting down");
        }

        internal static string GetAffinityStorageRoot(string commonStorageRoot)
        {
            if (string.IsNullOrWhiteSpace(commonStorageRoot))
            {
                return Path.Combine("PluginsData", "Affinity");
            }

            string trimmedPath = commonStorageRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string pluginsDataRoot = Directory.GetParent(trimmedPath)?.FullName ?? trimmedPath;
            return Path.Combine(pluginsDataRoot, "Affinity");
        }

        internal static void MigrateFileIfNeeded(string targetPath, params string[] candidatePaths)
        {
            if (string.IsNullOrWhiteSpace(targetPath) || File.Exists(targetPath) || candidatePaths == null)
            {
                return;
            }

            string directory = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            foreach (string candidatePath in candidatePaths)
            {
                if (string.IsNullOrWhiteSpace(candidatePath) || !File.Exists(candidatePath))
                {
                    continue;
                }

                File.Move(candidatePath, targetPath);
                return;
            }
        }

        internal static string ResolveLegacyDataPath(string affinityStorageRoot, string commonStorageRoot)
        {
            string affinityPath = Path.Combine(affinityStorageRoot ?? string.Empty, LegacyDataFileName);
            string commonAffinityPath = Path.Combine(commonStorageRoot ?? string.Empty, "Affinity", LegacyDataFileName);
            string commonRootPath = Path.Combine(commonStorageRoot ?? string.Empty, LegacyDataFileName);

            if (File.Exists(affinityPath))
            {
                return affinityPath;
            }

            if (File.Exists(commonAffinityPath))
            {
                return commonAffinityPath;
            }

            if (File.Exists(commonRootPath))
            {
                return commonRootPath;
            }

            return affinityPath;
        }

        internal static void BackupFileIfPresent(string sourcePath, string backupPath)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) ||
                string.IsNullOrWhiteSpace(backupPath) ||
                !File.Exists(sourcePath))
            {
                return;
            }

            string directory = Path.GetDirectoryName(backupPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            const int backupCount = 5;
            for (int index = backupCount; index >= 2; index--)
            {
                string olderBackupPath = backupPath + "." + index;
                string newerBackupPath = backupPath + "." + (index - 1);

                if (File.Exists(olderBackupPath))
                {
                    File.Delete(olderBackupPath);
                }

                if (File.Exists(newerBackupPath))
                {
                    File.Move(newerBackupPath, olderBackupPath);
                }
            }

            string previousSingleBackupPath = backupPath;
            string previousLatestBackupPath = backupPath + ".2";
            if (File.Exists(previousSingleBackupPath) && !File.Exists(previousLatestBackupPath))
            {
                File.Move(previousSingleBackupPath, previousLatestBackupPath);
            }
            else if (File.Exists(previousSingleBackupPath))
            {
                File.Delete(previousSingleBackupPath);
            }

            File.Copy(sourcePath, backupPath + ".1", overwrite: true);
        }

        internal static IReadOnlyList<string> GetSqliteInteropProbePaths(string pluginRoot, string affinityStorageRoot, bool is64BitProcess)
        {
            string architectureFolder = is64BitProcess ? "x64" : "x86";
            string pluginInteropPath = string.IsNullOrWhiteSpace(pluginRoot)
                ? Path.Combine(architectureFolder, SqliteInteropFileName)
                : Path.Combine(pluginRoot, architectureFolder, SqliteInteropFileName);
            string recoveryInteropPath = string.IsNullOrWhiteSpace(affinityStorageRoot)
                ? Path.Combine(SqliteNativeRecoveryFolderName, architectureFolder, SqliteInteropFileName)
                : Path.Combine(affinityStorageRoot, SqliteNativeRecoveryFolderName, architectureFolder, SqliteInteropFileName);

            return new[]
            {
                pluginInteropPath,
                recoveryInteropPath
            };
        }

        internal static bool TryCopySqliteInteropToRecoveryPath(string sourcePath, string recoveryPath)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) ||
                string.IsNullOrWhiteSpace(recoveryPath) ||
                !File.Exists(sourcePath))
            {
                return false;
            }

            string normalizedSourcePath = Path.GetFullPath(sourcePath);
            string normalizedRecoveryPath = Path.GetFullPath(recoveryPath);
            if (string.Equals(normalizedSourcePath, normalizedRecoveryPath, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            string directory = Path.GetDirectoryName(normalizedRecoveryPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.Copy(normalizedSourcePath, normalizedRecoveryPath, overwrite: true);
            return true;
        }

        internal static string BuildSqliteInitializationFailureMessage(Exception ex)
        {
            var builder = new StringBuilder();
            builder.Append("Affinity - Failed to initialize SQLite database. ");
            builder.Append("SQLite native files are missing or unloadable. ");
            builder.Append("Reinstall Affinity, especially after a SimHub update.");

            if (ex != null)
            {
                builder.Append(" Exception: ");
                builder.Append(ex);
            }

            return builder.ToString();
        }

        public Control GetWPFSettingsControl(PluginManager pluginManager)
        {
            return new AffinitySimHub(this)
            {
                DataContext = this
            };
        }

        public System.Windows.Forms.Control GetSettingsControl(PluginManager pluginManager)
        {
            return null;
        }

        internal void SaveSettings()
        {
            try
            {
                string directory = Path.GetDirectoryName(_settingsPath);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                string json = JsonConvert.SerializeObject(Settings, Formatting.Indented);
                File.WriteAllText(_settingsPath, json, Encoding.UTF8);
                SettingsStatus = $"Settings saved at {DateTime.Now.ToShortTimeString()}";
            }
            catch (Exception ex)
            {
                SettingsStatus = "Settings save failed; see SimHub log";
                SimHub.Logging.Current.Error($"Affinity - Failed to save settings: {ex.Message}");
            }
        }

        private void InitializeStoragePaths(PluginManager pluginManager)
        {
            string commonStorageRoot = pluginManager.GetCommonStoragePath();
            string affinityStorageRoot = GetAffinityStorageRoot(commonStorageRoot);
            string commonAffinityStorageRoot = Path.Combine(commonStorageRoot, "Affinity");

            _settingsPath = Path.Combine(affinityStorageRoot, SettingsFileName);
            _databasePath = Path.Combine(affinityStorageRoot, SqliteDataFileName);
            _debugLogPath = Path.Combine(affinityStorageRoot, DebugLogFileName);

            TryMigrateStorageFile(
                _settingsPath,
                Path.Combine(commonAffinityStorageRoot, SettingsFileName),
                Path.Combine(commonStorageRoot, SettingsFileName));
            TryMigrateStorageFile(
                _databasePath,
                Path.Combine(commonAffinityStorageRoot, SqliteDataFileName),
                Path.Combine(commonStorageRoot, SqliteDataFileName));

            _legacyDatabasePath = ResolveLegacyDataPath(affinityStorageRoot, commonStorageRoot);
        }

        private void TryMigrateStorageFile(string targetPath, params string[] candidatePaths)
        {
            try
            {
                MigrateFileIfNeeded(targetPath, candidatePaths);
            }
            catch (Exception ex)
            {
                SimHub.Logging.Current.Warn($"Affinity - Failed to migrate storage file to {targetPath}: {ex.Message}");
            }
        }

        private void BackupDatabaseFile()
        {
            try
            {
                BackupFileIfPresent(_databasePath, _databasePath + ".bak");
            }
            catch (Exception ex)
            {
                SimHub.Logging.Current.Warn($"Affinity - Failed to back up database: {ex.Message}");
            }
        }

        internal void ResetSettings()
        {
            Settings.Reset();
            EnsureDefaultGameDebugLoggingSettings();
            SaveSettings();
            RefreshGameDebugLoggingOptions();
            OnPropertyChanged(nameof(Settings));
            NotifyThemeChanged();
            OnPropertyChanged(nameof(IsDebugLoggingEnabled));
            RefreshDistanceSummaries();
            NotifyDistanceDisplayChanged();
        }

        internal void RefreshDisplaySettings()
        {
            RefreshDistanceSummaries();
            NotifyDistanceDisplayChanged();
        }

        internal void RefreshDistanceSummaries()
        {
            RefreshDistanceSummaries(refreshHistory: true);
        }

        private void RefreshDistanceSummaries(bool refreshHistory)
        {
            AffinitySummarySnapshot snapshot = AffinitySummaryBuilder.BuildSnapshot(
                database: _database,
                displayInMiles: Settings.DisplayInMiles,
                trackDisplayContext: _trackDisplayContext,
                tryResolveGameLogoPath: TryResolveGameLogoPath,
                tryResolveGameLogo: TryLoadGameLogo,
                gameProfiles: _gameProfiles);
            DateTime reference = DateTime.Now;
            AffinityPatternSnapshot patternSnapshot = refreshHistory ? BuildPatternSnapshot(_overviewTab.PeriodKey, reference) : null;
            ExecuteOnUiThread(() =>
            {
                ApplySummarySnapshot(snapshot, refreshHistory ? patternSnapshot : DrivingPatternSnapshot);
                if (refreshHistory)
                {
                    // Include the overview in the same history query when periods match.
                    var byPeriod = GameTabs.ToLookup(tab => tab.SelectedTimePeriodFilterKey);
                    var periods = byPeriod.Select(group => group.Key).Append(_overviewTab.PeriodKey).Distinct();
                    foreach (string period in periods.Where(key => key != GameDistanceTab.TimePeriodAllTime))
                    {
                        ApplyGameTabPeriod(period, byPeriod[period], reference, includeOverview: period == _overviewTab.PeriodKey);
                    }
                }
            });
        }

        internal void ClearSelectedGameTabFilter()
        {
            SelectedGameTab?.ClearFilter();
        }

        internal void ApplySelectedGameTabTimeFilter()
        {
            GameDistanceTab selectedTab = SelectedGameTab;
            if (selectedTab == null)
            {
                return;
            }

            ApplyGameTabPeriod(selectedTab.SelectedTimePeriodFilterKey, new[] { selectedTab }, DateTime.Now);
        }

        internal void ApplyOverviewPeriod(string periodKey)
        {
            DateTime reference = DateTime.Now;
            var patterns = BuildPatternSnapshot(periodKey, reference);
            ApplyGameTabPeriod(periodKey, Array.Empty<GameDistanceTab>(), reference, includeOverview: true);
            DrivingPatternSnapshot = patterns;
        }

        private void ApplyGameTabPeriod(string periodKey, IEnumerable<GameDistanceTab> tabs, DateTime reference, bool includeOverview = false)
        {
            if (!TryGetGameTabTimePeriodUtcRange(periodKey, reference, out DateTime? startUtc, out DateTime? endUtc))
            {
                if (includeOverview)
                    _overviewTab.SetGames(GameDistanceTab.TimePeriodAllTime, GameTabs);
                foreach (var tab in tabs)
                    tab.SetTimePeriodSummaries(tab.RawSummaries);
                return;
            }

            var games = tabs.ToDictionary(t => t.GameName, StringComparer.OrdinalIgnoreCase);
            var rows = _sqliteRepository?.GetGameDistanceSummaries(startUtc, endUtc) ?? new List<DistanceSummary>();
            var periods = AffinitySummaryBuilder.BuildSnapshot(
                rows.Where(r => includeOverview || games.ContainsKey(r.GameName)),
                Settings.DisplayInMiles, _trackDisplayContext, gameProfiles: _gameProfiles)
                .GameTabs.ToDictionary(t => t.GameName, StringComparer.OrdinalIgnoreCase);
            if (includeOverview)
                _overviewTab.SetGames(periodKey, periods.Values);
            foreach (var tab in games.Values)
            {
                periods.TryGetValue(tab.GameName, out GameDistanceTab period);
                tab.SetTimePeriodSummaries(period?.RawSummaries ?? Enumerable.Empty<DistanceSummary>());
            }
        }

        internal static bool TryGetGameTabTimePeriodUtcRange(
            string periodKey,
            DateTime referenceLocal,
            out DateTime? startUtc,
            out DateTime? endUtc)
        {
            DateTime localReference = referenceLocal.Kind == DateTimeKind.Utc
                ? referenceLocal.ToLocalTime()
                : referenceLocal;
            DateTime localStart;
            DateTime localEnd;

            switch (periodKey)
            {
                case GameDistanceTab.TimePeriodThisMonth:
                    localStart = new DateTime(localReference.Year, localReference.Month, 1, 0, 0, 0, DateTimeKind.Local);
                    localEnd = localReference;
                    break;
                case GameDistanceTab.TimePeriodLastMonth:
                    localEnd = new DateTime(localReference.Year, localReference.Month, 1, 0, 0, 0, DateTimeKind.Local);
                    localStart = localEnd.AddMonths(-1);
                    break;
                case GameDistanceTab.TimePeriodLast7Days:
                    localStart = localReference.AddDays(-7);
                    localEnd = localReference;
                    break;
                case GameDistanceTab.TimePeriodLast30Days:
                    localStart = localReference.AddDays(-30);
                    localEnd = localReference;
                    break;
                case AffinityOverviewTab.TimePeriodLast90Days:
                    localStart = localReference.AddDays(-90);
                    localEnd = localReference;
                    break;
                case GameDistanceTab.TimePeriodThisYear:
                    localStart = new DateTime(localReference.Year, 1, 1, 0, 0, 0, DateTimeKind.Local);
                    localEnd = localReference;
                    break;
                default:
                    startUtc = null;
                    endUtc = null;
                    return false;
            }

            startUtc = localStart.ToUniversalTime();
            endUtc = localEnd.ToUniversalTime();
            return true;
        }

        internal static bool TryGetPatternRangeUtcRanges(
            string rangeKey,
            DateTime referenceLocal,
            out DateTime currentStartUtc,
            out DateTime currentEndUtc,
            out DateTime previousStartUtc,
            out DateTime previousEndUtc)
        {
            if (!TryGetGameTabTimePeriodUtcRange(rangeKey, referenceLocal, out var start, out var end))
            {
                currentStartUtc = currentEndUtc = previousStartUtc = previousEndUtc = default;
                return false;
            }

            currentStartUtc = start.Value;
            currentEndUtc = end.Value;
            DateTime localStart = currentStartUtc.ToLocalTime();
            DateTime localEnd = currentEndUtc.ToLocalTime();
            previousEndUtc = currentStartUtc;
            switch (rangeKey)
            {
                case GameDistanceTab.TimePeriodThisMonth:
                    DateTime priorMonth = localStart.AddMonths(-1);
                    previousStartUtc = priorMonth.ToUniversalTime();
                    // Cap month-to-date at the end of the previous month if it was shorter.
                    DateTime priorEnd = priorMonth.Add(localEnd - localStart);
                    if (priorEnd < localStart)
                        previousEndUtc = priorEnd.ToUniversalTime();
                    break;
                case GameDistanceTab.TimePeriodLastMonth:
                    previousStartUtc = localStart.AddMonths(-1).ToUniversalTime();
                    break;
                case GameDistanceTab.TimePeriodThisYear:
                    previousStartUtc = localStart.AddYears(-1).ToUniversalTime();
                    previousEndUtc = localEnd.AddYears(-1).ToUniversalTime();
                    break;
                default:
                    // Rolling periods use local calendar days, including across DST changes.
                    previousStartUtc = localStart.Subtract(localEnd - localStart).ToUniversalTime();
                    break;
            }
            return true;
        }

        private AffinitySettings LoadSettings()
        {
            try
            {
                if (!File.Exists(_settingsPath))
                {
                    return new AffinitySettings();
                }

                string json = File.ReadAllText(_settingsPath, Encoding.UTF8);
                return JsonConvert.DeserializeObject<AffinitySettings>(json) ?? new AffinitySettings();
            }
            catch (Exception ex)
            {
                SimHub.Logging.Current.Warn($"Affinity - Failed to load settings, using defaults: {ex.Message}");
                return new AffinitySettings();
            }
        }

        private AffinityDatabase LoadLegacyDatabase()
        {
            try
            {
                if (!File.Exists(_legacyDatabasePath))
                {
                    return new AffinityDatabase();
                }

                string json = File.ReadAllText(_legacyDatabasePath, Encoding.UTF8);
                return JsonConvert.DeserializeObject<AffinityDatabase>(json) ?? new AffinityDatabase();
            }
            catch (Exception ex)
            {
                SimHub.Logging.Current.Warn($"Affinity - Failed to load legacy database, using empty store: {ex.Message}");
                return new AffinityDatabase();
            }
        }

        internal static AffinityTrackDisplayContext LoadTrackMaps(string simHubDirectory, string affinityStorageRoot = null)
        {
            affinityStorageRoot ??= Path.Combine(simHubDirectory, "PluginsData", "Affinity");
            return new AffinityTrackDisplayContext(
                LoadTrackMap<string>(Path.Combine(simHubDirectory, "ac_track_id_map.json")),
                LoadTrackMap<RaceRoomLayout>(Path.Combine(affinityStorageRoot, "rrre_track_id_map.json")));
        }

        private static Dictionary<string, T> LoadTrackMap<T>(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    return JsonConvert.DeserializeObject<Dictionary<string, T>>(json);
                }
            }
            catch (Exception ex)
            {
                SimHub.Logging.Current.Warn($"Affinity - Failed to load {Path.GetFileName(path)}: {ex.Message}");
            }

            return null;
        }

        private void InitializeDatabase()
        {
            try
            {
                _sqliteRepository = new AffinitySqliteRepository(_databasePath);
                _sqliteRepository.Initialize();

                if (!_sqliteRepository.HasSessionData() && File.Exists(_legacyDatabasePath))
                {
                    AffinityDatabase legacyDatabase = LoadLegacyDatabase();
                    _sqliteRepository.ImportLegacyDatabase(legacyDatabase, DateTime.UtcNow.Date);
                    BackupLegacyDatabaseFile();
                    SimHub.Logging.Current.Info($"Affinity - Migrated distance history from {_legacyDatabasePath} to {_databasePath}");
                }
            }
            catch (Exception ex)
            {
                HandleSqliteInitializationFailure(ex);
            }
        }

        private void BackupLegacyDatabaseFile()
        {
            if (!File.Exists(_legacyDatabasePath))
            {
                return;
            }

            string backupPath = _legacyDatabasePath + ".bak";
            if (File.Exists(backupPath))
            {
                File.Delete(backupPath);
            }

            File.Move(_legacyDatabasePath, backupPath);
        }

        private AffinityDatabase LoadRuntimeDatabase()
        {
            var database = new AffinityDatabase();
            if (_sqliteRepository == null)
            {
                return database;
            }

            foreach (DistanceSummary summary in _sqliteRepository.GetGameDistanceSummaries())
            {
                TrackBucket bucket = GetOrCreateTrackBucket(database, summary.GameName, summary.CarModel, summary.TrackName, summary.TrackNameWithConfig);
                database.Games[summary.GameName].Cars[summary.CarModel].CarDisplayName = summary.CarDisplayName;
                // Only retain explicit labels. A promoted track key should supply its new name.
                bucket.TrackDisplayName = summary.TrackDisplayName == summary.TrackNameWithConfig ? null : summary.TrackDisplayName;
                bucket.TotalDistanceMeters = summary.TotalDistanceKm * MetersPerKilometer;
                bucket.UsedTime = summary.UsedTime;
                bucket.LastUpdatedUtc = summary.LastUpdatedUtc;
            }

            return database;
        }

        private TrackBucket GetOrCreateTrackBucket(string gameName, string carModel, string trackName, string trackNameWithConfig)
        {
            return GetOrCreateTrackBucket(_database, gameName, carModel, trackName, trackNameWithConfig);
        }

        private static TrackBucket GetOrCreateTrackBucket(AffinityDatabase database, string gameName, string carModel, string trackName, string trackNameWithConfig)
        {
            if (database == null)
            {
                database = new AffinityDatabase();
            }

            if (!database.Games.TryGetValue(gameName, out GameBucket gameBucket))
            {
                gameBucket = new GameBucket();
                database.Games[gameName] = gameBucket;
            }

            if (!gameBucket.Cars.TryGetValue(carModel, out CarBucket carBucket))
            {
                carBucket = new CarBucket();
                gameBucket.Cars[carModel] = carBucket;
            }

            if (!carBucket.Tracks.TryGetValue(trackNameWithConfig, out TrackBucket trackBucket))
            {
                trackBucket = new TrackBucket
                {
                    GameName = gameName,
                    CarModel = carModel,
                    TrackName = trackName,
                    TrackNameWithConfig = trackNameWithConfig,
                    CreatedUtc = DateTime.UtcNow,
                    LastUpdatedUtc = DateTime.UtcNow
                };
                carBucket.Tracks[trackNameWithConfig] = trackBucket;
            }

            return trackBucket;
        }

        private void UpdateCurrentContextTotals(TrackBucket active)
        {
            CurrentContextDistanceKm = (active.TotalDistanceMeters + _aliasDistanceMeters) / MetersPerKilometer;
            CurrentContextUsedTime = active.UsedTime + _aliasUsedTime;
        }

        private void CacheOtherComboDistances(TrackBucket active, IReadOnlyList<string> aliases = null)
        {
            // Only the active combo changes while driving. Add it back when publishing each sample.
            GameBucket game = _database.Games[active.GameName];
            CarBucket car = game.Cars[active.CarModel];
            _aliasDistanceMeters = 0;
            _aliasUsedTime = 0;
            double otherTracksMeters = 0;
            foreach (TrackBucket track in car.Tracks.Values)
            {
                if (ReferenceEquals(track, active))
                    continue;
                if (aliases != null && aliases.Contains(track.TrackNameWithConfig, StringComparer.OrdinalIgnoreCase))
                {
                    _aliasDistanceMeters += track.TotalDistanceMeters;
                    _aliasUsedTime += track.UsedTime;
                }
                else
                {
                    otherTracksMeters += track.TotalDistanceMeters;
                }
            }

            double otherCarsMeters = 0;
            var layoutKeys = aliases ?? new[] { active.TrackNameWithConfig };
            foreach (CarBucket otherCar in game.Cars.Values)
            {
                if (ReferenceEquals(otherCar, car))
                    continue;
                foreach (string key in layoutKeys)
                {
                    if (otherCar.Tracks.TryGetValue(key, out TrackBucket track))
                        otherCarsMeters += track.TotalDistanceMeters;
                }
            }

            _carDistanceOnOtherTracksKm = otherTracksMeters / MetersPerKilometer;
            _trackDistanceInOtherCarsKm = otherCarsMeters / MetersPerKilometer;
        }

        private bool TryPromoteAccTrackContext(
            Guid sessionId,
            IAffinityGameProfile profile,
            string rawGameName,
            string carModel,
            string trackName,
            string trackNameWithConfig)
        {
            if (profile == null ||
                _activeSessionId == Guid.Empty ||
                _activeSessionId != sessionId ||
                !string.Equals(CurrentGameName, rawGameName, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(CurrentCarModel, carModel, StringComparison.OrdinalIgnoreCase) ||
                !profile.CanPromoteTrackContext(CurrentTrackNameWithConfig, trackNameWithConfig))
            {
                return false;
            }

            TrackBucket promotedBucket = PromoteTrackBucket(
                _database,
                rawGameName,
                carModel,
                CurrentTrackNameWithConfig,
                trackName,
                trackNameWithConfig);
            if (promotedBucket == null)
            {
                return false;
            }

            CurrentTrackName = trackName;
            CurrentTrackNameWithConfig = trackNameWithConfig;
            _activeContextKey = BuildContextKey(rawGameName, carModel, trackNameWithConfig);
            CacheOtherComboDistances(promotedBucket);
            UpdateCurrentContextTotals(promotedBucket);
            return true;
        }

        private static TrackBucket PromoteTrackBucket(
            AffinityDatabase database,
            string gameName,
            string carModel,
            string previousTrackNameWithConfig,
            string trackName,
            string trackNameWithConfig)
        {
            if (database?.Games == null ||
                string.IsNullOrWhiteSpace(previousTrackNameWithConfig) ||
                string.IsNullOrWhiteSpace(trackNameWithConfig) ||
                !database.Games.TryGetValue(gameName, out GameBucket gameBucket) ||
                gameBucket?.Cars == null ||
                !gameBucket.Cars.TryGetValue(carModel, out CarBucket carBucket) ||
                carBucket?.Tracks == null ||
                !carBucket.Tracks.TryGetValue(previousTrackNameWithConfig, out TrackBucket previousBucket))
            {
                return null;
            }

            if (string.Equals(previousTrackNameWithConfig, trackNameWithConfig, StringComparison.OrdinalIgnoreCase))
            {
                previousBucket.TrackName = trackName;
                previousBucket.TrackNameWithConfig = trackNameWithConfig;
                return previousBucket;
            }

            if (carBucket.Tracks.TryGetValue(trackNameWithConfig, out TrackBucket promotedBucket))
            {
                if (!ReferenceEquals(previousBucket, promotedBucket))
                {
                    promotedBucket.TotalDistanceMeters += previousBucket.TotalDistanceMeters;
                    promotedBucket.UsedTime += previousBucket.UsedTime;
                    promotedBucket.CreatedUtc = EarlierUtc(promotedBucket.CreatedUtc, previousBucket.CreatedUtc);
                    promotedBucket.LastUpdatedUtc = LaterUtc(promotedBucket.LastUpdatedUtc, previousBucket.LastUpdatedUtc);
                    carBucket.Tracks.Remove(previousTrackNameWithConfig);
                }

                promotedBucket.GameName = gameName;
                promotedBucket.CarModel = carModel;
                promotedBucket.TrackName = trackName;
                promotedBucket.TrackNameWithConfig = trackNameWithConfig;
                return promotedBucket;
            }

            carBucket.Tracks.Remove(previousTrackNameWithConfig);
            previousBucket.GameName = gameName;
            previousBucket.CarModel = carModel;
            previousBucket.TrackName = trackName;
            previousBucket.TrackNameWithConfig = trackNameWithConfig;
            carBucket.Tracks[trackNameWithConfig] = previousBucket;
            return previousBucket;
        }

        private static DateTime EarlierUtc(DateTime left, DateTime right)
        {
            if (left == default)
            {
                return right;
            }

            if (right == default)
            {
                return left;
            }

            return left <= right ? left : right;
        }

        private static DateTime LaterUtc(DateTime left, DateTime right)
        {
            if (left == default)
            {
                return right;
            }

            if (right == default)
            {
                return left;
            }

            return left >= right ? left : right;
        }

        private SessionDistanceSource ResolveSessionDistanceSource(IAffinityGameProfile profile, StatusDataBase status)
        {
            if (profile is IOdometerProfile || profile is ILiveCounterProfile ||
                (profile != null && profile.TryGetDistanceCounterMeters(status, out _)))
            {
                return SessionDistanceSource.ProfileCounter;
            }
            AffinityDistanceMode distanceMode = profile?.DistanceMode ?? AffinityDistanceMode.Automatic;
            if (distanceMode == AffinityDistanceMode.StatefulDerived ||
                distanceMode == AffinityDistanceMode.Derived)
            {
                return SessionDistanceSource.Derived;
            }

            double trackLengthMeters = status?.TrackLength > 0.0 ? status.TrackLength : status?.ReportedTrackLength ?? 0.0;
            double derivedSessionMeters = GetDerivedSessionDistanceMeters(status, trackLengthMeters);
            if (status?.SessionOdo > 0.0)
            {
                double sessionOdoMeters = status.SessionOdo;
                double sessionOdoKilometers = status.SessionOdo * MetersPerKilometer;
                if (derivedSessionMeters >= 0.0)
                {
                    return Math.Abs(sessionOdoMeters - derivedSessionMeters) <= Math.Abs(sessionOdoKilometers - derivedSessionMeters)
                        ? SessionDistanceSource.SessionOdoMeters
                        : SessionDistanceSource.SessionOdoKilometers;
                }

                return status.SessionOdo >= 100.0
                    ? SessionDistanceSource.SessionOdoMeters
                    : SessionDistanceSource.SessionOdoKilometers;
            }

            return derivedSessionMeters >= 0.0
                ? SessionDistanceSource.Derived
                : SessionDistanceSource.Unknown;
        }

        private double GetAbsoluteSessionDistanceMeters(
            IAffinityGameProfile profile,
            StatusDataBase status,
            SessionDistanceSource source)
        {
            if (status == null)
            {
                return -1.0;
            }

            double trackLengthMeters = status.TrackLength > 0.0 ? status.TrackLength : status.ReportedTrackLength;
            switch (source)
            {
                case SessionDistanceSource.ProfileCounter:
                    return _profileCounterSessionMeters;
                case SessionDistanceSource.Derived:
                    if (profile?.DistanceMode == AffinityDistanceMode.StatefulDerived)
                    {
                        return _sessionStatefulAbsoluteMeters;
                    }

                    return GetDerivedSessionDistanceMeters(status, trackLengthMeters);
                case SessionDistanceSource.SessionOdoMeters:
                    return status.SessionOdo > 0.0 ? status.SessionOdo : -1.0;
                case SessionDistanceSource.SessionOdoKilometers:
                    return status.SessionOdo > 0.0 ? status.SessionOdo * MetersPerKilometer : -1.0;
                default:
                    return -1.0;
            }
        }

        private static bool ShouldUseZeroSessionOrigin(
            IAffinityGameProfile profile,
            SessionDistanceSource source)
        {
            return source == SessionDistanceSource.Derived &&
                profile?.DistanceMode == AffinityDistanceMode.Derived;
        }

        private double UpdateProfileCounterDistance(IAffinityGameProfile profile, StatusDataBase status, double seconds)
        {
            if (profile == null || !profile.TryGetDistanceCounterMeters(status, out double currentMeters))
            {
                _profileCounterLastMeters = -1.0;
                return _profileCounterSessionMeters;
            }

            double delta = currentMeters - _profileCounterLastMeters;
            if (_profileCounterLastMeters >= 0 && delta > 0 &&
                (_liveCounterProfile == null || (seconds <= MaxCountedTelemetryGapSeconds &&
                    _liveCounterProfile.IsPlausibleDelta(delta, _liveCounterSpeedKmh, status.SpeedKmh, seconds))))
            {
                _profileCounterSessionMeters += delta;
            }
            _liveCounterSpeedKmh = status.SpeedKmh;
            _profileCounterLastMeters = currentMeters;
            return _profileCounterSessionMeters;
        }

        private void LogDiagnosticSample(IAffinityGameProfile profile, GameData data,
            TelemetryDisposition disposition, string path, DateTime now)
        {
            if (!Settings.EnableDebugLogging || string.IsNullOrEmpty(path) ||
                !Settings.GameDebugLogging.TryGetValue(profile.SettingsKey, out bool enabled) || !enabled ||
                (now - _lastDiagnosticSampleUtc).TotalSeconds < 1 || !_diagnosticWrite.IsCompleted)
            {
                return;
            }

            _lastDiagnosticSampleUtc = now;
            try
            {
                // Capture mutable SimHub values now. Only the immutable line goes to the writer.
                string line = $"{now:o} reason=diagnostic game=\"{data.GameName}\" sessionId={data.SessionId} " +
                    $"gamePaused={data.GamePaused} gameInMenu={data.GameInMenu} disposition={disposition} " +
                    profile.GetDebugTelemetry(data.NewData);
                _diagnosticWrite = Task.Run(() =>
                {
                    try
                    {
                        AppendDebugLine(path, line);
                    }
                    catch (Exception ex)
                    {
                        SimHub.Logging.Current.Warn($"Affinity - Failed to write diagnostic sample: {ex.Message}");
                    }
                });
            }
            catch (Exception ex)
            {
                SimHub.Logging.Current.Warn($"Affinity - Failed to capture diagnostic sample: {ex.Message}");
            }
        }

        private bool ShouldDebugTelemetry(IAffinityGameProfile profile)
        {
            if (!Settings.EnableDebugLogging || profile?.UsesDiagnosticSamples == true)
            {
                return false;
            }

            string settingsKey = profile?.SettingsKey;
            if (string.IsNullOrWhiteSpace(settingsKey))
            {
                return false;
            }

            if (!Settings.GameDebugLogging.TryGetValue(settingsKey, out bool isEnabled))
            {
                Settings.GameDebugLogging[settingsKey] = true;
                return true;
            }

            return isEnabled;
        }

        private bool ShouldLogTelemetryProgress(double deltaMeters, int lapDelta, double trackLengthMeters)
        {
            if (lapDelta != 0)
            {
                return true;
            }

            if (deltaMeters >= Math.Max(100.0, trackLengthMeters * 0.25))
            {
                return true;
            }

            return ShouldLogTelemetryHeartbeat();
        }

        private bool ShouldLogTelemetryHeartbeat()
        {
            DateTime now = DateTime.UtcNow;
            if ((now - _lastTelemetryDebugLogUtc).TotalSeconds < 1.0)
            {
                return false;
            }

            _lastTelemetryDebugLogUtc = now;
            return true;
        }

        private void ObserveDebugOdometer(IAffinityGameProfile profile, bool enabled, double? km)
        {
            if (!enabled || !(profile is IOdometerProfile))
            {
                _debugOdometer = null;
                return;
            }

            _debugOdometer ??= new AffinityOdometerComparison();
            _debugOdometer.Observe(km, SessionDistanceKm * MetersPerKilometer);
        }

        private void LogOdometerSummary(AffinityOdometerComparison comparison)
        {
            try
            {
                IAffinityGameProfile profile = _gameProfiles.Resolve(CurrentGameName);
                string path = GetDebugLogPathForSettingsKey(profile.SettingsKey);
                if (!ShouldDebugTelemetry(profile) || string.IsNullOrWhiteSpace(path))
                {
                    return;
                }

                string line = FormattableString.Invariant(
                    $"{DateTime.UtcNow:o} reason=session-end game=\"{CurrentGameName}\" car=\"{CurrentCarModel}\" track=\"{CurrentTrackNameWithConfig}\" sessionId={_activeSessionId} sessionUid={_activeStorageSessionUid} sessM={SessionDistanceKm * MetersPerKilometer:F2}");
                AppendDebugLine(path, comparison.DrainDecisions() + line + " " + comparison.FormatSummary());
            }
            catch (Exception ex)
            {
                SimHub.Logging.Current.Warn($"Affinity - Failed to write odometer summary: {ex.Message}");
            }
        }

        private static void AppendDebugLine(string path, string line)
        {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.AppendAllText(path, line + Environment.NewLine, Encoding.UTF8);
        }

        private void LogTelemetryDebugSnapshot(
            string reason,
            GameData data,
            IAffinityGameProfile profile,
            string gameName,
            string carModel,
            string trackNameWithConfig,
            Guid sessionId,
            StatusDataBase status,
            double deltaMeters,
            double sessionMeters,
            int lapDelta,
            bool looksLikeInitialPositionSnap)
        {
            try
            {
                string debugLogPath = GetDebugLogPathForSettingsKey(profile?.SettingsKey);
                if (string.IsNullOrWhiteSpace(debugLogPath) || status == null || !ShouldDebugTelemetry(profile))
                {
                    return;
                }

                double trackLengthMeters = status.TrackLength > 0.0 ? status.TrackLength : status.ReportedTrackLength;
                double derivedSessionMeters = GetDerivedSessionDistanceMeters(status, trackLengthMeters);
                double sessionOdoMeters = status.SessionOdo > 0.0 ? status.SessionOdo : -1.0;
                double sessionOdoKilometers = status.SessionOdo > 0.0 ? status.SessionOdo * MetersPerKilometer : -1.0;
                double absoluteSessionMeters = GetAbsoluteSessionDistanceMeters(profile, status, _sessionDistanceSource);
                bool replayDetected = AffinityReplayDetector.IsReplay(data);
                string gameDataIsGameReplay = GetDebugMemberValue(data, "IsGameReplay");
                string gameDataGameReplay = GetDebugMemberValue(data, "GameReplay");
                string gameDataReplayMode = GetDebugMemberValue(data, "ReplayMode");
                string statusIsGameReplay = GetDebugMemberValue(status, "IsGameReplay");
                string statusReplayMode = GetDebugMemberValue(status, "ReplayMode");
                string gameDataType = FormatDebugValue(data.GetType().FullName);
                string statusType = FormatDebugValue(status.GetType().FullName);
                string gameDataExtra = GetDebugMemberValues(data, GameDataDebugMemberNames);
                string statusExtra = GetDebugMemberValues(status, StatusDebugMemberNames);
                object rawData = AffinityReplayDetector.GetRawStatusDataObject(status);
                string rawDataType = FormatDebugValue(rawData?.GetType().FullName);
                string rawDataExtra = GetDebugMemberValues(rawData, RawDataDebugMemberNames);
                long freshnessSequence = 0;
                bool freshnessAvailable = profile?.TryGetTelemetrySampleSequence(status, out freshnessSequence) == true;
                string line = string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    "{0:o} reason={1} game=\"{2}\" car=\"{3}\" track=\"{4}\" sessionId={5} source={6} originM={7:F2} absM={8:F2} sessM={9:F2} deltaM={10:F2} completedLaps={11} lapDelta={12} trackLenM={13:F2} reportedTrackLenM={14:F2} posM={15:F2} posPct={16:F5} sessOdoRaw={17:F5} sessOdoAsM={18:F2} sessOdoAsKmM={19:F2} derivedM={20:F2} speedKmh={21:F2} isRestart={22} initialSnap={23} replayDetected={24} gdIsGameReplay=\"{25}\" gdGameReplay=\"{26}\" gdReplayMode=\"{27}\" sdIsGameReplay=\"{28}\" sdReplayMode=\"{29}\" gdType=\"{30}\" sdType=\"{31}\" gdExtra=\"{32}\" sdExtra=\"{33}\" rawType=\"{34}\" rawExtra=\"{35}\" ams2PlayerViewedParticipantIndex={36} speedEstimateM={37:F2} freshnessSequence={38} freshnessAvailable={39} lapCounterFloorDisabled={40}",
                    DateTime.UtcNow,
                    reason,
                    gameName,
                    carModel,
                    trackNameWithConfig,
                    sessionId,
                    _sessionDistanceSource,
                    _sessionDistanceOriginMeters,
                    absoluteSessionMeters,
                    sessionMeters,
                    deltaMeters,
                    Math.Max(0, status.CompletedLaps),
                    lapDelta,
                    status.TrackLength,
                    status.ReportedTrackLength,
                    status.TrackPositionMeters,
                    status.TrackPositionPercent,
                    status.SessionOdo,
                    sessionOdoMeters,
                    sessionOdoKilometers,
                    derivedSessionMeters,
                    status.SpeedKmh,
                    status.IsSessionRestart,
                    looksLikeInitialPositionSnap,
                    replayDetected,
                    gameDataIsGameReplay,
                    gameDataGameReplay,
                    gameDataReplayMode,
                    statusIsGameReplay,
                    statusReplayMode,
                    gameDataType,
                    statusType,
                    gameDataExtra,
                    statusExtra,
                    rawDataType,
                    rawDataExtra,
                    _gameRuntimeState.Automobilista2PlayerViewedParticipantIndex,
                    _debugSpeedDistance.Meters,
                    freshnessAvailable ? freshnessSequence.ToString(System.Globalization.CultureInfo.InvariantCulture) : "<missing>",
                    freshnessAvailable,
                    _lapCounterDistanceFloorDisabled);

                string profileDebugTelemetry = profile?.GetDebugTelemetry(status);
                if (!string.IsNullOrEmpty(profileDebugTelemetry))
                {
                    line += " " + profileDebugTelemetry;
                }
                if (profile is IOdometerProfile)
                {
                    line = _debugOdometer?.DrainDecisions() + line + " gamePaused=" + data.GamePaused;
                }
                AppendDebugLine(debugLogPath, line);
            }
            catch (Exception ex)
            {
                SimHub.Logging.Current.Warn($"Affinity - Failed to write debug telemetry log: {ex.Message}");
            }
        }

        private double UpdateStatefulDerivedAbsoluteSessionDistanceMeters(
            IAffinityGameProfile profile,
            StatusDataBase status,
            double trackLengthMeters)
        {
            if (status == null || trackLengthMeters <= 0.0)
            {
                return -1.0;
            }

            double trackPositionMeters = AffinityGameProfileBase.GetTrackPositionWithinLapMeters(status, trackLengthMeters);
            if (trackPositionMeters < 0.0)
            {
                return _sessionStatefulAbsoluteMeters;
            }

            if (ShouldIgnoreStatefulStartupPlaceholder(profile, status, trackPositionMeters))
            {
                return _sessionStatefulAbsoluteMeters;
            }

            if (_lastTrackPositionWithinLapMeters < 0.0)
            {
                profile?.UpdateTrackPositionDeltaMeters(status, 0.0, ref _previousTrackPositionSample);
                _lastTrackPositionWithinLapMeters = trackPositionMeters;
                return _sessionStatefulAbsoluteMeters;
            }

            double deltaTrackPositionMeters = trackPositionMeters - _lastTrackPositionWithinLapMeters;
            AffinityDistanceSampleContext lineWrapContext = new AffinityDistanceSampleContext
            {
                Status = status,
                DistanceMode = profile?.DistanceMode ?? AffinityDistanceMode.Automatic,
                CompletedLaps = Math.Max(0, status.CompletedLaps),
                TrackLengthMeters = trackLengthMeters,
                DeltaTrackPositionMeters = deltaTrackPositionMeters,
                SessionStatefulAbsoluteMeters = _sessionStatefulAbsoluteMeters,
                SessionStartTrackPositionMeters = _sessionStartTrackPositionMeters,
                LastTrackPositionWithinLapMeters = _lastTrackPositionWithinLapMeters,
                LastObservedSessionMeters = _lastObservedSessionMeters,
                LastIgnoredSessionMeters = _lastIgnoredSessionMeters,
                LastObservedCompletedLaps = _lastObservedCompletedLaps
            };
            if (profile?.ShouldIgnoreLowSpeedLineWrap(lineWrapContext) == true)
            {
                _lastTrackPositionWithinLapMeters = trackPositionMeters;
                return _sessionStatefulAbsoluteMeters;
            }

            if (deltaTrackPositionMeters < -(trackLengthMeters * 0.5))
            {
                deltaTrackPositionMeters += trackLengthMeters;
            }
            else if (deltaTrackPositionMeters > trackLengthMeters * 0.5)
            {
                deltaTrackPositionMeters -= trackLengthMeters;
            }

            if (profile != null)
            {
                deltaTrackPositionMeters = profile.UpdateTrackPositionDeltaMeters(
                    status,
                    deltaTrackPositionMeters,
                    ref _previousTrackPositionSample);
            }

            if (deltaTrackPositionMeters > 0.0)
            {
                _sessionStatefulAbsoluteMeters += deltaTrackPositionMeters;
            }

            if (profile?.UsesLapCounterDistanceFloor == true &&
                !_lapCounterDistanceFloorDisabled &&
                Math.Max(0, status.CompletedLaps) > 0)
            {
                double lapCounterSessionMeters = Math.Max(
                    0.0,
                    GetDerivedSessionDistanceMeters(status, trackLengthMeters) -
                        _sessionLapCounterDistanceBaselineMeters);
                AffinityDistanceSampleContext floorContext = new AffinityDistanceSampleContext
                {
                    Status = status,
                    DistanceMode = profile.DistanceMode,
                    CompletedLaps = Math.Max(0, status.CompletedLaps),
                    LapDelta = Math.Max(0, status.CompletedLaps) - _lastObservedCompletedLaps,
                    TrackLengthMeters = trackLengthMeters,
                    DeltaTrackPositionMeters = deltaTrackPositionMeters,
                    SessionStatefulAbsoluteMeters = _sessionStatefulAbsoluteMeters,
                    SessionStartTrackPositionMeters = _sessionStartTrackPositionMeters,
                    LapCounterSessionMeters = lapCounterSessionMeters,
                    LastTrackPositionWithinLapMeters = _lastTrackPositionWithinLapMeters,
                    LastObservedSessionMeters = _lastObservedSessionMeters,
                    LastIgnoredSessionMeters = _lastIgnoredSessionMeters,
                    LastObservedCompletedLaps = _lastObservedCompletedLaps
                };
                LapCounterDistanceFloorDecision floorDecision =
                    profile.GetLapCounterDistanceFloorDecision(floorContext);
                if (floorDecision == LapCounterDistanceFloorDecision.DisableForSession)
                {
                    _lapCounterDistanceFloorDisabled = true;
                }
                else if (floorDecision == LapCounterDistanceFloorDecision.Apply)
                {
                    if (lapCounterSessionMeters > _sessionStatefulAbsoluteMeters)
                    {
                        _sessionStatefulAbsoluteMeters = lapCounterSessionMeters;
                    }
                }
            }

            _lastTrackPositionWithinLapMeters = trackPositionMeters;
            return _sessionStatefulAbsoluteMeters;
        }

        private bool ShouldIgnoreStatefulStartupPlaceholder(
            IAffinityGameProfile profile,
            StatusDataBase status,
            double trackPositionMeters)
        {
            if (profile?.UsesStationaryStartupAnchor != true ||
                status == null ||
                Math.Max(0, status.CompletedLaps) != 0 ||
                status.SpeedKmh > 1.0 ||
                _sessionStatefulAbsoluteMeters > 0.0)
            {
                return false;
            }

            bool hasStartupAnchor = _sessionStartTrackPositionMeters > 25.0;
            if (!hasStartupAnchor && trackPositionMeters > 25.0)
            {
                _sessionStartTrackPositionMeters = trackPositionMeters;
                _lastTrackPositionWithinLapMeters = trackPositionMeters;
                return true;
            }

            if (!hasStartupAnchor)
            {
                return false;
            }

            if (trackPositionMeters <= 5.0 ||
                Math.Abs(trackPositionMeters - _sessionStartTrackPositionMeters) <= 5.0)
            {
                _lastTrackPositionWithinLapMeters = _sessionStartTrackPositionMeters;
                return true;
            }

            return false;
        }

        private static double GetDerivedSessionDistanceMeters(StatusDataBase status, double trackLengthMeters)
        {
            if (status == null || trackLengthMeters <= 0.0)
            {
                return -1.0;
            }

            double trackPositionMeters = AffinityGameProfileBase.GetTrackPositionWithinLapMeters(status, trackLengthMeters);
            if (trackPositionMeters < 0.0)
            {
                return -1.0;
            }

            return Math.Max(0, status.CompletedLaps) * trackLengthMeters + trackPositionMeters;
        }

        private static double GetLapCounterDistanceBaselineMeters(
            int completedLaps,
            double trackLengthMeters,
            double trackPositionMeters)
        {
            if (trackLengthMeters <= 0.0)
            {
                return 0.0;
            }

            return (Math.Max(0, completedLaps) * trackLengthMeters) +
                Math.Max(0.0, trackPositionMeters);
        }

        private static double GetSessionStartTrackPositionMeters(
            IAffinityGameProfile profile,
            StatusDataBase status)
        {
            if (profile?.CapturesSessionStartTrackPosition != true || status == null)
            {
                return -1.0;
            }

            double trackLengthMeters = status.TrackLength > 0.0 ? status.TrackLength : status.ReportedTrackLength;
            return AffinityGameProfileBase.GetTrackPositionWithinLapMeters(status, trackLengthMeters);
        }

        private void PublishProperties(PluginManager pluginManager, string gameName, string trackName, string carModel, double totalKm, double sessionKm)
        {
            double totalMiles = totalKm * MetersPerKilometer / MetersPerMile;
            double carKm = IsTelemetryActive ? totalKm + _carDistanceOnOtherTracksKm : 0.0;
            double trackKm = IsTelemetryActive ? totalKm + _trackDistanceInOtherCarsKm : 0.0;
            pluginManager.SetPropertyValue("Affinity.GameName", GetType(), gameName);
            pluginManager.SetPropertyValue("Affinity.TrackName", GetType(), trackName);
            pluginManager.SetPropertyValue("Affinity.CarModel", GetType(), carModel);
            pluginManager.SetPropertyValue("Affinity.ComboDistanceKm", GetType(), IsTelemetryActive ? totalKm : 0.0);
            pluginManager.SetPropertyValue("Affinity.ComboDistanceMiles", GetType(), IsTelemetryActive ? totalMiles : 0.0);
            pluginManager.SetPropertyValue("Affinity.CarDistanceKm", GetType(), carKm);
            pluginManager.SetPropertyValue("Affinity.CarDistanceMiles", GetType(), carKm * MetersPerKilometer / MetersPerMile);
            pluginManager.SetPropertyValue("Affinity.TrackDistanceKm", GetType(), trackKm);
            pluginManager.SetPropertyValue("Affinity.TrackDistanceMiles", GetType(), trackKm * MetersPerKilometer / MetersPerMile);
            pluginManager.SetPropertyValue("Affinity.CurrentContextDistanceKm", GetType(), totalKm);
            pluginManager.SetPropertyValue("Affinity.CurrentContextDistanceMiles", GetType(), totalMiles);
            pluginManager.SetPropertyValue("Affinity.SessionDistanceKm", GetType(), sessionKm);
            pluginManager.SetPropertyValue("Affinity.SessionDistanceMiles", GetType(), sessionKm * MetersPerKilometer / MetersPerMile);
        }

        private void ResetActiveSession(bool clearContext)
        {
            _liveCounterProfile = null;
            _liveCounterSequence = null;
            _liveCounterNeedsBaseline = false;
            _profileCounterLastMeters = -1.0;
            _profileCounterSessionMeters = 0.0;
            _debugSpeedDistance.Reset();
            _lapCounterDistanceFloorDisabled = false;
            _sessionLapCounterDistanceBaselineMeters = 0.0;
            _activeSessionId = Guid.Empty;
            _activeContextKey = string.Empty;
            _activeStorageSessionUid = string.Empty;
            _activeSessionStartedUtc = DateTime.MinValue;
            _activeSessionUsedTimeSeconds = 0.0;
            _sessionDistanceSource = SessionDistanceSource.Unknown;
            _sessionStartTrackPositionMeters = -1.0;
            _sessionStatefulAbsoluteMeters = 0.0;
            _previousTrackPositionSample = default;
            _lastTrackPositionWithinLapMeters = -1.0;
            _sessionDistanceOriginMeters = 0.0;
            _lastObservedSessionMeters = -1.0;
            _lastIgnoredSessionMeters = -1.0;
            _lastObservedCompletedLaps = -1;
            _pendingMetersSinceSave = 0.0;
            _pendingUsedTimeSecondsSinceSave = 0.0;
            _lastSessionSampleUtc = DateTime.MinValue;
            SessionDistanceKm = 0.0;
            CurrentContextDistanceKm = clearContext ? 0.0 : CurrentContextDistanceKm;
            _odometerState = null;
            CurrentContextUsedTime = clearContext ? 0.0 : CurrentContextUsedTime;
        }

        private static string BuildContextKey(string gameName, string carModel, string trackNameWithConfig)
        {
            return $"{gameName}|{carModel}|{trackNameWithConfig}";
        }

        private static string GetDebugMemberValue(object source, string memberName)
        {
            if (!AffinityReplayDetector.TryGetMemberValue(source, memberName, out object value))
            {
                return "<missing>";
            }

            return FormatDebugValue(value);
        }

        private static string GetDebugMemberValues(object source, IEnumerable<string> memberNames)
        {
            if (source == null)
            {
                return "<null-source>";
            }

            if (memberNames == null)
            {
                return "<none>";
            }

            List<string> values = new List<string>();
            HashSet<string> seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string memberName in memberNames)
            {
                if (string.IsNullOrWhiteSpace(memberName) || !seenNames.Add(memberName))
                {
                    continue;
                }

                if (!AffinityReplayDetector.TryGetMemberValue(source, memberName, out object value))
                {
                    continue;
                }

                values.Add(memberName + "=" + FormatDebugValue(value));
            }

            return values.Count > 0
                ? string.Join(",", values)
                : "<none>";
        }

        private static string FormatDebugValue(object value)
        {
            if (value == null)
            {
                return "<null>";
            }

            return value.ToString()
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"");
        }

        private bool ShouldIgnoreDistanceJumpForIgnoredLapIncrement(
            bool shouldIgnoreLapIncrement,
            AffinityDistanceSampleContext context)
        {
            if (context.DeltaMeters <= 0.0 ||
                !shouldIgnoreLapIncrement ||
                context.TrackLengthMeters <= 0.0)
            {
                return false;
            }

            return context.DeltaMeters >= context.TrackLengthMeters * 0.5;
        }

        private bool ShouldIgnoreRepeatedIgnoredDistanceJump(double sessionMeters)
        {
            return _lastIgnoredSessionMeters >= 0.0 &&
                Math.Abs(sessionMeters - _lastIgnoredSessionMeters) <= 1.0;
        }

        private void EnsureDefaultGameDebugLoggingSettings()
        {
            if (Settings.GameDebugLogging == null)
            {
                Settings.GameDebugLogging = new Dictionary<string, bool>();
            }

            RemoveUnsupportedGameDebugLoggingSettings();

            foreach (IAffinityGameProfile profile in _gameProfiles.SupportedProfiles)
            {
                if (!Settings.GameDebugLogging.ContainsKey(profile.SettingsKey))
                {
                    Settings.GameDebugLogging[profile.SettingsKey] = false;
                }
            }
        }

        private bool EnsureGameDebugLoggingConfigured(IAffinityGameProfile profile)
        {
            string settingsKey = profile?.SettingsKey;
            if (string.IsNullOrWhiteSpace(settingsKey))
            {
                return false;
            }

            if (Settings.GameDebugLogging == null)
            {
                Settings.GameDebugLogging = new Dictionary<string, bool>();
            }

            if (!Settings.GameDebugLogging.ContainsKey(settingsKey))
            {
                Settings.GameDebugLogging[settingsKey] = false;
                return true;
            }

            return false;
        }

        private void RefreshGameDebugLoggingOptions()
        {
            GameDebugLoggingOptions.Clear();
            foreach (IAffinityGameProfile profile in _gameProfiles.SupportedProfiles.OrderBy(item => item.DisplayName))
            {
                bool enabled = Settings.GameDebugLogging.TryGetValue(profile.SettingsKey, out bool configured) && configured;
                GameDebugLoggingOptions.Add(new GameDebugLoggingOption(
                    profile.SettingsKey,
                    profile.DisplayName,
                    enabled,
                    UpdateGameDebugLoggingSetting));
            }
        }

        private void UpdateGameDebugLoggingSetting(string settingsKey, bool isEnabled)
        {
            if (string.IsNullOrWhiteSpace(settingsKey))
            {
                return;
            }

            if (Settings.GameDebugLogging == null)
            {
                Settings.GameDebugLogging = new Dictionary<string, bool>();
            }

            Settings.GameDebugLogging[settingsKey] = isEnabled;
        }

        private void RemoveUnsupportedGameDebugLoggingSettings()
        {
            if (Settings.GameDebugLogging == null || Settings.GameDebugLogging.Count == 0)
            {
                return;
            }

            List<string> unsupportedKeys = Settings.GameDebugLogging.Keys
                .Where(settingsKey => !IsSupportedDebugLoggingSettingsKey(settingsKey))
                .ToList();

            foreach (string unsupportedKey in unsupportedKeys)
            {
                Settings.GameDebugLogging.Remove(unsupportedKey);
            }
        }

        private string GetDebugLogPathForSettingsKey(string settingsKey)
        {
            if (string.IsNullOrWhiteSpace(_debugLogPath))
            {
                return string.Empty;
            }

            string directory = Path.GetDirectoryName(_debugLogPath);
            string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(_debugLogPath);
            string extension = Path.GetExtension(_debugLogPath);

            if (string.IsNullOrWhiteSpace(settingsKey))
            {
                return _debugLogPath;
            }

            return Path.Combine(directory ?? string.Empty, $"{fileNameWithoutExtension}.{settingsKey}{extension}");
        }

        private bool IsSupportedDebugLoggingSettingsKey(string settingsKey)
        {
            return _gameProfiles.Resolve(settingsKey).IsSupported;
        }

        private static string NormalizeContextValue(string value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }

        private string GetDisplayTrackNameWithConfig(string gameName, string rawTrackNameWithConfig)
        {
            IAffinityGameProfile profile = _gameProfiles.Resolve(gameName);
            return profile.GetTrackDisplayName(rawTrackNameWithConfig, _trackDisplayContext);
        }

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        private void NotifyDistanceDisplayChanged()
        {
            OnPropertyChanged(nameof(DisplayInMiles));
            OnPropertyChanged(nameof(DisplayInKilometers));
            OnPropertyChanged(nameof(DistanceUnitLabel));
            OnPropertyChanged(nameof(DistanceColumnHeader));
            OnPropertyChanged(nameof(CurrentContextDistanceDisplay));
            OnPropertyChanged(nameof(CurrentContextTotalDisplay));
            OnPropertyChanged(nameof(SessionDistanceDisplay));
            OnPropertyChanged(nameof(CurrentSessionDistanceDisplay));
            OnPropertyChanged(nameof(TotalDistanceDisplay));
            OnPropertyChanged(nameof(CurrentContextUsedTimeDisplay));
            OnPropertyChanged(nameof(TotalUsedTimeDisplay));
        }

        private bool AccumulateActiveSessionTime(DateTime now, bool continuingSession = false)
        {
            // Only a second live frame in the same run confirms a countable interval.
            // A disconnected or replay frame must not add time to a stale reconnect.
            if (_liveCounterProfile != null && !continuingSession)
            {
                return false;
            }

            if (_lastSessionSampleUtc == DateTime.MinValue || string.IsNullOrWhiteSpace(_activeContextKey))
            {
                _lastSessionSampleUtc = now;
                return false;
            }

            double elapsedSeconds = (now - _lastSessionSampleUtc).TotalSeconds;
            _lastSessionSampleUtc = now;
            if (elapsedSeconds <= 0.0 || elapsedSeconds > MaxCountedTelemetryGapSeconds)
            {
                return false;
            }

            _activeSessionUsedTimeSeconds += elapsedSeconds;
            if (_liveCounterProfile != null && _lastObservedSessionMeters < MinimumPersistedSessionMeters)
            {
                return false;
            }

            RecordBucketTime(now, elapsedSeconds);
            return true;
        }

        private void RecordBucketTime(DateTime now, double elapsedSeconds)
        {
            TrackBucket bucket = GetOrCreateTrackBucket(CurrentGameName, CurrentCarModel, CurrentTrackName, CurrentTrackNameWithConfig);
            bucket.UsedTime += elapsedSeconds;
            bucket.LastUpdatedUtc = now;
            _pendingUsedTimeSecondsSinceSave += elapsedSeconds;
            CurrentContextUsedTime = bucket.UsedTime + _aliasUsedTime;
        }

        private void RefreshLiveSummariesIfNeeded(bool force)
        {
            if (!force &&
                _pendingMetersSinceSave < SaveThresholdMeters &&
                _pendingUsedTimeSecondsSinceSave < SaveThresholdUsedTimeSeconds)
            {
                return;
            }

            // Telemetry refreshes live totals only; history queries belong to explicit UI/filter refreshes.
            RefreshDistanceSummaries(refreshHistory: false);
            _pendingMetersSinceSave = 0.0;
            _pendingUsedTimeSecondsSinceSave = 0.0;
        }

        private void FinalizeActiveSession(bool refreshSummaries)
        {
            if (_debugOdometer != null)
            {
                LogOdometerSummary(_debugOdometer);
                _debugOdometer = null;
            }

            if (string.IsNullOrWhiteSpace(_activeStorageSessionUid) ||
                _activeSessionStartedUtc == DateTime.MinValue ||
                _sqliteRepository == null)
            {
                return;
            }

            double sessionDistanceMeters = Math.Max(0.0, SessionDistanceKm * MetersPerKilometer);
            double sessionTimeDrivenSeconds = Math.Max(0.0, _activeSessionUsedTimeSeconds);
            if (!ShouldPersistFinalizedSession(sessionDistanceMeters, sessionTimeDrivenSeconds))
            {
                _pendingMetersSinceSave = 0.0;
                _pendingUsedTimeSecondsSinceSave = 0.0;
                return;
            }

            _sqliteRepository.UpsertSession(
                _activeStorageSessionUid,
                CurrentGameName,
                CurrentCarModel,
                CurrentTrackName,
                CurrentTrackNameWithConfig,
                _activeSessionStartedUtc,
                _lastSessionSampleUtc == DateTime.MinValue ? DateTime.UtcNow : _lastSessionSampleUtc,
                sessionDistanceMeters,
                sessionTimeDrivenSeconds);

            if (refreshSummaries || _liveCounterProfile != null)
            {
                RefreshLiveSummariesIfNeeded(force: true);
            }

            _pendingMetersSinceSave = 0.0;
            _pendingUsedTimeSecondsSinceSave = 0.0;
        }

        private static bool ShouldPersistFinalizedSession(double sessionDistanceMeters, double sessionTimeDrivenSeconds)
        {
            return sessionDistanceMeters >= MinimumPersistedSessionMeters;
        }

        private static string FormatUsedTime(double usedTimeSeconds)
        {
            TimeSpan duration = TimeSpan.FromSeconds(Math.Max(0.0, usedTimeSeconds));
            int totalHours = (int)duration.TotalHours;
            return $"{totalHours:D2}:{duration.Minutes:D2}:{duration.Seconds:D2}";
        }

        internal AffinityPatternSnapshot BuildPatternSnapshot(string periodKey, DateTime referenceLocal)
        {
            bool hasPeriod = TryGetPatternRangeUtcRanges(periodKey, referenceLocal,
                out DateTime currentStartUtc, out DateTime currentEndUtc,
                out DateTime previousStartUtc, out DateTime previousEndUtc);
            if (!hasPeriod)
            {
                currentEndUtc = referenceLocal.ToUniversalTime();
                previousStartUtc = previousEndUtc = DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc);
            }

            var sessions = _sqliteRepository?.GetPatternSessions(previousStartUtc, currentEndUtc)
                ?? new List<AffinitySessionRecord>();
            // Start all-time trends with the first real session, not the database import date.
            if (!hasPeriod)
                currentStartUtc = sessions.Count == 0 ? currentEndUtc : sessions.Min(s => s.StartedUtc);
            foreach (AffinitySessionRecord session in sessions)
            {
                string rawDisplayName = string.IsNullOrWhiteSpace(session.TrackDisplayName)
                    ? session.TrackIdentity
                    : session.TrackDisplayName;
                var display = _gameProfiles.Resolve(session.GameName)
                    .ResolveTrackDisplay(rawDisplayName, _trackDisplayContext);
                session.TrackDisplayName = display.Name;
                session.TrackIdentity = display.SummaryKey ?? session.TrackIdentity;
            }
            List<AffinitySessionRecord> currentSessions = sessions
                .Where(session => session.StartedUtc >= currentStartUtc && session.StartedUtc < currentEndUtc).ToList();
            List<AffinitySessionRecord> previousSessions = sessions
                .Where(session => session.StartedUtc >= previousStartUtc && session.StartedUtc < previousEndUtc).ToList();
            return AffinityPatternBuilder.Build(currentSessions, previousSessions, Settings.DisplayInMiles,
                TimeZoneInfo.Local, CultureInfo.CurrentCulture, currentStartUtc, currentEndUtc);
        }

        private void ApplySummarySnapshot(AffinitySummarySnapshot snapshot, AffinityPatternSnapshot patternSnapshot)
        {
            snapshot = snapshot ?? new AffinitySummarySnapshot();
            TotalDistanceKm = snapshot.TotalDistanceKm;
            TotalUsedTime = snapshot.TotalUsedTime;
            FeaturedGameTab = snapshot.FeaturedGameTab;
            FeaturedTrackSummary = snapshot.FeaturedTrackSummary;
            FeaturedCarSummary = snapshot.FeaturedCarSummary;

            OverallTopSummarySection = CreateTopSummarySection("Top Overall", snapshot);
            OnPropertyChanged(nameof(OverallTopSummarySection));

            DrivingPatternSnapshot = patternSnapshot;
            if (_overviewTab.PeriodKey == GameDistanceTab.TimePeriodAllTime)
                _overviewTab.SetGames(_overviewTab.PeriodKey, snapshot.GameTabs);

            string selectedName = SelectedGameName;
            foreach (GameDistanceTab refreshedTab in snapshot.GameTabs)
            {
                GameDistanceTab previousTab = GameTabs.FirstOrDefault(tab =>
                    string.Equals(tab.GameName, refreshedTab.GameName, StringComparison.OrdinalIgnoreCase));
                if (previousTab != null)
                {
                    refreshedTab.RestoreExplorerState(previousTab);
                }
            }

            GameTabs = snapshot.GameTabs;
            OnPropertyChanged(nameof(GameTabs));

            // Keep the picker stable during live updates, even while the dropdown is open.
            if (!GameOptions.Select(option => option.Key).SequenceEqual(GameTabs.Select(tab => tab.GameName)))
            {
                GameOptions = BuildGameOptions();
                OnPropertyChanged(nameof(GameOptions));
            }

            SelectedGameTab = GameTabs.FirstOrDefault(tab =>
                string.Equals(tab.GameName, selectedName, StringComparison.OrdinalIgnoreCase)) ?? GameTabs.FirstOrDefault();

            foreach (GameDistanceTab tab in GameTabs)
            {
                EnsureGameDebugLoggingConfigured(_gameProfiles.Resolve(tab.GameName));
            }

            RefreshGameDebugLoggingOptions();
        }

        private IReadOnlyList<GameTabFilterOption> BuildGameOptions()
        {
            var options = GameTabs.Select(tab =>
            {
                var profile = _gameProfiles.Resolve(tab.GameName);
                return new GameTabFilterOption(tab.GameName, profile.IsSupported ? profile.DisplayName : tab.GameName);
            }).ToArray();

            // Different telemetry aliases can have separate histories under the same profile.
            var byLabel = options.ToLookup(option => option.DisplayName);
            return options.Select(option => byLabel[option.DisplayName].Count() > 1
                ? new GameTabFilterOption(option.Key, $"{option.DisplayName} ({option.Key})")
                : option).ToArray();
        }

        private static AffinityTopSummarySection CreateTopSummarySection(string header, AffinitySummarySnapshot snapshot)
        {
            snapshot = snapshot ?? new AffinitySummarySnapshot();
            return new AffinityTopSummarySection
            {
                Header = header,
                FeaturedGameTab = snapshot.FeaturedGameTab,
                FeaturedTrackSummary = snapshot.FeaturedTrackSummary,
                FeaturedCarSummary = snapshot.FeaturedCarSummary
            };
        }

        internal static string TryGetGameLogoFileName(string gameName)
        {
            IAffinityGameProfile profile = DefaultGameProfiles.ResolveLogo(gameName);
            return string.IsNullOrWhiteSpace(profile.LogoFileName)
                ? null
                : profile.LogoFileName;
        }

        internal static string TryGetGameLogoPath(string logosDirectory, string gameName)
        {
            string fileName = TryGetGameLogoFileName(gameName);
            if (string.IsNullOrWhiteSpace(logosDirectory) || string.IsNullOrWhiteSpace(fileName))
            {
                return null;
            }

            string fullPath = Path.Combine(logosDirectory, fileName);
            return File.Exists(fullPath)
                ? fullPath
                : null;
        }

        internal string ResolveSimHubLogosDirectory()
        {
            string baseDirectory = AppDomain.CurrentDomain.BaseDirectory ?? string.Empty;
            return string.IsNullOrWhiteSpace(baseDirectory)
                ? string.Empty
                : Path.Combine(baseDirectory, "Logos");
        }

        internal string TryResolveGameLogoPath(string gameName)
        {
            return TryGetGameLogoPath(ResolveSimHubLogosDirectory(), gameName);
        }

        private ImageSource TryLoadGameLogo(string gameName)
        {
            IAffinityGameProfile profile = _gameProfiles.ResolveLogo(gameName);
            string cacheKey = string.IsNullOrWhiteSpace(profile.SettingsKey)
                ? AffinityGameName.Normalize(gameName)
                : profile.SettingsKey;
            if (_gameLogoCache.TryGetValue(cacheKey, out ImageSource cachedLogo))
            {
                return cachedLogo;
            }

            ImageSource logo = LoadBitmapFromPath(TryResolveGameLogoPath(gameName));
            _gameLogoCache[cacheKey] = logo;
            return logo;
        }

        private static void ExecuteOnUiThread(Action action)
        {
            if (action == null)
            {
                return;
            }

            if (Application.Current?.Dispatcher == null || Application.Current.Dispatcher.CheckAccess())
            {
                action();
                return;
            }

            Application.Current.Dispatcher.BeginInvoke(action);
        }

        private static ImageSource LoadBitmapFromPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return null;
            }

            BitmapImage image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri(path, UriKind.Absolute);
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            return image;
        }

        private void EnsureSqliteNativeLibraryReady()
        {
            string affinityStorageRoot = Path.GetDirectoryName(_databasePath);
            IReadOnlyList<string> probePaths = GetSqliteInteropProbePaths(
                AppDomain.CurrentDomain.BaseDirectory,
                affinityStorageRoot,
                Environment.Is64BitProcess);

            if (probePaths.Count >= 2)
            {
                try
                {
                    TryCopySqliteInteropToRecoveryPath(probePaths[0], probePaths[1]);
                }
                catch (Exception ex)
                {
                    SimHub.Logging.Current.Warn($"Affinity - Failed to cache SQLite native library for recovery: {ex.Message}");
                }
            }

            foreach (string probePath in probePaths)
            {
                if (TryLoadSqliteInteropLibrary(probePath))
                {
                    return;
                }
            }
        }

        private void HandleSqliteInitializationFailure(Exception ex)
        {
            SimHub.Logging.Current.Error(BuildSqliteInitializationFailureMessage(ex));
            DataStatus = SqliteUnavailableStatusMessage;
            IsTelemetryActive = false;
            _sqliteRepository?.Dispose();
            _sqliteRepository = null;
        }

        private bool TryLoadSqliteInteropLibrary(string interopPath)
        {
            if (GetModuleHandle(SqliteInteropFileName) != IntPtr.Zero)
            {
                return true;
            }

            if (string.IsNullOrWhiteSpace(interopPath) || !File.Exists(interopPath))
            {
                return false;
            }

            IntPtr moduleHandle = LoadLibrary(interopPath);
            if (moduleHandle != IntPtr.Zero)
            {
                return true;
            }

            int win32Error = Marshal.GetLastWin32Error();
            SimHub.Logging.Current.Warn($"Affinity - Failed to load SQLite native library from {interopPath}: Win32 error {win32Error}");
            return false;
        }

        private static string ResolvePluginVersion()
        {
            Assembly assembly = typeof(AffinityPlugin).Assembly;
            AssemblyInformationalVersionAttribute informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
            if (!string.IsNullOrWhiteSpace(informationalVersion?.InformationalVersion))
            {
                string version = informationalVersion.InformationalVersion.Trim();
                int plusIndex = version.IndexOf('+');
                return plusIndex >= 0
                    ? version.Substring(0, plusIndex)
                    : version;
            }

            return assembly.GetName().Version?.ToString() ?? "0.0.0";
        }
    }
}
