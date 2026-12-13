using System;
using System.Collections.Generic;

namespace ResortEmpire
{
    // How one need row in S2 looks (FR-36, FR-37).
    public enum NeedRowStatus
    {
        InProgress,
        Bottleneck,
        Recovering,
        Done
    }

    // What the Speed Up spot on the second line of a row shows (FR-39).
    public enum SpeedUpDisplay
    {
        Hidden,
        Offer,
        Running
    }

    public readonly struct NeedRowData
    {
        public NeedType Need { get; }
        public int Served { get; }
        public int Total { get; }
        public NeedRowStatus Status { get; }
        public float BoostRemainingSeconds { get; }
        public bool BoostUsed { get; }

        // FR-39: offered in BOTTLENECK and RECOVERING until the building's boost is used this wave;
        // a running boost shows its countdown instead, even after the need leaves those states.
        public SpeedUpDisplay SpeedUp
        {
            get
            {
                if (BoostRemainingSeconds > 0f)
                    return SpeedUpDisplay.Running;

                if (BoostUsed)
                    return SpeedUpDisplay.Hidden;

                return Status == NeedRowStatus.Bottleneck || Status == NeedRowStatus.Recovering
                    ? SpeedUpDisplay.Offer
                    : SpeedUpDisplay.Hidden;
            }
        }

        // Whole seconds for the countdown, rounded up so the last second shows 1, not 0.
        public int BoostSecondsLeft => (int)Math.Ceiling(Math.Max(0f, BoostRemainingSeconds));

        // Ocean View is the premium need (Bungalows, DICTIONARY).
        public bool IsPremium => Need == NeedType.OceanView;

        // 0..1 for the progress bar; a need without demand shows an empty bar.
        public float Progress => Total <= 0
            ? 0f
            : Math.Min(1f, Math.Max(0f, Served / (float)Total));

        public NeedRowData(NeedType need, int served, int total, NeedRowStatus status,
            float boostRemainingSeconds = 0f, bool boostUsed = false)
        {
            if (served < 0)
                throw new ArgumentOutOfRangeException(nameof(served));

            if (total < 0)
                throw new ArgumentOutOfRangeException(nameof(total));

            Need = need;
            Served = served;
            Total = total;
            Status = status;
            BoostRemainingSeconds = boostRemainingSeconds;
            BoostUsed = boostUsed || boostRemainingSeconds > 0f;
        }
    }

    public sealed class NeedsPanelData
    {
        public int WaveId { get; }
        public IReadOnlyList<NeedRowData> Rows { get; }

        public NeedsPanelData(int waveId, IReadOnlyList<NeedRowData> rows)
        {
            WaveId = waveId;
            Rows = rows ?? throw new ArgumentNullException(nameof(rows));
        }
    }

    // Turns the state of the running wave into rows of the S2 panel (FR-36).
    public static class NeedsPanelPresenter
    {
        public const int MaxRows = 5;

        // Order on screen (Figma S2), independent of the NeedType enum order.
        private static readonly NeedType[] displayOrder =
        {
            NeedType.Rooms,
            NeedType.Drinks,
            NeedType.Food,
            NeedType.Relax,
            NeedType.OceanView
        };

        public static IReadOnlyList<NeedType> DisplayOrder => displayOrder;

        // demand = needs of the current wave (locked needs are not in it),
        // served = units served since the wave started, states = NeedState per need.
        public static NeedsPanelData Build(
            int waveId,
            IReadOnlyDictionary<NeedType, int> demand,
            IReadOnlyDictionary<NeedType, int> served,
            IReadOnlyDictionary<NeedType, NeedState> states,
            Func<NeedType, float> getBoostRemainingSeconds = null,
            Func<NeedType, bool> isBoostUsed = null)
        {
            if (demand == null)
                throw new ArgumentNullException(nameof(demand));

            if (served == null)
                throw new ArgumentNullException(nameof(served));

            if (states == null)
                throw new ArgumentNullException(nameof(states));

            var rows = new List<NeedRowData>(MaxRows);

            foreach (NeedType need in displayOrder)
            {
                if (!demand.TryGetValue(need, out int total))
                    continue;

                served.TryGetValue(need, out int servedCount);

                NeedState state = states.TryGetValue(need, out NeedState value)
                    ? value
                    : NeedState.Ok;

                rows.Add(new NeedRowData(need, servedCount, total, ToStatus(state),
                    getBoostRemainingSeconds?.Invoke(need) ?? 0f,
                    isBoostUsed?.Invoke(need) ?? false));
            }

            if (rows.Count != demand.Count)
                throw new ArgumentException("Demand obsahuje need, ktorý nie je v poradí zobrazenia.", nameof(demand));

            return new NeedsPanelData(waveId, rows);
        }

        // Testovací náhľad (NeedsPanel, ContextMenu): mení len to, ako riadok vyzerá,
        // simulácia ani Energy sa nemenia. Offer ukáže riadok ako BOTTLENECK s ponukou,
        // Running ukáže odpočet so zadaným zostávajúcim časom.
        public static NeedRowData ApplySpeedUpPreview(NeedRowData row, SpeedUpDisplay preview,
            float boostRemainingSeconds = 0f)
        {
            switch (preview)
            {
                case SpeedUpDisplay.Offer:
                    return new NeedRowData(row.Need, row.Served, row.Total, NeedRowStatus.Bottleneck);
                case SpeedUpDisplay.Running:
                    return new NeedRowData(row.Need, row.Served, row.Total, row.Status,
                        Math.Max(0f, boostRemainingSeconds), true);
                default:
                    return row;
            }
        }

        // S2 header (SCRUM-183): once the arrival ends (wave phase Draining) it announces that all guests arrived.
        public const string InProgressHeaderFormat = "WAVE {0} IN PROGRESS";
        public const string AllGuestsArrivedHeaderFormat = "WAVE {0}: ALL GUESTS ARRIVED";

        public static string FormatHeader(int waveId, bool allGuestsArrived,
            string inProgressFormat = InProgressHeaderFormat, string allGuestsArrivedFormat = AllGuestsArrivedHeaderFormat)
        {
            string format = allGuestsArrived ? allGuestsArrivedFormat : inProgressFormat;

            if (string.IsNullOrEmpty(format))
                format = allGuestsArrived ? AllGuestsArrivedHeaderFormat : InProgressHeaderFormat;

            return string.Format(format, waveId);
        }

        public static NeedRowStatus ToStatus(NeedState state)
        {
            switch (state)
            {
                case NeedState.Bottleneck: return NeedRowStatus.Bottleneck;
                case NeedState.Recovering: return NeedRowStatus.Recovering;
                case NeedState.Satisfied: return NeedRowStatus.Done;
                default: return NeedRowStatus.InProgress;
            }
        }
    }
}
