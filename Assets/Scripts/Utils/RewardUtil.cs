using System.Collections.Generic;
using UnityEngine;

public static class RewardUtil
{
    public static int getRewardCoinsByUnits(int waveUnits, int satisfactionScore)
    {
        if (waveUnits < 0)
        {
            return 0;
        }

        int rating = UtilConfig.getWaveRating(satisfactionScore);
        float multiplier = UtilConfig.getWaveMultiplierByRating(rating);
        if (multiplier == -1f)
        {
            return 0;
        }

        int coinsPerUnit = UtilConfig.getCoinsPerUnit();
        if (coinsPerUnit == -1)
        {
            return 0;
        }

        return Mathf.RoundToInt(waveUnits * coinsPerUnit * multiplier);
    }

    public static int getRewardCoins(int waveId, int satisfactionScore, IEnumerable<string> availableNeeds)
    {
        if (availableNeeds == null)
        {
            return 0;
        }

        WavesConfig wave = UtilConfig.getWaveById(waveId);
        if (wave == null || wave.needs == null)
        {
            return 0;
        }

        int waveUnits = 0;
        foreach (string need in availableNeeds)
        {
            waveUnits += UtilConfig.getNeedVolumeForWave(waveId, need);
        }

        return getRewardCoinsByUnits(waveUnits, satisfactionScore);
    }

    public static int getRewardCoins(int waveId, int satisfactionScore)
    {
        WavesConfig wave = UtilConfig.getWaveById(waveId);
        if (wave == null || wave.needs == null)
        {
            return 0;
        }

        int allUnits = wave.needs.rooms + wave.needs.drinks + wave.needs.food + wave.needs.relax + wave.needs.ocean_view;
        return getRewardCoinsByUnits(allUnits, satisfactionScore);
    }

    // FR-40: Energy za dokončenú vlnu podľa ratingu.
    public static int getRewardEnergy(int satisfactionScore)
    {
        int rating = UtilConfig.getWaveRating(satisfactionScore);
        if (rating == -1)
        {
            return 0;
        }
        return UtilConfig.getEnergyRewardByRating(rating);
    }

    public static void rewardCoinsByUnits(int waveUnits, int satisfactionScore)
    {
        int coins = getRewardCoinsByUnits(waveUnits, satisfactionScore);
        ResourceValues.addCoins(coins);
    }

    public static void rewardCoins(int waveId, int satisfactionScore)
    {
        int coins = getRewardCoins(waveId, satisfactionScore);
        ResourceValues.addCoins(coins);
    }
}