using System;
using System.Collections.Generic;

namespace ResortEmpire
{
    public static class WaveSatisfactionCalculator
    {
        public static int CalculatePercent(
            GameSimulation simulation,
            global::WaveSettingsConfig settings)
        {
            return CalculatePercent(
                simulation,
                settings,
                settings?.patience_grace ?? 0f,
                settings?.patience_floor_after ?? 0f);
        }

        // The patience limits come separately because fast mode shortens every wait tenfold
        // and has its own limits in config_fast.json (SCRUM-184). The rest is from settings.
        public static int CalculatePercent(
            GameSimulation simulation,
            global::WaveSettingsConfig settings,
            float patienceGrace,
            float patienceFloorAfter)
        {
            if (simulation == null)
                throw new ArgumentNullException(nameof(simulation));
            if (simulation.CurrentWave == null)
                throw new InvalidOperationException("Vlna ešte nebola spustená.");
            if (settings == null)
                throw new ArgumentNullException(nameof(settings));

            if (patienceGrace < 0f ||
                patienceFloorAfter <= patienceGrace ||
                settings.unit_floor < 0f ||
                settings.unit_floor >= settings.wave_floor ||
                settings.wave_floor >= 70f ||
                settings.ocean_view_satisfaction_weight <= 0f)
            {
                throw new ArgumentException("Neplatné nastavenia spokojnosti v konfigurácii.");
            }

            double weightedTotal = 0d;
            double totalWeight = 0d;

            foreach (KeyValuePair<NeedType, int> need in simulation.CurrentWave.TotalDemand)
            {
                if (need.Value <= 0)
                    continue;

                double needWeight =
                    need.Key == NeedType.OceanView
                        ? settings.ocean_view_satisfaction_weight
                        : 1.0;

                IReadOnlyList<UnitWaitingTime> waits =
                    simulation.GetWaitingTimesThisWave(need.Key);

                foreach (UnitWaitingTime sample in waits)
                {
                    weightedTotal += Contribution(
                        sample.WaitingSeconds,
                        patienceGrace,
                        patienceFloorAfter,
                        settings.unit_floor) * needWeight;
                    totalWeight += needWeight;
                }
            }

            double average = totalWeight == 0d
                ? settings.wave_floor
                : weightedTotal / totalWeight;

            double score = Math.Max(settings.wave_floor, average);
            return RoundPercent(Math.Min(100d, score));
        }

        // Only a wave where every unit was served in time is Perfect: below 100 % the result
        // is at most 99, so 99.5 % does not round up to Perfect (SCRUM-184).
        private static int RoundPercent(double score)
        {
            int rounded = (int)Math.Round(score);
            return rounded >= 100 && score < 100d ? 99 : rounded;
        }

        private static double Contribution(
            double waitingSeconds,
            float patienceGrace,
            float patienceFloorAfter,
            float unitFloor)
        {
            if (waitingSeconds <= patienceGrace)
                return 100d;

            if (waitingSeconds >= patienceFloorAfter)
                return unitFloor;

            double progress =
                (waitingSeconds - patienceGrace) /
                (patienceFloorAfter - patienceGrace);

            return 100d + (unitFloor - 100d) * progress;
        }
    }
}
