using System;

namespace ResortEmpire
{
    public enum FirstPlayHint
    {
        None,
        FirstStart,
        FirstBottleneck,
        FirstUpgrade,
        FirstArea
    }

    /// <summary>
    /// Rozhoduje, kedy sa ukáže ktorá nápoveda prvého hrania (NFR-09). Každá sa ukáže raz;
    /// stav zobrazených nápovied drží HintProgress. Trieda nepozná scénu: view jej posiela
    /// udalosti zo SimulationRunner-a a viditeľnosť obrazoviek a zobrazuje Current.
    /// </summary>
    public sealed class FirstPlayHints
    {
        public const float DefaultBottleneckDelaySeconds = 10f;
        public const float DefaultDisplaySeconds = 8f;

        private readonly Func<float> bottleneckDelaySeconds;
        private readonly float tickSeconds;

        private bool countdownRunning;
        private int countdownTicks;
        private int countdownElapsedTicks;

        /// <param name="bottleneckDelaySeconds">Oneskorenie nápovedy k bottlenecku v sekundách
        /// simulácie; číta sa pri prvom bottlenecku, takže platí aktuálny (aj fast) config.</param>
        public FirstPlayHints(Func<float> bottleneckDelaySeconds)
            : this(bottleneckDelaySeconds, GameSimulation.TickSeconds)
        {
        }

        public FirstPlayHints(Func<float> bottleneckDelaySeconds, float tickSeconds)
        {
            if (float.IsNaN(tickSeconds) || tickSeconds <= 0f)
                throw new ArgumentOutOfRangeException(nameof(tickSeconds));

            this.bottleneckDelaySeconds = bottleneckDelaySeconds;
            this.tickSeconds = tickSeconds;
        }

        /// <summary>Nápoveda, ktorá je práve na obrazovke, alebo None.</summary>
        public FirstPlayHint Current { get; private set; }

        /// <summary>Beží odpočet od prvého bottlenecku do nápovedy.</summary>
        public bool IsBottleneckCountdownRunning => countdownRunning;

        /// <summary>Vyvolá sa po každej zmene Current (zobrazenie aj skrytie).</summary>
        public event Action<FirstPlayHint> CurrentChanged;

        public static string GetHintId(FirstPlayHint hint)
        {
            switch (hint)
            {
                case FirstPlayHint.FirstStart: return HintProgress.FirstStart;
                case FirstPlayHint.FirstBottleneck: return HintProgress.FirstBottleneck;
                case FirstPlayHint.FirstUpgrade: return HintProgress.FirstUpgrade;
                case FirstPlayHint.FirstArea: return HintProgress.FirstArea;
                default: return null;
            }
        }

        public static string GetText(FirstPlayHint hint)
        {
            switch (hint)
            {
                case FirstPlayHint.FirstStart:
                    return "Guests arrive in waves. Keep their needs served to earn Coins. Tap Start Wave when you are ready.";
                case FirstPlayHint.FirstBottleneck:
                    return "Guests are queuing! Tap the need to move a Worker there.";
                case FirstPlayHint.FirstUpgrade:
                    return "An upgrade adds seats, so the building serves more guests at once.";
                case FirstPlayHint.FirstArea:
                    return "A new area adds a building, a new guest need and one more Worker.";
                default:
                    return string.Empty;
            }
        }

        /// <summary>Neplatné alebo chýbajúce oneskorenie (napr. -1 bez configu) nahradí predvoleným.</summary>
        public static float ResolveBottleneckDelay(float configuredSeconds)
        {
            return float.IsNaN(configuredSeconds) || float.IsInfinity(configuredSeconds) || configuredSeconds < 0f
                ? DefaultBottleneckDelaySeconds
                : configuredSeconds;
        }

        /// <summary>Neplatnú alebo chýbajúcu dĺžku zobrazenia nahradí predvolenou.</summary>
        public static float ResolveDisplaySeconds(float configuredSeconds)
        {
            return float.IsNaN(configuredSeconds) || float.IsInfinity(configuredSeconds) || configuredSeconds <= 0f
                ? DefaultDisplaySeconds
                : configuredSeconds;
        }

        /// <summary>Scéna je pripravená. Nápoveda 1 len pred prvou vlnou novej hry.</summary>
        public void OnGameReady(GameState state, int activeWaveId, bool hasWaveResult)
        {
            if (state == GameState.AwaitingWave && activeWaveId == 0 && !hasWaveResult)
                TryShow(FirstPlayHint.FirstStart);
        }

        public void OnGameStateChanged(GameState state)
        {
            if (state == GameState.WaveInProgress)
            {
                HideIfCurrent(FirstPlayHint.FirstStart);
                return;
            }

            if (state == GameState.AwaitingWave || state == GameState.AllWavesCompleted)
            {
                // Vlna skončila skôr, ako uplynulo oneskorenie: platí len prvý bottleneck hry.
                if (countdownRunning)
                {
                    countdownRunning = false;
                    HintProgress.MarkShown(HintProgress.FirstBottleneck);
                }

                HideIfCurrent(FirstPlayHint.FirstBottleneck);
            }
        }

        public void OnNeedStateChanged(NeedState state)
        {
            if (state != NeedState.Bottleneck || countdownRunning ||
                HintProgress.HasShown(HintProgress.FirstBottleneck))
            {
                return;
            }

            float delay = ResolveBottleneckDelay(bottleneckDelaySeconds?.Invoke() ?? -1f);
            countdownTicks = (int)Math.Ceiling(delay / tickSeconds - 1e-4);
            countdownElapsedTicks = 0;
            countdownRunning = true;

            if (countdownTicks <= 0)
                FinishCountdown();
        }

        /// <summary>Jeden krok simulácie. Počas pauzy kroky nebežia, takže odpočet stojí.
        /// Krok, v ktorom need prešiel do BOTTLENECK, sa ráta ako prvý.</summary>
        public void OnTick()
        {
            if (!countdownRunning)
                return;

            countdownElapsedTicks++;
            if (countdownElapsedTicks >= countdownTicks)
                FinishCountdown();
        }

        /// <summary>Hráč presunul Worker-a: nápovedu k bottlenecku už nepotrebuje.</summary>
        public void OnWorkerMoved()
        {
            CancelBottleneckHint();
        }

        /// <summary>Hráč otvoril S3 (ťukol na need): cestu už našiel sám.</summary>
        public void OnWorkerScreenOpened()
        {
            CancelBottleneckHint();
        }

        public void OnUpgradeScreenVisibilityChanged(bool visible)
        {
            if (visible)
                TryShow(FirstPlayHint.FirstUpgrade);
            else
                HideIfCurrent(FirstPlayHint.FirstUpgrade);
        }

        public void OnAreaScreenVisibilityChanged(bool visible)
        {
            if (visible)
                TryShow(FirstPlayHint.FirstArea);
            else
                HideIfCurrent(FirstPlayHint.FirstArea);
        }

        /// <summary>Uplynul čas zobrazenia: nápoveda zmizne.</summary>
        public void Dismiss()
        {
            SetCurrent(FirstPlayHint.None);
        }

        private void CancelBottleneckHint()
        {
            if (countdownRunning)
            {
                countdownRunning = false;
                HintProgress.MarkShown(HintProgress.FirstBottleneck);
            }

            HideIfCurrent(FirstPlayHint.FirstBottleneck);
        }

        private void FinishCountdown()
        {
            countdownRunning = false;
            TryShow(FirstPlayHint.FirstBottleneck);
        }

        private bool TryShow(FirstPlayHint hint)
        {
            if (!HintProgress.MarkShown(GetHintId(hint)))
                return false;

            SetCurrent(hint);
            return true;
        }

        private void HideIfCurrent(FirstPlayHint hint)
        {
            if (Current == hint)
                SetCurrent(FirstPlayHint.None);
        }

        private void SetCurrent(FirstPlayHint hint)
        {
            if (Current == hint)
                return;

            Current = hint;
            CurrentChanged?.Invoke(hint);
        }
    }
}
