using System;

namespace ResortEmpire
{
    // What S5 Upgrade Suggestion shows (FR-25). The view only formats these values.
    public sealed class UpgradeSuggestionScreenData
    {
        public string BuildingId { get; }
        public string NeedTitle { get; }
        public int CurrentLevel { get; }
        public int TargetLevel { get; }
        public int CurrentCapacity { get; }
        public int TargetCapacity { get; }
        public int Cost { get; }
        public int ResortValueGain { get; }

        // Upgrade Now is enabled only before a wave and with enough Coins (SCRUM-86, SCRUM-165).
        public bool CanConfirm { get; }
        public int MissingCoins { get; }

        internal UpgradeSuggestionScreenData(string buildingId, string needTitle, int currentLevel, int targetLevel,
            int currentCapacity, int targetCapacity, int cost, int resortValueGain, int missingCoins, bool awaitingWave)
        {
            BuildingId = buildingId;
            NeedTitle = needTitle;
            CurrentLevel = currentLevel;
            TargetLevel = targetLevel;
            CurrentCapacity = currentCapacity;
            TargetCapacity = targetCapacity;
            Cost = cost;
            ResortValueGain = resortValueGain;
            MissingCoins = missingCoins;
            CanConfirm = missingCoins == 0 && awaitingWave;
        }
    }

    public static class UpgradeSuggestionPresenter
    {
        // suggestion = SimulationRunner.GetUpgradeSuggestion(), need = need of the suggested building,
        // cost and resortValueGain = SimulationRunner.TryGetUpgradePrice(), coins = current Coins,
        // awaitingWave = the game is in AWAITING_WAVE, the only state that allows upgrades.
        public static UpgradeSuggestionScreenData Build(BuildingUpgradeSuggestion suggestion, NeedType need,
            int cost, int resortValueGain, int coins, bool awaitingWave)
        {
            if (suggestion == null)
                throw new ArgumentNullException(nameof(suggestion));

            if (cost < 0)
                throw new ArgumentOutOfRangeException(nameof(cost), "Cena vylepšenia nemôže byť záporná.");

            if (resortValueGain < 0)
                throw new ArgumentOutOfRangeException(nameof(resortValueGain), "Prírastok Resort Value nemôže byť záporný.");

            return new UpgradeSuggestionScreenData(
                suggestion.BuildingId,
                GetNeedTitle(need),
                suggestion.CurrentLevel,
                suggestion.TargetLevel,
                suggestion.CurrentCapacity,
                suggestion.TargetCapacity,
                cost,
                resortValueGain,
                Math.Max(0, cost - coins),
                awaitingWave);
        }

        // Same titles as the needs on S2.
        public static string GetNeedTitle(NeedType need)
        {
            switch (need)
            {
                case NeedType.Rooms: return "Rooms";
                case NeedType.Food: return "Food";
                case NeedType.Drinks: return "Drinks";
                case NeedType.Relax: return "Relax";
                case NeedType.OceanView: return "Ocean View";
                default: return need.ToString();
            }
        }
    }
}
