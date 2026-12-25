using System;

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
