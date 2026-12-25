using System;
using System.Text;

namespace Affinity
{
    internal sealed class AffinityOdometerComparison
    {
        private int _samples;
        private int _drops;
        private double _firstKm;
        private double _lastKm;
        private double _firstSessionMeters;
        private double _lastSessionMeters;
        private StringBuilder _pendingDecisions;

        // Capture the decision at frame time, then batch it with the next snapshot or session end.
        public void RecordDecision(DateTime utc, Guid sessionId, string sessionUid, AffinityOdometerDecision decision,
            double creditedMeters, double previousSpeedKmh, double speedKmh, double elapsedSeconds, string rawState)
        {
            double attemptedMeters = (decision.CurrentKm - decision.PreviousKm) * 1000.0;
            string reason = decision.RecoveryLimitMeters.HasValue ? "odometer-recovered" : "odometer-rejected";
            string recovery = decision.RecoveryLimitMeters.HasValue
                ? FormattableString.Invariant($" recoveryLimitM={decision.RecoveryLimitMeters:F3}") : string.Empty;
            _pendingDecisions ??= new StringBuilder();
            _pendingDecisions.AppendLine(FormattableString.Invariant(
                $"{utc:o} reason={reason} sessionId={sessionId} sessionUid={sessionUid} cause={decision.Cause} odoPreviousKm={decision.PreviousKm:F6} odoCurrentKm={decision.CurrentKm:F6} attemptedM={attemptedMeters:F3} limitM={decision.LimitMeters:F3}{recovery} creditedM={creditedMeters:F3} previousSpeedKmh={previousSpeedKmh:F2} speedKmh={speedKmh:F2} elapsedMs={elapsedSeconds * 1000:F3} rawExtra=\"{rawState}\""));
        }

        public string DrainDecisions()
        {
            string lines = _pendingDecisions?.ToString();
            _pendingDecisions = null;
            return lines;
        }

        public void Observe(double? odometerKm, double sessionMeters)
        {
            if (!(odometerKm is double km) || km < 0 || double.IsNaN(km) || double.IsInfinity(km))
            {
                return;
            }

            if (_samples == 0)
            {
                _firstKm = km;
                _firstSessionMeters = sessionMeters;
            }
            else if (km < _lastKm)
            {
                // Preserve the signed change even if the game resets the counter.
                _drops++;
            }

            _lastKm = km;
            _lastSessionMeters = sessionMeters;
            _samples++;
        }

        public string FormatSummary()
        {
            if (_samples == 0)
            {
                return "odoSamples=0 odoDeltaM=<missing>";
            }

            string readings = FormattableString.Invariant(
                $"odoSamples={_samples} odoFirstKm={_firstKm:F6} odoLastKm={_lastKm:F6} odoDrops={_drops} affinityFirstM={_firstSessionMeters:F2} affinityLastM={_lastSessionMeters:F2}");
            if (_samples == 1)
            {
                return readings + " odoDeltaM=<missing>";
            }

            double odoMeters = (_lastKm - _firstKm) * 1000.0;
            double affinityMeters = _lastSessionMeters - _firstSessionMeters;
            return readings + FormattableString.Invariant(
                $" odoDeltaM={odoMeters:F2} affinityDeltaM={affinityMeters:F2} odoMinusAffinityM={odoMeters - affinityMeters:F2}");
        }
    }
}
