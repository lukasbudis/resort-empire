using System;

namespace ResortEmpire
{
    // FR-41: when Speed Up fails for lack of Energy, S2 shows how much is missing
    // in a bubble above the button. It hides after a short time or on any tap.
    public class EnergyShortageNotice
    {
        public const float DefaultDisplaySeconds = 2f;

        private readonly float displaySeconds;

        public NeedType? Need { get; private set; }
        public int MissingEnergy { get; private set; }
        public float RemainingSeconds { get; private set; }
        public bool IsVisible => Need.HasValue;

        // Raised when the notice appears, changes its amount, or hides.
        public event Action Changed;

        public EnergyShortageNotice(float displaySeconds = DefaultDisplaySeconds)
        {
            if (float.IsNaN(displaySeconds) || float.IsInfinity(displaySeconds) || displaySeconds <= 0f)
                throw new ArgumentOutOfRangeException(nameof(displaySeconds));

            this.displaySeconds = displaySeconds;
        }

        public static int GetMissingEnergy(int cost, int energy) =>
            Math.Max(0, cost - Math.Max(0, energy));

        // Returns false when nothing is missing; then the notice does not appear.
        // A new failed tap replaces the notice and restarts its timer.
        public bool Show(NeedType need, int cost, int energy)
        {
            int missing = GetMissingEnergy(cost, energy);

            if (missing == 0)
                return false;

            Need = need;
            MissingEnergy = missing;
            RemainingSeconds = displaySeconds;
            Changed?.Invoke();
            return true;
        }

        public void Advance(float seconds)
        {
            if (!IsVisible || seconds <= 0f)
                return;

            RemainingSeconds -= seconds;

            if (RemainingSeconds <= 0f)
                Hide();
        }

        // Energy can change while the notice is open; the amount follows it.
        public void OnEnergyChanged(int cost, int energy)
        {
            if (!IsVisible)
                return;

            int missing = GetMissingEnergy(cost, energy);

            if (missing == 0)
            {
                Hide();
                return;
            }

            if (missing == MissingEnergy)
                return;

            MissingEnergy = missing;
            Changed?.Invoke();
        }

        public void Hide()
        {
            if (!IsVisible)
                return;

            Need = null;
            MissingEnergy = 0;
            RemainingSeconds = 0f;
            Changed?.Invoke();
        }
    }
}
