using GameReaderCommon;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using System;

namespace Affinity
{
    internal sealed class AssettoCorsaRallyProfile : AffinityGameProfileBase, ILiveCounterProfile
    {
        public AssettoCorsaRallyProfile()
            : base("assettocorsarally", "Assetto Corsa Rally", "3917090.jpg", "Assetto Corsa Rally")
        {
        }

        public override bool UsesDiagnosticSamples => true;

        public override CircuitDisplayParts GetCircuitDisplayParts(string trackDisplayName)
        {
            return DuplicateCircuitDisplay(trackDisplayName);
        }

        public override bool TryGetDistanceCounterMeters(StatusDataBase status, out double meters)
        {
            // StintOdo stays in metres even when SimHub converts SessionOdo to local units.
            // DistanceTraveled is a route position that wraps and jumps during recoveries.
            meters = status?.StintOdo ?? -1;
            return meters >= 0 && !double.IsInfinity(meters);
        }

        public bool IsPlausibleDelta(double meters, double previousSpeedKmh, double speedKmh, double seconds)
        {
            // Allow for batched readings and braking, with a hard ceiling on travel per second.
            double peakKmh = Math.Max(Math.Abs(previousSpeedKmh), Math.Abs(speedKmh));
            return seconds >= 0 && meters <= 2 + Math.Min(100, 2 * peakKmh / 3.6) * seconds;
        }

        public override bool TryGetTelemetrySampleSequence(StatusDataBase status, out long sampleSequence)
        {
            object raw = AffinityReplayDetector.GetRawStatusDataObject(status);
            AffinityReplayDetector.TryGetMemberValue(raw, "Physics", out object physics);
            bool found = AffinityReplayDetector.TryGetIntegerMemberValue(physics, "PacketId", out int packet);
            sampleSequence = packet;
            return found;
        }

        public override TelemetryDisposition EvaluateTelemetry(AffinityTelemetryContext context)
        {
            var data = context.GameData;
            var status = context.Status;
            object raw = AffinityReplayDetector.GetRawStatusDataObject(status);
            AffinityReplayDetector.TryGetMemberValue(raw, "Graphics", out object graphics);
            AffinityReplayDetector.TryGetMemberValue(graphics, "Status", out object state);
            // ACR reports AC_OFF even while driving. A stopped clock can be rollout,
            // and a clock reset may just be the circuit timing line.
            if (base.EvaluateTelemetry(context) == TelemetryDisposition.Replay ||
                string.Equals(state?.ToString(), "AC_REPLAY", StringComparison.OrdinalIgnoreCase) ||
                IsSet(graphics, "ReplayTimeMultiplier"))
            {
                return TelemetryDisposition.Replay;
            }

            if (data?.GamePaused == true || data?.GameInMenu == true || IsSet(data, "Spectating") ||
                status?.Spectating == true || IsSet(status, "IsSpectator") || IsSet(status, "IsInGarage") ||
                IsSet(graphics, "IsSetupMenuVisible") ||
                string.Equals(state?.ToString(), "AC_PAUSE", StringComparison.OrdinalIgnoreCase))
            {
                return TelemetryDisposition.Inactive;
            }

            if (string.IsNullOrWhiteSpace(context.CarModel) ||
                string.Equals(context.CarModel, "Unknown Car", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(context.TrackNameWithConfig) ||
                string.Equals(context.TrackNameWithConfig, "Unknown Track", StringComparison.OrdinalIgnoreCase))
            {
                return TelemetryDisposition.WaitingForContext;
            }

            return TelemetryDisposition.Active;
        }

        private static bool IsSet(object source, string name)
        {
            return AffinityReplayDetector.TryGetBooleanMemberValue(source, name, out bool enabled) && enabled;
        }

        public override string GetDebugTelemetry(StatusDataBase status)
        {
            object raw = AffinityReplayDetector.GetRawStatusDataObject(status);
            AffinityReplayDetector.TryGetMemberValue(raw, "StaticInfo", out object info);
            AffinityReplayDetector.TryGetMemberValue(raw, "Graphics", out object graphics);
            AffinityReplayDetector.TryGetMemberValue(raw, "Physics", out object physics);

            // Remove driver identity from a copy, leaving SimHub's shared data untouched.
            JObject staticInfo = info == null ? null : JObject.FromObject(info);
            staticInfo?.Remove("PlayerName");
            staticInfo?.Remove("PlayerSurname");
            staticInfo?.Remove("PlayerNick");

            return JsonConvert.SerializeObject(new
            {
                SimHub = new
                {
                    status.CarModel,
                    status.TrackName,
                    status.TrackNameWithConfig,
                    status.TrackLength,
                    status.ReportedTrackLength,
                    status.TrackPositionMeters,
                    status.TrackPositionPercent,
                    status.StintOdo,
                    status.StintOdoLocalUnit,
                    status.SessionOdo,
                    status.SessionOdoLocalUnit,
                    status.Spectating,
                    status.SpeedKmh,
                    status.CompletedLaps,
                    status.IsSessionRestart
                },
                StaticInfo = staticInfo,
                Graphics = graphics,
                Physics = physics
            }, Formatting.None, new StringEnumConverter());
        }
    }
}
