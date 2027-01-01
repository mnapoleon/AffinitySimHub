using System;
using System.Collections.Generic;
using System.Linq;

namespace Affinity
{
    internal sealed class AssettoCorsaProfile : AffinityGameProfileBase
    {
        public AssettoCorsaProfile()
            : base("assettocorsa", "Assetto Corsa", "244210.jpg", "Assetto Corsa")
        {
        }

        public override TrackDisplay ResolveTrackDisplay(
            string rawTrackNameWithConfig,
            AffinityTrackDisplayContext context)
        {
            if (!string.IsNullOrWhiteSpace(rawTrackNameWithConfig) && context?.AssettoCorsaTrackMap != null &&
                context.AssettoCorsaTrackMap.TryGetValue(rawTrackNameWithConfig, out string mappedName))
            {
                return new TrackDisplay(mappedName);
            }

            return new TrackDisplay(rawTrackNameWithConfig);
        }

        public override CircuitDisplayParts GetCircuitDisplayParts(string trackDisplayName)
        {
            return DuplicateCircuitDisplay(trackDisplayName);
        }

        public override string GetDebugTelemetry(GameReaderCommon.StatusDataBase status)
        {
            object raw = AffinityReplayDetector.GetRawStatusDataObject(status);
            AffinityReplayDetector.TryGetMemberValue(raw, "Graphics", out object graphics);
            return "acGraphics=\"" + AssettoCorsaEvoProfile.DebugValues(graphics, new[] { "DistanceTraveled" }) + "\"";
        }
    }

    internal sealed class AssettoCorsaCompetizioneProfile : AffinityGameProfileBase
    {
        public AssettoCorsaCompetizioneProfile()
            : base(
                "assettocorsacompetizione",
                "Assetto Corsa Competizione",
                "805550.jpg",
                "AssettoCorsaCompetizione")
        {
        }

        public override CircuitDisplayParts GetCircuitDisplayParts(string trackDisplayName)
        {
            return DuplicateCircuitDisplay(trackDisplayName);
        }

        public override bool CanPromoteTrackContext(
            string previousTrackNameWithConfig,
            string updatedTrackNameWithConfig)
        {
            if (string.IsNullOrWhiteSpace(previousTrackNameWithConfig) ||
                string.IsNullOrWhiteSpace(updatedTrackNameWithConfig) ||
                string.Equals(
                    previousTrackNameWithConfig.Trim(),
                    updatedTrackNameWithConfig.Trim(),
                    StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (!LooksLikeCompactTrackCode(previousTrackNameWithConfig) ||
                LooksLikeCompactTrackCode(updatedTrackNameWithConfig))
            {
                return false;
            }

            string previousNormalized = AffinityGameName.Normalize(previousTrackNameWithConfig);
            string updatedNormalized = AffinityGameName.Normalize(updatedTrackNameWithConfig);
            if (string.IsNullOrWhiteSpace(previousNormalized) ||
                string.IsNullOrWhiteSpace(updatedNormalized) ||
                updatedNormalized.Length <= previousNormalized.Length)
            {
                return false;
            }

            return updatedNormalized.Contains(previousNormalized);
        }

        private static bool LooksLikeCompactTrackCode(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            string trimmed = value.Trim();
            if (trimmed.IndexOf(' ') >= 0)
            {
                return false;
            }

            foreach (char character in trimmed)
            {
                if (character == '_' || character == '-')
                {
                    continue;
                }

                if (!char.IsLetterOrDigit(character))
                {
                    return false;
                }
            }

            return true;
        }
    }

    internal sealed class AssettoCorsaEvoProfile : AffinityGameProfileBase
    {
        public AssettoCorsaEvoProfile()
            : base("assettocorsaevo", "Assetto Corsa EVO", "3058630.jpg", "Assetto Corsa EVO")
        {
        }

        public override bool TryGetDistanceCounterMeters(GameReaderCommon.StatusDataBase status, out double meters)
        {
            meters = 0.0;
            object raw = AffinityReplayDetector.GetRawStatusDataObject(status);
            if (!AffinityReplayDetector.TryGetMemberValue(raw, "Graphics", out object graphics) ||
                !AffinityReplayDetector.TryGetMemberValue(graphics, "current_km", out object value) || value == null)
            {
                return false;
            }

            try
            {
                double kilometers = Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);
                meters = kilometers * 1000.0;
                return kilometers >= 0.0 && !double.IsNaN(meters) && !double.IsInfinity(meters);
            }
            catch (Exception ex) when (ex is FormatException || ex is InvalidCastException || ex is OverflowException)
            {
                return false;
            }
        }

        public override string GetDebugTelemetry(GameReaderCommon.StatusDataBase status)
        {
            object raw = AffinityReplayDetector.GetRawStatusDataObject(status);
            AffinityReplayDetector.TryGetMemberValue(raw, "Graphics", out object graphics);
            AffinityReplayDetector.TryGetMemberValue(graphics, "session_state", out object session);
            AffinityReplayDetector.TryGetMemberValue(raw, "StaticInfo", out object staticInfo);
            return "evoGraphics=\"" + DebugValues(graphics, new[] { "packetId", "current_km", "DistanceTraveled", "total_km", "total_driving_time_s", "status", "car_location", "is_in_pit_box", "is_in_pit_lane", "current_lap_time_ms", "total_lap_count" }) +
                "\" evoSession=\"" + DebugValues(session, new[] { "time_left_ms", "total_lap", "current_lap", "end_session_flag", "restart_season_enabled", "ui_enable_drive", "ui_enable_setup", "disconnected_from_server" }) +
                "\" evoStatic=\"" + DebugValues(staticInfo, new[] { "session", "event_id", "session_id" }) + "\"";
        }

        internal static string DebugValues(object source, string[] names)
        {
            var values = new System.Collections.Generic.List<string>();
            foreach (string name in names)
            {
                object value;
                string formatted = AffinityReplayDetector.TryGetMemberValue(source, name, out value)
                    ? Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "<null>"
                    : "<missing>";
                values.Add(name + "=" + formatted);
            }
            return string.Join(",", values);
        }
    }

    internal sealed class Automobilista2Profile : AffinityGameProfileBase, IOdometerProfile
    {
        private const int ObservedReplayGameState = 6;
        private const double ResumeWindowSeconds = 0.4;
        private const double MaxResumeTravelSeconds = 0.3;

        public Automobilista2Profile()
            : base("automobilista2", "Automobilista 2", "1066890.jpg", "Automobilista2")
        {
        }

        public override bool CapturesSessionStartTrackPosition => true;

        public override bool AcceptsInitialPositionSnap => true;

        private static double? ReadRawOdometerKm(object rawStatus)
        {
            AffinityReplayDetector.TryGetMemberValue(rawStatus, "mOdometerKM", out object value);
            return value is float single ? (double)single : value as double?;
        }

        public double? ReadOdometerKm(object rawStatus)
        {
            double? km = ReadRawOdometerKm(rawStatus);
            return km >= 0 && !double.IsInfinity(km.Value) ? km : null;
        }

        public double UpdateOdometerMeters(AffinityOdometerState state, double? km,
            double forwardMeters, double speedKmh, double elapsedSeconds, bool paused, out AffinityOdometerDecision? decision)
        {
            decision = null;
            // Allow batched frames and braking between samples. Cap both speed and elapsed
            // time so a long pause cannot turn a lifetime counter jump into a valid delta.
            double speed = ValidSpeedKmh(speedKmh);
            double previousSpeed = ValidSpeedKmh(state.PreviousSpeedKmh);
            double peakSpeed = Math.Max(speed, previousSpeed);
            state.PreviousSpeedKmh = speed;
            double maxDelta = 5.0 + Math.Min(150.0, 2 * peakSpeed / 3.6) * Math.Max(0, Math.Min(10, elapsedSeconds));
            double movement = speed > 1.0 && forwardMeters > 0 && forwardMeters <= maxDelta
                ? forwardMeters : 0;
            double? previousKm = state.PreviousKm;
            state.PreviousKm = km;

            // SimHub keeps updating while paused. Only count time since the first unpaused frame.
            state.SecondsSinceResume = state.WasPaused ? 0.0 : state.SecondsSinceResume + elapsedSeconds;
            state.WasPaused = paused;
            if (paused || elapsedSeconds < 0 || state.SecondsSinceResume > ResumeWindowSeconds ||
                !km.HasValue || !previousKm.HasValue || km < previousKm || state.UsingFallback || speed <= 1.0)
            {
                state.SecondsSinceResume = null;
            }

            if (km.HasValue && km == previousKm)
            {
                // A short run of equal readings can simply be odometer rounding. Require
                // multiple moving frames and five metres before crediting buffered movement.
                if (state.UsingFallback)
                {
                    return movement;
                }

                bool wasMoving = state.PendingTrackMeters > 0;
                if (speed <= 1 || forwardMeters > maxDelta)
                {
                    state.PendingTrackMeters = 0;
                }
                state.PendingTrackMeters += movement;
                if (movement == 0 || !wasMoving || state.PendingTrackMeters < 5.0)
                {
                    return 0;
                }

                state.UsingFallback = true;
                return state.PendingTrackMeters;
            }

            // The recovery interval belongs to the fallback. Discard any native catch-up
            // and use this reading as the next baseline, even after an invalid sample.
            bool useTrack = !km.HasValue || !previousKm.HasValue || state.UsingFallback;
            state.PendingTrackMeters = 0;
            state.UsingFallback = false;
            if (useTrack)
            {
                if (km > previousKm)
                {
                    decision = new AffinityOdometerDecision("fallback-recovery", previousKm.Value, km.Value, maxDelta);
                }
                return movement;
            }

            double delta = (km.Value - previousKm.Value) * 1000.0;
            if (delta > maxDelta)
            {
                // At Indianapolis AMS2 delivered about 267 ms of movement in one frame.
                // Allow one batch, bounded by the slower speed and a small timing tolerance.
                if (state.SecondsSinceResume is double sinceResume)
                {
                    state.SecondsSinceResume = null;
                    double travelSeconds = Math.Min(MaxResumeTravelSeconds, sinceResume + 0.05);
                    double recoveryLimit = Math.Min(speed, previousSpeed) / 3.6 * travelSeconds;
                    if (delta <= recoveryLimit)
                    {
                        decision = new AffinityOdometerDecision("pause-resume", previousKm.Value, km.Value, maxDelta, recoveryLimit);
                        return delta;
                    }
                }

                decision = new AffinityOdometerDecision("above-limit", previousKm.Value, km.Value, maxDelta);
            }
            return delta > 0 && delta <= maxDelta ? delta : 0;
        }

        private static double ValidSpeedKmh(double speedKmh)
        {
            return Math.Abs(speedKmh) <= 540.0 ? Math.Abs(speedKmh) : 0;
        }

        public override string GetDebugTelemetry(GameReaderCommon.StatusDataBase status)
        {
            double? km = ReadRawOdometerKm(AffinityReplayDetector.GetRawStatusDataObject(status));
            return "mOdometerKM=" + (km?.ToString("F6", System.Globalization.CultureInfo.InvariantCulture) ?? "<missing>");
        }

        public override TelemetryDisposition EvaluateTelemetry(AffinityTelemetryContext context)
        {
            TelemetryDisposition disposition = base.EvaluateTelemetry(context);
            if (disposition != TelemetryDisposition.Active)
            {
                return disposition;
            }

            if (AffinityReplayDetector.TryGetBooleanMemberValue(
                    context.Status,
                    "IsInGarage",
                    out bool isInGarage) &&
                isInGarage)
            {
                return TelemetryDisposition.Inactive;
            }

            if (AffinityReplayDetector.TryGetBooleanMemberValue(
                    context.Status,
                    "IsSpectator",
                    out bool isSpectator) &&
                isSpectator)
            {
                return TelemetryDisposition.Inactive;
            }

            object rawData = AffinityReplayDetector.GetRawStatusDataObject(context.Status);
            if (AffinityReplayDetector.TryGetIntegerMemberValue(rawData, "mGameState", out int gameState) &&
                gameState == ObservedReplayGameState)
            {
                return TelemetryDisposition.Inactive;
            }

            if (!AffinityReplayDetector.TryGetIntegerMemberValue(
                    rawData,
                    "mViewedParticipantIndex",
                    out int viewedParticipantIndex) ||
                viewedParticipantIndex < 0 ||
                context.RuntimeState == null)
            {
                return TelemetryDisposition.Active;
            }

            if (context.RuntimeState.Automobilista2PlayerViewedParticipantIndex < 0)
            {
                context.RuntimeState.Automobilista2PlayerViewedParticipantIndex = viewedParticipantIndex;
                return TelemetryDisposition.Active;
            }

            return viewedParticipantIndex != context.RuntimeState.Automobilista2PlayerViewedParticipantIndex
                ? TelemetryDisposition.Inactive
                : TelemetryDisposition.Active;
        }
    }

    internal sealed class IRacingProfile : AffinityGameProfileBase
    {
        public IRacingProfile()
            : base("iracing", "iRacing", "iRacing.jpg", "iRacing")
        {
        }

        public override bool ShouldIgnoreTransientReset(AffinityDistanceSampleContext context)
        {
            if (context.DistanceMode != AffinityDistanceMode.StatefulDerived ||
                context.Status == null ||
                context.LastObservedCompletedLaps <= 0 ||
                context.LastObservedSessionMeters <= Math.Max(100.0, context.TrackLengthMeters * 0.25))
            {
                return false;
            }

            return context.CompletedLaps == 0 &&
                context.Status.SpeedKmh < 1.0 &&
                context.Status.TrackPositionMeters <= 1.0 &&
                context.Status.TrackPositionPercent <= 0.001;
        }

        public override CircuitDisplayParts GetCircuitDisplayParts(string trackDisplayName)
        {
            CircuitDisplayParts parts = base.GetCircuitDisplayParts(trackDisplayName);
            parts.CircuitNameDisplay = ToCircuitTitleCase(parts.CircuitNameDisplay);
            return parts;
        }

        private static string ToCircuitTitleCase(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return value ?? string.Empty;
            }

            string[] words = value.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            for (int index = 0; index < words.Length; index++)
            {
                string word = words[index];
                if (string.Equals(word, "gp", StringComparison.OrdinalIgnoreCase))
                {
                    words[index] = "GP";
                    continue;
                }

                words[index] = char.ToUpperInvariant(word[0]) + word.Substring(1).ToLowerInvariant();
            }

            return string.Join(" ", words);
        }
    }

    internal sealed class LeMansUltimateProfile : AffinityGameProfileBase
    {
        public LeMansUltimateProfile()
            : base("lmu", "Le Mans Ultimate", "2399420.jpg", "LMU")
        {
        }

        internal override bool MatchesNormalizedLogoName(string normalizedGameName)
        {
            return base.MatchesNormalizedLogoName(normalizedGameName) ||
                string.Equals(normalizedGameName, "lemansultimate", StringComparison.Ordinal);
        }

        public override string ResolveCarModel(GameReaderCommon.StatusDataBase status, string fallback)
        {
            return TryGetVehicleModel(status, out string model) ? model : fallback;
        }

        public override string GetDebugTelemetry(GameReaderCommon.StatusDataBase status)
        {
            bool found = TryGetVehicleModel(status, out string model);
            return "lmuCarModel=\"" + (status?.CarModel ?? string.Empty) +
                "\" lmuVehicleModel=\"" + (found ? model : "<missing>") + "\"";
        }

        private static bool TryGetVehicleModel(GameReaderCommon.StatusDataBase status, out string model)
        {
            model = null;
            // SimHub 9.13.13 exposes LMUWrapV2.PlayerNativeTelemetry as TelemInfoV01,
            // whose mVehicleModel field is a fixed-size, null-terminated byte array.
            object raw = AffinityReplayDetector.GetRawStatusDataObject(status);
            if (!AffinityReplayDetector.TryGetMemberValue(raw, "PlayerNativeTelemetry", out object telemetry) ||
                !AffinityReplayDetector.TryGetMemberValue(telemetry, "mVehicleModel", out object value) ||
                !(value is byte[] bytes) || bytes.Length == 0)
            {
                return false;
            }

            int length = Array.IndexOf(bytes, (byte)0);
            if (length < 0)
            {
                length = bytes.Length;
            }

            model = System.Text.Encoding.UTF8.GetString(bytes, 0, length).Trim();
            int modelLength = model.Length;
            while (modelLength > 0 &&
                (char.IsWhiteSpace(model[modelLength - 1]) || char.IsPunctuation(model[modelLength - 1])))
            {
                modelLength--;
            }

            model = model.Substring(0, modelLength);
            return model.Length > 0 &&
                !string.Equals(model, "Unknown Car", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(model, "Unknown", StringComparison.OrdinalIgnoreCase);
        }

        public override TelemetryDisposition EvaluateTelemetry(AffinityTelemetryContext context)
        {
            TelemetryDisposition disposition = base.EvaluateTelemetry(context);
            if (disposition != TelemetryDisposition.Active)
            {
                return disposition;
            }

            return IsUnknownContextValue(context.CarModel, "Unknown Car") ||
                IsUnknownContextValue(context.TrackNameWithConfig, "Unknown Track")
                ? TelemetryDisposition.WaitingForContext
                : TelemetryDisposition.Active;
        }

        public override CircuitDisplayParts GetCircuitDisplayParts(string trackDisplayName)
        {
            return DuplicateCircuitDisplay(trackDisplayName);
        }

        public override bool ShouldIgnoreLapIncrement(AffinityDistanceSampleContext context)
        {
            if (context.Status == null ||
                context.LapDelta <= 0 ||
                context.TrackLengthMeters <= 0.0)
            {
                return false;
            }

            double trackPositionMeters = AffinityGameProfileBase.GetTrackPositionWithinLapMeters(
                context.Status,
                context.TrackLengthMeters);
            bool nearLineAtExit = trackPositionMeters <= Math.Max(100.0, context.TrackLengthMeters * 0.025) ||
                trackPositionMeters >= context.TrackLengthMeters - 5.0;

            return context.CompletedLaps > 0 &&
                context.Status.SpeedKmh < 1.0 &&
                nearLineAtExit &&
                context.LastObservedSessionMeters >= context.TrackLengthMeters;
        }

        public override bool ShouldIgnorePlaceholderSessionStart(AffinityDistanceSampleContext context)
        {
            if (context.Status == null ||
                context.CompletedLaps <= 0 ||
                context.TrackLengthMeters <= 0.0)
            {
                return false;
            }

            double trackPositionMeters = AffinityGameProfileBase.GetTrackPositionWithinLapMeters(
                context.Status,
                context.TrackLengthMeters);
            bool nearLineAtExit = trackPositionMeters <= Math.Max(100.0, context.TrackLengthMeters * 0.025) ||
                trackPositionMeters >= context.TrackLengthMeters - 5.0;
            bool looksLikeNegativeLapBoundarySentinel = trackPositionMeters <= (-context.TrackLengthMeters + 5.0) ||
                context.Status.TrackPositionPercent <= -0.99;
            bool hasIgnoredSessionMarker = context.LastIgnoredSessionMeters >= 0.0;
            bool looksLikeResetSessionOdo = context.Status.SessionOdo >= 0.0 &&
                context.Status.SessionOdo <= 0.01;

            return context.Status.SpeedKmh < 1.0 &&
                (nearLineAtExit || looksLikeNegativeLapBoundarySentinel) &&
                (hasIgnoredSessionMarker || looksLikeResetSessionOdo);
        }

        private static bool IsUnknownContextValue(string value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value) ||
                string.Equals(value.Trim(), fallback, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal sealed class ProjectMotorRacingProfile : AffinityGameProfileBase
    {
        public ProjectMotorRacingProfile()
            : base("projectmotorracing", "Project Motor Racing", "299970.jpg", "Project Motor Racing")
        {
        }

        public override bool CapturesSessionStartTrackPosition => true;

        public override bool UsesStationaryStartupAnchor => true;

        public override bool AcceptsInitialPositionSnap => true;
    }

    internal sealed class RFactor2Profile : AffinityGameProfileBase
    {
        public RFactor2Profile()
            : base("rfactor2", "rFactor 2", "365960.jpg", "RFactor2")
        {
        }

        public override bool ShouldIgnoreLowSpeedLineWrap(AffinityDistanceSampleContext context)
        {
            if (context.Status == null ||
                context.TrackLengthMeters <= 0.0 ||
                Math.Abs(context.DeltaTrackPositionMeters) <= context.TrackLengthMeters * 0.5)
            {
                return false;
            }

            double trackPositionMeters = AffinityGameProfileBase.GetTrackPositionWithinLapMeters(
                context.Status,
                context.TrackLengthMeters);
            bool nearLine = trackPositionMeters <= 5.0 ||
                trackPositionMeters >= context.TrackLengthMeters - 5.0;

            return Math.Max(0, context.CompletedLaps) == 0 &&
                context.Status.SpeedKmh <= 80.0 &&
                nearLine;
        }

        public override bool ShouldIgnoreLapIncrement(AffinityDistanceSampleContext context)
        {
            if (context.Status == null ||
                context.LapDelta <= 0 ||
                context.TrackLengthMeters <= 0.0)
            {
                return false;
            }

            double trackPositionMeters = AffinityGameProfileBase.GetTrackPositionWithinLapMeters(
                context.Status,
                context.TrackLengthMeters);
            bool nearLine = trackPositionMeters <= 5.0 ||
                trackPositionMeters >= context.TrackLengthMeters - 5.0;

            return context.CompletedLaps > 0 &&
                context.Status.SpeedKmh < 5.0 &&
                nearLine &&
                context.LastObservedSessionMeters >= context.TrackLengthMeters;
        }

        public override CircuitDisplayParts GetCircuitDisplayParts(string trackDisplayName)
        {
            return SplitCircuitDisplay(trackDisplayName, "--");
        }
    }

    internal sealed class RichardBurnsRallyProfile : AffinityGameProfileBase
    {
        public RichardBurnsRallyProfile()
            : base("rbr", "Richard Burns Rally", "RBR.jpg", "RBR", "Richard Burns Rally")
        {
        }

        public override bool TryGetDistanceCounterMeters(GameReaderCommon.StatusDataBase status, out double meters)
        {
            meters = status?.StintOdo ?? -1.0;
            // RSF's stage progress and TravelledDistance decrease in reverse. SimHub's
            // StintOdo is the metric movement counter; SessionOdo can be unit-converted.
            return meters >= 0.0 && !double.IsNaN(meters) && !double.IsInfinity(meters);
        }

        public override TelemetryDisposition EvaluateTelemetry(AffinityTelemetryContext context)
        {
            TelemetryDisposition disposition = base.EvaluateTelemetry(context);
            if (disposition != TelemetryDisposition.Active)
            {
                return disposition;
            }

            object raw = AffinityReplayDetector.GetRawStatusDataObject(context.Status);
            if ((AffinityReplayDetector.TryGetBooleanMemberValue(raw, "IsRunning", out bool running) && !running) ||
                (AffinityReplayDetector.TryGetBooleanMemberValue(raw, "RaceDataRead", out bool raceDataRead) && !raceDataRead))
            {
                return TelemetryDisposition.Inactive;
            }

            // Do not fall back to circuit-style lap wraps when the counter is unavailable.
            if (string.IsNullOrWhiteSpace(context.CarModel) ||
                string.Equals(context.CarModel, "Unknown Car", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(context.TrackNameWithConfig) ||
                string.Equals(context.TrackNameWithConfig, "Unknown Track", StringComparison.OrdinalIgnoreCase) ||
                !TryGetDistanceCounterMeters(context.Status, out _))
            {
                return TelemetryDisposition.WaitingForContext;
            }

            return TelemetryDisposition.Active;
        }

        public override string GetDebugTelemetry(GameReaderCommon.StatusDataBase status)
        {
            object raw = AffinityReplayDetector.GetRawStatusDataObject(status);
            return "rbrOdo=\"" + AssettoCorsaEvoProfile.DebugValues(status, new[] { "StintOdo", "StintOdoLocalUnit", "SessionOdo", "SessionOdoLocalUnit" }) +
                "\" rbrStage=\"" + AssettoCorsaEvoProfile.DebugValues(raw, new[] { "IsRunning", "RaceDataRead", "RaceEnded", "RaceTime", "SessionTime", "StageStartCountdown", "DistanceFromStart", "TravelledDistance" }) + "\"";
        }

        public override CircuitDisplayParts GetCircuitDisplayParts(string trackDisplayName)
        {
            return DuplicateCircuitDisplay(trackDisplayName);
        }
    }

    internal sealed class RaceRoomLayout
    {
        public string Circuit { get; set; }
        public string Layout { get; set; }
        public string[] Aliases { get; set; }
    }

    internal sealed class RaceRoomProfile : AffinityGameProfileBase
    {
        private const int ChallengeGameMode = 1;
        private const double SimulationTicksPerSecond = 400.0;
        private const double TrackPositionToleranceMeters = 3.0;
        private const double TrackPositionSpeedFactor = 2.0;

        public RaceRoomProfile()
            : base(
                "raceroomracingexperience",
                "RaceRoom Racing Experience",
                "211500.jpg",
                "RaceRoom Racing Experience",
                "R3E",
                "RRRE")
        {
        }

        public override TrackDisplay ResolveTrackDisplay(
            string rawTrackNameWithConfig,
            AffinityTrackDisplayContext context)
        {
            return context != null && !string.IsNullOrWhiteSpace(rawTrackNameWithConfig) &&
                context.RaceRoomTracks.TryGetValue(rawTrackNameWithConfig, out TrackDisplay display)
                ? display
                : new TrackDisplay(rawTrackNameWithConfig);
        }

        internal static IReadOnlyDictionary<string, TrackDisplay> IndexLayouts(
            IReadOnlyDictionary<string, RaceRoomLayout> layouts)
        {
            var index = new Dictionary<string, TrackDisplay>(StringComparer.OrdinalIgnoreCase);
            if (layouts == null)
                return index;

            foreach (var entry in layouts)
            {
                RaceRoomLayout layout = entry.Value;
                if (!int.TryParse(entry.Key, out int id) || id <= 0 ||
                    string.IsNullOrWhiteSpace(layout?.Circuit) || string.IsNullOrWhiteSpace(layout.Layout))
                    continue;

                // Match the storage comparer so each saved bucket contributes at most once.
                string[] keys = (layout.Aliases ?? Array.Empty<string>()).Append(entry.Key)
                    .Where(key => !string.IsNullOrWhiteSpace(key))
                    .Select(key => key.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                var parts = new CircuitDisplayParts
                {
                    CircuitNameDisplay = layout.Circuit.Trim(),
                    CircuitLayoutDisplay = layout.Layout.Trim()
                };
                var display = new TrackDisplay(
                    $"{parts.CircuitNameDisplay}-{parts.CircuitLayoutDisplay}", entry.Key, keys, parts);
                foreach (string key in keys)
                    index[key] = display;
            }

            return index;
        }

        public override bool UsesLapCounterDistanceFloor => true;

        public override bool TryGetTelemetrySampleSequence(GameReaderCommon.StatusDataBase status, out long sampleSequence)
        {
            sampleSequence = 0;
            object rawData = AffinityReplayDetector.GetRawStatusDataObject(status);
            if (!AffinityReplayDetector.TryGetMemberValue(rawData, "Player", out object player) ||
                !AffinityReplayDetector.TryGetIntegerMemberValue(player, "GameSimulationTicks", out int simulationTicks))
            {
                return false;
            }

            sampleSequence = simulationTicks;
            return true;
        }

        public override double UpdateTrackPositionDeltaMeters(
            GameReaderCommon.StatusDataBase status,
            double normalizedDeltaMeters,
            ref AffinityTrackPositionSample previousSample)
        {
            object rawData = AffinityReplayDetector.GetRawStatusDataObject(status);
            if (!IsChallengeMode(rawData))
            {
                previousSample = default;
                return normalizedDeltaMeters;
            }

            AffinityTrackPositionSample lastSample = previousSample;
            previousSample = default;
            double speedMetersPerSecond = Math.Abs(status.SpeedKmh) / 3.6;
            if (!IsFiniteNonnegative(speedMetersPerSecond) ||
                !AffinityReplayDetector.TryGetMemberValue(rawData, "Player", out object player))
            {
                return 0.0;
            }

            previousSample = new AffinityTrackPositionSample
            {
                SimulationSeconds = AffinityReplayDetector.TryGetMemberValue(player, "GameSimulationTime", out object time) &&
                    time is double simulationSeconds && IsFiniteNonnegative(simulationSeconds) ? (double?)simulationSeconds : null,
                SimulationTicks = AffinityReplayDetector.TryGetIntegerMemberValue(player, "GameSimulationTicks", out int ticks) &&
                    ticks >= 0 ? (int?)ticks : null,
                SpeedMetersPerSecond = speedMetersPerSecond
            };
            double elapsedSeconds = GetElapsedSimulationSeconds(lastSample, previousSample);
            if (elapsedSeconds <= 0.0)
            {
                return 0.0;
            }

            double maximumSpeed = Math.Max(lastSample.SpeedMetersPerSecond, speedMetersPerSecond);
            // Allow for track-position projection and timing differences between telemetry fields.
            double plausibleMeters = TrackPositionToleranceMeters + TrackPositionSpeedFactor * maximumSpeed * elapsedSeconds;
            return normalizedDeltaMeters <= plausibleMeters ? normalizedDeltaMeters : 0.0;
        }

        public override LapCounterDistanceFloorDecision GetLapCounterDistanceFloorDecision(
            AffinityDistanceSampleContext context)
        {
            if (context.CompletedLaps <= context.LastObservedCompletedLaps ||
                IsChallengeMode(AffinityReplayDetector.GetRawStatusDataObject(context.Status)))
            {
                return LapCounterDistanceFloorDecision.Skip;
            }

            string normalizedTrackName = AffinityGameName.Normalize(
                string.Concat(context.Status?.TrackName, " ", context.Status?.TrackNameWithConfig));
            if (!normalizedTrackName.Contains("nordschleifenls"))
            {
                return LapCounterDistanceFloorDecision.Apply;
            }

            bool counterIsFarAheadOfObservedMovement =
                context.LapCounterSessionMeters - context.SessionStatefulAbsoluteMeters > context.TrackLengthMeters * 0.10;

            return counterIsFarAheadOfObservedMovement
                ? LapCounterDistanceFloorDecision.DisableForSession
                : LapCounterDistanceFloorDecision.Apply;
        }

        public override TelemetryDisposition EvaluateTelemetry(AffinityTelemetryContext context)
        {
            TelemetryDisposition disposition = base.EvaluateTelemetry(context);
            if (disposition != TelemetryDisposition.Active)
            {
                return disposition;
            }

            object rawData = AffinityReplayDetector.GetRawStatusDataObject(context.Status);
            if (AffinityReplayDetector.TryGetMemberValue(rawData, "FinishStatus", out object finishStatusValue) &&
                AffinityReplayDetector.TryGetBooleanValue(finishStatusValue, out bool isFinishedStatusActive) &&
                isFinishedStatusActive)
            {
                return TelemetryDisposition.Inactive;
            }

            if (AffinityReplayDetector.TryGetMemberValue(
                    rawData,
                    "GamePlayerInGarage",
                    out object playerInGarageValue) &&
                AffinityReplayDetector.TryGetBooleanValue(playerInGarageValue, out bool isPlayerInGarage) &&
                isPlayerInGarage)
            {
                return TelemetryDisposition.Inactive;
            }

            return TelemetryDisposition.Active;
        }

        private static bool IsChallengeMode(object rawData)
        {
            return AffinityReplayDetector.TryGetIntegerMemberValue(rawData, "GameMode", out int gameMode) &&
                gameMode == ChallengeGameMode;
        }

        private static double GetElapsedSimulationSeconds(
            AffinityTrackPositionSample previous,
            AffinityTrackPositionSample current)
        {
            double? elapsedSeconds = current.SimulationSeconds - previous.SimulationSeconds;
            if (elapsedSeconds.HasValue && elapsedSeconds.Value != 0.0)
            {
                return elapsedSeconds.Value;
            }

            return ((double?)current.SimulationTicks - previous.SimulationTicks) / SimulationTicksPerSecond ?? 0.0;
        }

        private static bool IsFiniteNonnegative(double value)
        {
            return value >= 0.0 && !double.IsInfinity(value);
        }
    }
}
