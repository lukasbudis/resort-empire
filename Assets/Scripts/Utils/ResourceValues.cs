using System;
using UnityEngine;
public static class ResourceValues
{
    private static int currentCoins = 0;
    private static int resortValue = 0;
    private static int currentEnergy = 0;
    public static event Action<int> OnCoinsChanged;
    public static event Action<int> OnResortValueChanged;
    public static event Action<int> OnEnergyChanged;

    public static void loadFromConfig()
    {
        currentCoins = UtilConfig.getCoins();
        resortValue = 0;
        currentEnergy = Math.Max(0, UtilConfig.getInitialEnergy());
        OnCoinsChanged?.Invoke(currentCoins);
        OnResortValueChanged?.Invoke(resortValue);
        OnEnergyChanged?.Invoke(currentEnergy);
    }

    // Načítanie uloženej hry (SCRUM-181). Záporné hodnoty sa orežú na nulu.
    public static void Restore(int coins, int resortValueAmount, int energy)
    {
        currentCoins = Math.Max(0, coins);
        resortValue = Math.Max(0, resortValueAmount);
        currentEnergy = Math.Max(0, energy);
        OnCoinsChanged?.Invoke(currentCoins);
        OnResortValueChanged?.Invoke(resortValue);
        OnEnergyChanged?.Invoke(currentEnergy);
    }

    // FR-41: Energy nemá strop a nikdy neklesne pod nulu.
    public static int getEnergy()
    {
        return currentEnergy;
    }

    public static void addEnergy(int energy)
    {
        if (energy <= 0)
        {
            return;
        }
        currentEnergy = currentEnergy + energy;
        OnEnergyChanged?.Invoke(currentEnergy);
    }

    public static bool canSubtractsEnergy(int energy)
    {
        return energy >= 0 && currentEnergy >= energy;
    }

    public static bool subtractsEnergy(int energy)
    {
        if (!canSubtractsEnergy(energy))
        {
            return false;
        }
        currentEnergy = currentEnergy - energy;
        OnEnergyChanged?.Invoke(currentEnergy);
        return true;
    }

    public static int getCoins()
    {
        return currentCoins;
    }

    public static void addCoins(int coins)
    {
        if ( coins == 0 ){
            return;
        }
        currentCoins = currentCoins + coins;
        OnCoinsChanged?.Invoke(currentCoins);
    }

    public static bool canSubtractsCoins(int coins)
    {
        return currentCoins >= coins;
    }

    public static bool subtractsCoins(int coins)
    {
        if (canSubtractsCoins(coins))
        {
            currentCoins = currentCoins - coins;
            OnCoinsChanged?.Invoke(currentCoins);
            return true;
        }
        return false;
    }

    public static bool TryPurchase(int cost, int resortValueGain)
    {
        if (cost < 0 || resortValueGain < 0 || currentCoins < cost)
        {
            return false;
        }

        subtractsCoins(cost);
        addResortValue(resortValueGain);
        return true;
    }

    // Pays like TryPurchase, then runs the purchase itself. If it returns false, the price
    // and the Resort Value gain are returned (SCRUM-184). An exception keeps the payment:
    // it can come from a listener after the purchase already happened, for example
    // from BuildingCapacityChanged after a bought building is added.
    public static bool TryPurchase(int cost, int resortValueGain, Func<bool> completePurchase)
    {
        if (completePurchase == null)
        {
            throw new ArgumentNullException(nameof(completePurchase));
        }

        if (!TryPurchase(cost, resortValueGain))
        {
            return false;
        }

        bool completed = completePurchase();

        if (!completed)
        {
            RefundPurchase(cost, resortValueGain);
        }

        return completed;
    }

    private static void RefundPurchase(int cost, int resortValueGain)
    {
        if (cost > 0)
        {
            currentCoins = currentCoins + cost;
            OnCoinsChanged?.Invoke(currentCoins);
        }

        if (resortValueGain > 0)
        {
            resortValue = resortValue - resortValueGain;
            OnResortValueChanged?.Invoke(resortValue);
        }
    }

    public static int getResortValue()
    {
        return resortValue;
    }

    public static void addResortValue(int amount)
    {
        if (amount <= 0)
        {
            return;
        }
        resortValue = resortValue + amount;
        OnResortValueChanged?.Invoke(resortValue);
    }
}