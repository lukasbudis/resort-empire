using System;
using UnityEngine;
public static class ResourceValues
{
    private static int currentCoins = 0;
    private static int resortValue = 0;
    public static event Action<int> OnCoinsChanged;
    public static event Action<int> OnResortValueChanged;

    public static void loadFromConfig()
    {
        currentCoins = UtilConfig.getCoins();
        resortValue = 0;
        OnCoinsChanged?.Invoke(currentCoins);
        OnResortValueChanged?.Invoke(resortValue);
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