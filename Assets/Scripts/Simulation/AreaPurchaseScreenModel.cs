using System;

namespace ResortEmpire
{
    // Text "Missing: X Coins" on S5 and S9 (SCRUM-183). Empty when nothing is missing.
    public static class MissingCoinsText
    {
        public const string DefaultFormat = "Missing: {0} Coins";

        public static int GetMissing(int cost, int coins) => Math.Max(0, cost - coins);

        public static string Format(int missingCoins, string format = DefaultFormat)
        {
            if (missingCoins <= 0)
                return string.Empty;

            return string.Format(string.IsNullOrEmpty(format) ? DefaultFormat : format, missingCoins);
        }
    }

    // What S9 Area Purchase shows about the price (FR-31). The view only formats these values.
    public sealed class AreaPurchaseScreenData
    {
        public int Cost { get; }
        public int MissingCoins { get; }

        // Unlock is enabled only before a wave and with enough Coins.
        public bool CanConfirm { get; }

        internal AreaPurchaseScreenData(int cost, int missingCoins, bool awaitingWave)
        {
            Cost = cost;
            MissingCoins = missingCoins;
            CanConfirm = missingCoins == 0 && awaitingWave;
        }
    }

    public static class AreaPurchasePresenter
    {
        // cost = UtilConfig.getBuildingUnlockCost(), coins = current Coins,
        // awaitingWave = the game is in AWAITING_WAVE, the only state that allows a purchase.
        public static AreaPurchaseScreenData Build(int cost, int coins, bool awaitingWave)
        {
            if (cost < 0)
                throw new ArgumentOutOfRangeException(nameof(cost), "Cena oblasti nemôže byť záporná.");

            return new AreaPurchaseScreenData(cost, MissingCoinsText.GetMissing(cost, coins), awaitingWave);
        }
    }
}
