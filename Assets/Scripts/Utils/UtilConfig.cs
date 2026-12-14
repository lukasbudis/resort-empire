using System;
using System.IO;
using UnityEngine;

public static class UtilConfig
{
    private static MainConfig data;
    private static FastModeConfig fastModeData;
    private static bool fastMode = false;

    public static void loadConfig(){
        try 
        {
            TextAsset configFile = Resources.Load<TextAsset>("config");
            string content = configFile.text;

            data = ParseConfig(content);

            Debug.Log("JSON bol úspešne načítaný:\n" + data.ToString());
        }
        catch (Exception ex)
        {
            data = null;
            Debug.LogError($"[Config Error] Neočakávaná chyba pri načítaní/validácii: {ex.Message}");
        }

        try
        {
            TextAsset fastModeConfigFile = Resources.Load<TextAsset>("config_fast");
            string content = fastModeConfigFile.text;

            fastModeData = ParseFastConfig(content);

            Debug.Log("JSON fast mode bol úspešne načítaný.");
        }
        catch (Exception ex)
        {
            fastModeData = null;
            Debug.LogError($"[Config Error] Neočakávaná chyba pri načítaní/validácii: {ex.Message}");
        }
    }

    // Uses initial worker placement; live worker transfers belong to Chapter 2.
    public static float GetBuildingPerformanceMultiplier(
        MainConfig config, string buildingId)
    {
        if (config == null)
            throw new ArgumentNullException(nameof(config));
        if (config.workerConfig == null || config.workers == null || config.buildings == null)
            throw new ArgumentException("Configuration requires workers, buildings and workerConfig.", nameof(config));
        config.workerConfig.Validate();
        if (string.IsNullOrWhiteSpace(buildingId) ||
            !Array.Exists(config.buildings, building => building != null && building.id == buildingId))
            throw new ArgumentException("Building is not present in configuration.", nameof(buildingId));

        bool hasWorker = Array.Exists(config.workers,
            worker => worker != null && worker.buildingId == buildingId);
        return hasWorker ? 1f : config.workerConfig.unstaffedPerformanceMultiplier;
    }
    public static MainConfig ParseConfig(string content)
    {
        var config = JsonUtility.FromJson<MainConfig>(content);
        if (config == null || config.resourceConfig == null || config.workerConfig == null)
            throw new ArgumentException("Configuration requires workerConfig and resourceConfig.");
        config.workerConfig.Validate();
        if (config.needStateConfig == null)
            throw new ArgumentException("Configuration requires needStateConfig.");
        config.needStateConfig.Validate();

        // Sekcia je voliteľná: bez nej platia predvolené hodnoty z EnergySettingsConfig.
        if (config.energy_settings == null)
            config.energy_settings = new EnergySettingsConfig();
        config.energy_settings.Validate();

        // Sekcia je voliteľná: bez nej platia predvolené hodnoty z HintSettingsConfig.
        if (config.hint_settings == null)
            config.hint_settings = new HintSettingsConfig();
        config.hint_settings.Validate();

        if (config.buildings != null)
        {
            foreach (var building in config.buildings)
                building?.Validate();
        }

        return config;
    }
    public static FastModeConfig ParseFastConfig(string content)
    {
        var config = JsonUtility.FromJson<FastModeConfig>(content);
        if (config == null)
            throw new ArgumentException("Configuration requires data.");
        return config;
    }
    public static int getInitialEnergy()
    {
        if (data == null || data.energy_settings == null) {
            return -1;
        }
        return data.energy_settings.initial_energy;
    }

    public static int getSpeedUpCost()
    {
        if (data == null || data.energy_settings == null) {
            return -1;
        }
        return data.energy_settings.speed_up_cost;
    }

    public static float getBoostSpeedMultiplier()
    {
        if (data == null || data.energy_settings == null) {
            return -1f;
        }
        return data.energy_settings.boost_speed_multiplier;
    }

    public static float getBoostDuration()
    {
        if (data == null || data.energy_settings == null) { // Data musia byt nacitane aj pri fastMode
            return -1f;
        }
        if (fastMode && fastModeData != null && fastModeData.energy_settings != null &&
            fastModeData.energy_settings.boost_duration > 0f)
        {
            return fastModeData.energy_settings.boost_duration;
        }
        return data.energy_settings.boost_duration;
    }

    // NFR-09: sekundy simulácie od prvého bottlenecku po nápovedu, ak hráč nepresunie Worker-a.
    public static float getBottleneckHintDelay()
    {
        if (data == null || data.hint_settings == null) { // Data musia byt nacitane aj pri fastMode
            return -1f;
        }
        if (fastMode && fastModeData != null && fastModeData.hint_settings != null &&
            fastModeData.hint_settings.bottleneck_hint_delay > 0f)
        {
            return fastModeData.hint_settings.bottleneck_hint_delay;
        }
        return data.hint_settings.bottleneck_hint_delay;
    }

    // NFR-09: sekundy reálneho času, počas ktorých je nápoveda na obrazovke (aj vo fast mode).
    public static float getHintDuration()
    {
        if (data == null || data.hint_settings == null) {
            return -1f;
        }
        return data.hint_settings.hint_duration;
    }

    // FR-40: zisk Energy za vlnu podľa ratingu; rating bez záznamu v configu dá 0.
    public static int getEnergyRewardByRating(int rating)
    {
        if (data == null || data.energy_settings == null || data.energy_settings.wave_rewards == null)
        {
            return 0;
        }

        foreach (var reward in data.energy_settings.wave_rewards)
        {
            if (reward != null && reward.rating == rating)
            {
                return reward.energy;
            }
        }
        return 0;
    }

    public static int getCoins()
    {
        if (data == null) {
            return -1;
        }
        return data.resourceConfig.coins;
    }
    public static int getMaxWorkers()
    {
        if (data == null) {
            return -1;
        }
        return data.workerConfig.maxWorkers;
    }

    public static BuildingsConfig[] getBuildings()
    {
        if (data == null) {
            return null;
        }
        return data.buildings;
    }

    public static BuildingsConfig getBuildingByIndex(int i)
    {
        if (data == null || i >= data.buildings.Length || i < 0)
        {
            return null;
        }
        return data.buildings[i];
    }

    public static BuildingsConfig getBuildingsById(string id)
    {
        if (data == null)
        {
            return null;
        }

        foreach (var building in data.buildings)
        {
            if (id.Equals(building.id))
            {
                return building;
            }
        }
        return null;
    }

    public static int getBuildingUnlockWave(string buildingId)
    {
        if (data == null || string.IsNullOrEmpty(buildingId))
        {
            return -1;
        }

        BuildingsConfig building = getBuildingsById(buildingId);
        if (building == null || building.unlock_wave < 0)
        {
            return -1;
        }

        return building.unlock_wave;
    }

    public static System.Collections.Generic.Dictionary<string, int> getBuildingUnlockWaves()
    {
        var result = new System.Collections.Generic.Dictionary<string, int>();
        if (data == null || data.buildings == null)
        {
            return result;
        }

        foreach (var building in data.buildings)
        {
            if (building != null && !string.IsNullOrEmpty(building.id))
            {
                result[building.id] = building.unlock_wave;
            }
        }
        return result;
    }

    public static LevelConfig getBuildingLevelData(string buildingId, int level)
    {
        var building = getBuildingsById(buildingId);
        if (building == null || building.levels == null) return null;

        foreach (var blevel in building.levels)
        {
            if (blevel.level == level)
            {
                return blevel;
            }
        }
        return null;
    }

    public static int getBuildingCount()
    {
        if (data == null) {
            return -1;
        }
        return data.buildings.Length;
    }

    public static float getServiceTimeByNeedType(string need)
    {
        if (data == null)
        {
            return -1f;
        }
        foreach (var building in data.buildings)
        {
            if (building.need == need)
            {
                return getServiceTimeById(building.id);
            }
        }
        return -1f;
    }

    public static float getServiceTimeById(string id)
    {
        if (data == null) // Data musia byt nacitane aj pri fastMode
        {
            return -1f;
        }
        if (fastMode)
        {
            if (fastModeData == null) // Nemusi byt ked neni pozadovani
            {
                return -1f;
            }
            foreach (var building in fastModeData.buildings)
            {
                if (id.Equals(building.id))
                {
                    return building.service_time;
                }
            }
        } else 
        {
            foreach (var building in data.buildings)
            {
                if (id.Equals(building.id))
                {
                    return building.service_time;
                }
            }
        } 
        return -1f;
    }

    public static int getBuildingUnlockCost(string buildingId)
    {
        if (data == null || string.IsNullOrEmpty(buildingId))
        {
            return -1;
        }
        BuildingsConfig building = getBuildingsById(buildingId);
        if (building == null)
        {
            return -1;
        }

        return building.unlock_cost;
    }

    public static int getBuildingUnlockResortValue(string buildingId)
    {
        if (data == null || string.IsNullOrEmpty(buildingId))
        {
            return -1;
        }
        BuildingsConfig building = getBuildingsById(buildingId);
        if (building == null)
        {
            return -1;
        }

        return building.unlock_resort_value;
    }

    public static int getBuildingUpgradeCost(string buildingId, int targetLevel)
    {
        if (data == null || string.IsNullOrEmpty(buildingId) || targetLevel < 2)
        {
            return -1;
        }
        BuildingsConfig building = getBuildingsById(buildingId);
        if (building == null || building.levels == null)
            return -1;

        foreach (var lvl in building.levels)
        {
            if (lvl.level == targetLevel)
                return lvl.upgrade_cost;
        }
        return -1;
    }

    public static int getBuildingUpgradeResortValue(string buildingId, int targetLevel)
    {
        if (data == null || string.IsNullOrEmpty(buildingId) || targetLevel < 2)
        {
            return -1;
        }
        BuildingsConfig building = getBuildingsById(buildingId);
        if (building == null || building.levels == null)
            return -1;

        foreach (var lvl in building.levels)
        {
            if (lvl.level == targetLevel)
                return lvl.resort_value_gain;
        }
        return -1;
    }

    public static int getWavesCount()
    {
        if (data == null)
        {
            return -1;
        }
        return data.wave_settings.waves.Length;
    }

    public static WavesConfig getWaveByIndex(int i)
    {
        if (data == null || i >= data.wave_settings.waves.Length || i < 0)
        {
            return null;
        }
        return data.wave_settings.waves[i];
    }

    public static WavesConfig getWaveById(int waveId)
    {
        if (data == null || data.wave_settings == null || data.wave_settings.waves == null) 
            return null;
            
        foreach (var wave in data.wave_settings.waves)
        {
            if (wave.wave_id == waveId)
            {
                return wave;
            }
        }
        return null;
    }

    public static int getGuestsInWave(int waveId)
    {
        if (data == null || data.wave_settings == null || data.wave_settings.waves == null) 
            return -1;
        WavesConfig wave = getWaveById(waveId);
        if ( wave == null)
        {
            return -1;
        }
        return wave.guests;
    }

    public static float getWaveTimer()
    {
        if (data == null || data.wave_settings == null) { // Data musia byt nacitane aj pri fastMode
            return -1f;
        }
        if (fastMode)
        {
            if (fastModeData == null)  // Nemusi byt nacitani ked sa nepozaduje FastMode
            {
                return -1f;
            }
            return fastModeData.wave_settings.wave_timer;
        }
        return data.wave_settings.wave_timer;
    }

    public static float GetBuildingPerformanceMultiplierByNeedType(string need)
    {
        if (data == null)
        {
            return -1f;
        }
        foreach (var building in data.buildings)
        {
            if (building.need == need)
            {
                return GetBuildingPerformanceMultiplierById(building.id);
            }
        }
        return -1f;
    }

    public static float GetBuildingPerformanceMultiplierById(string buildingId)
    {
        if (data == null)
            throw new InvalidOperationException("Konfigurácia nie je načítaná.");
            
        return GetBuildingPerformanceMultiplier(data, buildingId);
    }

    public static int getNeedVolumeForWave(int waveId, string needName)
    {
        var wave = getWaveById(waveId);
        if (wave == null || wave.needs == null) return 0;
        
        switch (needName.ToLower())
        {
            case "rooms": return wave.needs.rooms;
            case "drinks": return wave.needs.drinks;
            case "food": return wave.needs.food;
            case "relax": return wave.needs.relax;
            case "ocean_view": return wave.needs.ocean_view;
            default: return 0; // Ak sa zadá neznáma potreba
        }
    }

    public static WorkerInitialState[] getWorkers()
    {
        if (data == null) {
            return null;
        }
        return data.workers;
    }

    public static WorkerInitialState getWorkersByIndex(int i)
    {
        if (data == null || i >= data.workers.Length || i < 0)
        {
            return null;
        }
        return data.workers[i];
    }

    public static int getWorkersCount()
    {
        if (data == null) {
            return -1;
        }
        return data.workers.Length;
    }

    public static int getBottleneckThreshold()
    {
        if (data == null) {
            return -1;
        }
        return data.needStateConfig.bottleneckThreshold;
    }

    public static WaveRatingConfig[] getWaveRatingConfig()
    {
        if ( data == null)
        {
            return null;
        }
        return data.wave_settings.wave_rating;
    }

    public static WaveRatingConfig getWaveRatingConfigById(int i)
    {
        if (data == null || i >= data.wave_settings.wave_rating.Length || i < 0)
        {
            return null;
        }
        return data.wave_settings.wave_rating[i];
    }

    public static int getWaveRating(int score)
    {
        if ( data == null || score < 0 || score > 100)
        {
            return -1;
        }

        WaveRatingConfig[] ratings = data.wave_settings.wave_rating;
        if (ratings.Length == 0)
        {
            return -1;
        }

        if (score < ratings[0].lower_bound)
        {
            return ratings[0].rating;
        }

        foreach (var wave_rating in data.wave_settings.wave_rating)
        {
            if (wave_rating.lower_bound <= score && score < wave_rating.upper_bound)
            {
                return wave_rating.rating;
            }
        }
        return -1;
    }

    public static float getWaveMultiplier(int score)
    {
        int rating = getWaveRating(score);
        return getWaveMultiplierByRating(rating);
    }

    public static float getWaveMultiplierByRating(int rating)
    {
        if ( data == null || rating < 0 || rating > 6)
        {
            return -1f;
        }

        foreach (var wave_rating in data.wave_settings.wave_rating)
        {
            if ( wave_rating.rating == rating )
            {
                return wave_rating.coins_rating_mult;
            }
        }
        return -1f;
    }

    public static int getCoinsPerUnit()
    {
        if (data == null || data.wave_settings == null) {
            return -1;
        }

        return data.wave_settings.coins_per_unit;
    }

    public static float getPatienceGrace()
    {
        if (data == null || data.wave_settings == null) { // Data musia byt nacitane aj pri fastMode
            return -1f;
        }
        if (fastMode)
        {
            if (fastModeData == null)  // Nemusi byt nacitani ked sa nepozaduje FastMode
            {
                return -1f;
            }
            return fastModeData.wave_settings.patience_grace;
        }
        return data.wave_settings.patience_grace;
    }

    public static float getPatienceFloorAfter()
    {
        if (data == null || data.wave_settings == null) { // Data musia byt nacitane aj pri fastMode
            return -1f;
        }
        if (fastMode)
        {
            if (fastModeData == null)  // Nemusi byt nacitani ked sa nepozaduje FastMode
            {
                return -1f;
            }
            return fastModeData.wave_settings.patience_floor_after;
        }
        return data.wave_settings.patience_floor_after;
    }

    public static float getWaveFloor()
    {
        if ( data == null)
        {
            return -1f;
        }
        return data.wave_settings.wave_floor;
    }

    public static float getRatingThresholds()
    {
        if ( data == null)
        {
            return -1f;
        }
        return data.wave_settings.rating_thresholds;
    }

    public static float getOceanViewSatisfactionWeight()
    {
        if ( data == null)
        {
            return -1f;
        }
        return data.wave_settings.ocean_view_satisfaction_weight;
    }

    public static MainConfig getConfig()
    {
    return data;
    }

    public static void setFastMode(bool newFastMode)
    {
        fastMode = newFastMode;
    }
    public static bool getFastMode()
    {
        return fastMode;
    }
}
