using GameReaderCommon;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;

namespace Affinity
{
    internal enum TelemetryDisposition
    {
        Active,
        Replay,
        Inactive,
        WaitingForContext
    }

    internal enum AffinityDistanceMode
    {
        Automatic,
        Derived,
        StatefulDerived
    }

    internal enum LapCounterDistanceFloorDecision
    {
        Apply,
        Skip,
        DisableForSession
    }

    internal sealed class CircuitDisplayParts
    {
        public string CircuitNameDisplay { get; set; } = string.Empty;

        public string CircuitLayoutDisplay { get; set; } = string.Empty;
    }

    internal readonly struct TrackDisplay
    {
        public TrackDisplay(string name, string summaryKey = null, IReadOnlyList<string> aliases = null,
            CircuitDisplayParts circuit = null)
        {
            Name = name;
            SummaryKey = summaryKey;
            Aliases = aliases;
            Circuit = circuit;
        }

        public string Name { get; }
        public string SummaryKey { get; }
        public IReadOnlyList<string> Aliases { get; }
        public CircuitDisplayParts Circuit { get; }
    }

    internal sealed class AffinityTrackDisplayContext
    {
        public AffinityTrackDisplayContext(
            IReadOnlyDictionary<string, string> assettoCorsaTrackMap,
            IReadOnlyDictionary<string, RaceRoomLayout> raceRoomTrackMap = null)
        {
            AssettoCorsaTrackMap = assettoCorsaTrackMap;
            RaceRoomTracks = RaceRoomProfile.IndexLayouts(raceRoomTrackMap);
        }

        public IReadOnlyDictionary<string, string> AssettoCorsaTrackMap { get; }

        public IReadOnlyDictionary<string, TrackDisplay> RaceRoomTracks { get; }
    }

    internal sealed class AffinityGameRuntimeState
    {
        public int Automobilista2PlayerViewedParticipantIndex { get; set; } = -1;

        public void Reset()
        {
            Automobilista2PlayerViewedParticipantIndex = -1;
        }
    }

    internal struct AffinityTelemetryContext
    {
        public AffinityTelemetryContext()
        {
            GameData = null;
            Status = null;
            CarModel = string.Empty;
            TrackNameWithConfig = string.Empty;
            RuntimeState = null;
        }

        public GameData GameData { get; set; }

        public StatusDataBase Status { get; set; }

        public string CarModel { get; set; } = string.Empty;

        public string TrackNameWithConfig { get; set; } = string.Empty;

        public AffinityGameRuntimeState RuntimeState { get; set; }
    }

    internal struct AffinityDistanceSampleContext
    {
        public StatusDataBase Status { get; set; }

        public AffinityDistanceMode DistanceMode { get; set; }

        public int CompletedLaps { get; set; }

        public int LapDelta { get; set; }

        public double TrackLengthMeters { get; set; }

        public double DeltaTrackPositionMeters { get; set; }

        public double SessionMeters { get; set; }

        public double DeltaMeters { get; set; }

        public double SessionStatefulAbsoluteMeters { get; set; }

        public double SessionStartTrackPositionMeters { get; set; }

        public double LapCounterSessionMeters { get; set; }

        public double LastTrackPositionWithinLapMeters { get; set; }

        public double LastObservedSessionMeters { get; set; }

        public double LastIgnoredSessionMeters { get; set; }

        public int LastObservedCompletedLaps { get; set; }
    }

    internal struct AffinityTrackPositionSample
    {
        public double? SimulationSeconds { get; set; }

        public int? SimulationTicks { get; set; }

        public double SpeedMetersPerSecond { get; set; }
    }

    internal interface IAffinityGameProfile
    {
        string SettingsKey { get; }

        string DisplayName { get; }

        string LogoFileName { get; }

        bool IsSupported { get; }

        bool Matches(string gameName);

        bool MatchesLogoName(string gameName);

        string ResolveCarModel(StatusDataBase status, string fallback);

        TelemetryDisposition EvaluateTelemetry(AffinityTelemetryContext context);

        TrackDisplay ResolveTrackDisplay(string rawTrackNameWithConfig, AffinityTrackDisplayContext context);

        CircuitDisplayParts GetCircuitDisplayParts(string trackDisplayName);

        bool CanPromoteTrackContext(string previousTrackNameWithConfig, string updatedTrackNameWithConfig);

        AffinityDistanceMode DistanceMode { get; }

        bool CapturesSessionStartTrackPosition { get; }

        bool UsesStationaryStartupAnchor { get; }

        bool AcceptsInitialPositionSnap { get; }

        bool UsesLapCounterDistanceFloor { get; }

        bool UsesDiagnosticSamples { get; }

        bool TryGetTelemetrySampleSequence(StatusDataBase status, out long sampleSequence);

        string GetDebugTelemetry(StatusDataBase status);

        bool TryGetDistanceCounterMeters(StatusDataBase status, out double meters);

        double UpdateTrackPositionDeltaMeters(
            StatusDataBase status,
            double normalizedDeltaMeters,
            ref AffinityTrackPositionSample previousSample);

        LapCounterDistanceFloorDecision GetLapCounterDistanceFloorDecision(AffinityDistanceSampleContext context);

        bool ShouldIgnoreTransientReset(AffinityDistanceSampleContext context);

        bool ShouldIgnoreLowSpeedLineWrap(AffinityDistanceSampleContext context);

        bool ShouldIgnoreLapIncrement(AffinityDistanceSampleContext context);

        bool ShouldIgnorePlaceholderSessionStart(AffinityDistanceSampleContext context);
    }

    // The counter is the sole distance source, even when the first reading is missing.
    internal interface ILiveCounterProfile : IAffinityGameProfile
    {
        bool IsPlausibleDelta(double meters, double previousSpeedKmh, double speedKmh, double seconds);
    }

    internal sealed class AffinityOdometerState
    {
        public double? PreviousKm;
        public double PreviousSpeedKmh;
        public double PendingTrackMeters;
        public bool UsingFallback;
        public bool WasPaused;
        public double? SecondsSinceResume;
    }

    internal readonly struct AffinityOdometerDecision
    {
        public AffinityOdometerDecision(string cause, double previousKm, double currentKm, double limitMeters,
            double? recoveryLimitMeters = null)
        {
            Cause = cause;
            PreviousKm = previousKm;
            CurrentKm = currentKm;
            LimitMeters = limitMeters;
            RecoveryLimitMeters = recoveryLimitMeters;
        }

        public string Cause { get; }
        public double PreviousKm { get; }
        public double CurrentKm { get; }
        public double LimitMeters { get; }
        public double? RecoveryLimitMeters { get; }
    }

    internal interface IOdometerProfile : IAffinityGameProfile
    {
        double? ReadOdometerKm(object rawStatus);

        double UpdateOdometerMeters(AffinityOdometerState state, double? km,
            double forwardMeters, double speedKmh, double elapsedSeconds, bool paused, out AffinityOdometerDecision? decision);
    }

    internal static class TrackDisplayExtensions
    {
        public static string GetTrackDisplayName(this IAffinityGameProfile profile, string rawTrackNameWithConfig,
            AffinityTrackDisplayContext context)
        {
            return profile.ResolveTrackDisplay(rawTrackNameWithConfig, context).Name;
        }
    }

    internal static class AffinityGameName
    {
        public static string Normalize(string gameName)
        {
            if (string.IsNullOrWhiteSpace(gameName))
            {
                return string.Empty;
            }

            StringBuilder builder = new StringBuilder(gameName.Length);
            foreach (char character in gameName)
            {
                if (char.IsLetterOrDigit(character))
                {
                    builder.Append(char.ToLowerInvariant(character));
                }
            }

            return builder.ToString();
        }
    }

    internal abstract class AffinityGameProfileBase : IAffinityGameProfile
    {
        private readonly HashSet<string> _normalizedRuntimeAliases;

        protected AffinityGameProfileBase(
            string settingsKey,
            string displayName,
            string logoFileName,
            params string[] runtimeAliases)
        {
            SettingsKey = settingsKey ?? string.Empty;
            DisplayName = displayName ?? string.Empty;
            LogoFileName = logoFileName ?? string.Empty;
            _normalizedRuntimeAliases = new HashSet<string>(
                (runtimeAliases ?? Array.Empty<string>())
                    .Select(AffinityGameName.Normalize)
                    .Where(alias => !string.IsNullOrWhiteSpace(alias)),
                StringComparer.Ordinal);
        }

        public string SettingsKey { get; }

        public string DisplayName { get; }

        public string LogoFileName { get; }

        public virtual bool IsSupported => true;

        public virtual AffinityDistanceMode DistanceMode => AffinityDistanceMode.StatefulDerived;

        public virtual bool CapturesSessionStartTrackPosition => false;

        public virtual bool UsesStationaryStartupAnchor => false;

        public virtual bool AcceptsInitialPositionSnap => false;

        public virtual bool UsesLapCounterDistanceFloor => false;

        public virtual bool UsesDiagnosticSamples => false;

        public virtual string GetDebugTelemetry(StatusDataBase status) => string.Empty;

        public virtual bool TryGetDistanceCounterMeters(StatusDataBase status, out double meters)
        {
            meters = 0.0;
            return false;
        }

        public virtual bool TryGetTelemetrySampleSequence(StatusDataBase status, out long sampleSequence)
        {
            sampleSequence = 0;
            return false;
        }

        public virtual double UpdateTrackPositionDeltaMeters(
            StatusDataBase status,
            double normalizedDeltaMeters,
            ref AffinityTrackPositionSample previousSample)
        {
            return normalizedDeltaMeters;
        }

        public virtual LapCounterDistanceFloorDecision GetLapCounterDistanceFloorDecision(
            AffinityDistanceSampleContext context)
        {
            return LapCounterDistanceFloorDecision.Apply;
        }

        public bool Matches(string gameName)
        {
            return MatchesNormalized(AffinityGameName.Normalize(gameName));
        }

        public bool MatchesLogoName(string gameName)
        {
            return MatchesNormalizedLogoName(AffinityGameName.Normalize(gameName));
        }

        internal bool MatchesNormalized(string normalizedGameName)
        {
            return !string.IsNullOrWhiteSpace(normalizedGameName) &&
                _normalizedRuntimeAliases.Contains(normalizedGameName);
        }

        internal virtual bool MatchesNormalizedLogoName(string normalizedGameName)
        {
            return MatchesNormalized(normalizedGameName);
        }

        public virtual string ResolveCarModel(StatusDataBase status, string fallback) => fallback;

        public virtual TelemetryDisposition EvaluateTelemetry(AffinityTelemetryContext context)
        {
            return AffinityReplayDetector.IsReplay(context.GameData)
                ? TelemetryDisposition.Replay
                : TelemetryDisposition.Active;
        }

        public virtual TrackDisplay ResolveTrackDisplay(
            string rawTrackNameWithConfig,
            AffinityTrackDisplayContext context)
        {
            return new TrackDisplay(rawTrackNameWithConfig);
        }

        public virtual CircuitDisplayParts GetCircuitDisplayParts(string trackDisplayName)
        {
            return SplitCircuitDisplay(trackDisplayName, "-");
        }

        public virtual bool CanPromoteTrackContext(
            string previousTrackNameWithConfig,
            string updatedTrackNameWithConfig)
        {
            return false;
        }

        public virtual bool ShouldIgnoreTransientReset(AffinityDistanceSampleContext context)
        {
            return false;
        }

        public virtual bool ShouldIgnoreLowSpeedLineWrap(AffinityDistanceSampleContext context)
        {
            return false;
        }

        public virtual bool ShouldIgnoreLapIncrement(AffinityDistanceSampleContext context)
        {
            return false;
        }

        public virtual bool ShouldIgnorePlaceholderSessionStart(AffinityDistanceSampleContext context)
        {
            return false;
        }

        internal static double GetTrackPositionWithinLapMeters(StatusDataBase status, double trackLengthMeters)
        {
            if (status == null || trackLengthMeters <= 0.0)
            {
                return -1.0;
            }

            double trackPositionMeters = status.TrackPositionMeters;
            if (trackPositionMeters > trackLengthMeters + 1.0)
            {
                return trackPositionMeters;
            }

            if (trackPositionMeters < 0.0 && status.TrackPositionPercent > 0.0)
            {
                double trackPositionPercent = status.TrackPositionPercent > 1.0 && status.TrackPositionPercent <= 100.0
                    ? status.TrackPositionPercent / 100.0
                    : status.TrackPositionPercent;
                trackPositionMeters = trackPositionPercent * trackLengthMeters;
            }

            return Math.Max(0.0, Math.Min(trackPositionMeters, trackLengthMeters));
        }

        protected static CircuitDisplayParts DuplicateCircuitDisplay(string trackDisplayName)
        {
            string displayName = trackDisplayName ?? string.Empty;
            return new CircuitDisplayParts
            {
                CircuitNameDisplay = displayName,
                CircuitLayoutDisplay = displayName
            };
        }

        protected static CircuitDisplayParts SplitCircuitDisplay(string trackDisplayName, string separator)
        {
            string normalizedTrackDisplayName = NormalizeCircuitDisplayPart(trackDisplayName);
            if (string.IsNullOrWhiteSpace(trackDisplayName))
            {
                return new CircuitDisplayParts
                {
                    CircuitNameDisplay = normalizedTrackDisplayName,
                    CircuitLayoutDisplay = string.Empty
                };
            }

            int separatorIndex = trackDisplayName.IndexOf(separator, StringComparison.Ordinal);
            if (separatorIndex < 0)
            {
                return new CircuitDisplayParts
                {
                    CircuitNameDisplay = normalizedTrackDisplayName,
                    CircuitLayoutDisplay = string.Empty
                };
            }

            return new CircuitDisplayParts
            {
                CircuitNameDisplay = NormalizeCircuitDisplayPart(trackDisplayName.Substring(0, separatorIndex)),
                CircuitLayoutDisplay = NormalizeCircuitDisplayPart(trackDisplayName.Substring(separatorIndex + separator.Length))
            };
        }

        protected static string NormalizeCircuitDisplayPart(string value)
        {
            return (value ?? string.Empty).Trim().Replace('_', ' ');
        }
    }

    internal sealed class GenericAffinityGameProfile : AffinityGameProfileBase
    {
        public GenericAffinityGameProfile()
            : base(string.Empty, string.Empty, string.Empty)
        {
        }

        public override bool IsSupported => false;

        public override AffinityDistanceMode DistanceMode => AffinityDistanceMode.Automatic;
    }

    internal sealed class AffinityGameProfileRegistry
    {
        private readonly IAffinityGameProfile _fallbackProfile = new GenericAffinityGameProfile();

        public AffinityGameProfileRegistry(IEnumerable<IAffinityGameProfile> supportedProfiles)
        {
            IAffinityGameProfile[] profiles = (supportedProfiles ?? Enumerable.Empty<IAffinityGameProfile>())
                .ToArray();
            SupportedProfiles = new ReadOnlyCollection<IAffinityGameProfile>(profiles);
        }

        public IReadOnlyList<IAffinityGameProfile> SupportedProfiles { get; }

        public static AffinityGameProfileRegistry CreateDefault()
        {
            return new AffinityGameProfileRegistry(new IAffinityGameProfile[]
            {
                new AssettoCorsaProfile(),
                new AssettoCorsaCompetizioneProfile(),
                new AssettoCorsaEvoProfile(),
                new AssettoCorsaRallyProfile(),
                new Automobilista2Profile(),
                new IRacingProfile(),
                new LeMansUltimateProfile(),
                new ProjectMotorRacingProfile(),
                new RFactor2Profile(),
                new RaceRoomProfile(),
                new RichardBurnsRallyProfile()
            });
        }

        public IAffinityGameProfile Resolve(string gameName)
        {
            string normalizedGameName = AffinityGameName.Normalize(gameName);
            for (int index = 0; index < SupportedProfiles.Count; index++)
            {
                IAffinityGameProfile profile = SupportedProfiles[index];
                bool matches = profile is AffinityGameProfileBase profileBase
                    ? profileBase.MatchesNormalized(normalizedGameName)
                    : profile.Matches(gameName);
                if (matches)
                {
                    return profile;
                }
            }

            return _fallbackProfile;
        }

        public IAffinityGameProfile ResolveLogo(string gameName)
        {
            string normalizedGameName = AffinityGameName.Normalize(gameName);
            for (int index = 0; index < SupportedProfiles.Count; index++)
            {
                IAffinityGameProfile profile = SupportedProfiles[index];
                bool matches = profile is AffinityGameProfileBase profileBase
                    ? profileBase.MatchesNormalizedLogoName(normalizedGameName)
                    : profile.MatchesLogoName(gameName);
                if (matches)
                {
                    return profile;
                }
            }

            return _fallbackProfile;
        }
    }
}
