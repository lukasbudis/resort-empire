using UnityEngine;
using System;

public class UtilClasses
{
    
}

[Serializable]
public class WorkerConfig
{
    public int maxWorkers;
    public float unstaffedPerformanceMultiplier = 0.33f;

    public void Validate()
    {
        if (float.IsNaN(unstaffedPerformanceMultiplier) ||
            float.IsInfinity(unstaffedPerformanceMultiplier) ||
            unstaffedPerformanceMultiplier <= 0f ||
            unstaffedPerformanceMultiplier >= 1f)
            throw new ArgumentOutOfRangeException(nameof(unstaffedPerformanceMultiplier),
                "Unstaffed performance must be greater than zero and less than one.");
    }

    public override string ToString()
    {
        return $"WorkerConfig [maxWorkers: {maxWorkers}]";
    }
}

[Serializable]
public class NeedStateConfig
{
    // Waiting units (seated ones excluded) above which a need can enter BOTTLENECK (FR-09).
    // JsonUtility keeps this value when the key is missing, so -1 makes it mandatory.
    public int bottleneckThreshold = -1;

    public void Validate()
    {
        if (bottleneckThreshold < 0)
            throw new ArgumentOutOfRangeException(nameof(bottleneckThreshold),
                "needStateConfig.bottleneckThreshold must be set and cannot be negative.");
    }

    public override string ToString()
    {
        return $"NeedStateConfig [bottleneckThreshold: {bottleneckThreshold}]";
    }
}

[Serializable]
public class ResourceConfig
{
    public int coins;
    public int currentEnergy;

    public override string ToString()
    {
        return $"ResourceConfig [coins: {coins}, currentEnergy: {currentEnergy}]";
    }
}

[Serializable]
public class LevelConfig
{
    public int level;
    public int capacity;
    public int upgrade_cost;
    public int resort_value_gain;
    public void Validate(string buildingId)
    {
        if (upgrade_cost < 0)
            throw new ArgumentException($"Building '{buildingId}' level {level} upgrade_cost cannot be negative.");
        if (resort_value_gain < 0)
            throw new ArgumentException($"Building '{buildingId}' level {level} resort_value_gain cannot be negative.");
    }
}

[Serializable]
public class BuildingsConfig
{
    public string id;
    public string need;
    public float service_time;
    public int unlock_cost;
    public int unlock_resort_value;
    public int unlock_wave;
    public LevelConfig[] levels;

    public void Validate()
    {
        if (unlock_cost < 0)
            throw new ArgumentException($"Building '{id}' unlock_cost cannot be negative.");
        if (unlock_resort_value < 0)
            throw new ArgumentException($"Building '{id}' unlock_resort_value cannot be negative.");

        if (levels != null)
        {
            foreach (var lvl in levels)
                lvl?.Validate(id);
        }
    }
}

[Serializable]
public class WorkerInitialState
{
    public string id;
    public string buildingId;
}

[Serializable]
public class NeedsConfig
{
    public int rooms;
    public int drinks;
    public int food;
    public int relax;
    public int ocean_view;

}

[Serializable]
public class WavesConfig
{
    public int wave_id;
    public int guests;
    public NeedsConfig needs;

}

[Serializable]
public class WaveRatingConfig
{
    public int lower_bound;
    public int upper_bound;
    public int rating;
    public float coins_rating_mult;
}

[Serializable]
public class WaveSettingsConfig
{
    public float wave_timer;
    public int coins_per_unit;
    public WavesConfig[] waves;
    public WaveRatingConfig[] wave_rating;
    public float patience_grace;
    public float patience_floor_after;
    public float wave_floor;
    public float rating_thresholds;
    public float ocean_view_satisfaction_weight;
    public float unit_floor;
}

[Serializable]
public class MainConfig
{
    public WorkerConfig workerConfig;
    public NeedStateConfig needStateConfig;
    public ResourceConfig resourceConfig;
    public BuildingsConfig[] buildings;
    public WorkerInitialState[] workers;
    public WaveSettingsConfig wave_settings;

    public override string ToString()
    {
        return $"MainConfig:\n  {workerConfig}\n  {needStateConfig}\n  {resourceConfig}";
    }
}

[Serializable]
public class FastModeBuildings
{
    public string id;
    public float service_time;
}

[Serializable]
public class FastModeWaveSettings
{
    public float wave_timer;
    public float patience_grace;
    public float patience_floor_after;
}

[Serializable]
public class FastModeConfig
{
    public FastModeBuildings[] buildings;
    public FastModeWaveSettings wave_settings;
}
