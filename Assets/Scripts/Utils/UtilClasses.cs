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

    public override string ToString()
    {
        return $"ResourceConfig [coins: {coins}]";
    }
}

[Serializable]
public class EnergyRewardConfig
{
    public int rating;
    public int energy;
}

// FR-38 až FR-41: Energy a Speed Up boost.
// JsonUtility pri chýbajúcej sekcii vytvorí inštanciu s týmito predvolenými hodnotami,
// takže minimálny JSON bez energy_settings ostáva platný.
[Serializable]
public class EnergySettingsConfig
{
    public int initial_energy = 0;
    public int speed_up_cost = 3;
    // 2 = obsluha je 2× rýchlejšia, čiže čas obsluhy je polovičný (FR-39).
    public float boost_speed_multiplier = 2f;
    public float boost_duration = 15f;
    public EnergyRewardConfig[] wave_rewards;

    public void Validate()
    {
        if (initial_energy < 0)
            throw new ArgumentOutOfRangeException(nameof(initial_energy),
                "energy_settings.initial_energy cannot be negative.");
        if (speed_up_cost < 0)
            throw new ArgumentOutOfRangeException(nameof(speed_up_cost),
                "energy_settings.speed_up_cost cannot be negative.");
        if (float.IsNaN(boost_speed_multiplier) || float.IsInfinity(boost_speed_multiplier) ||
            boost_speed_multiplier < 1f)
            throw new ArgumentOutOfRangeException(nameof(boost_speed_multiplier),
                "energy_settings.boost_speed_multiplier must be at least 1.");
        if (float.IsNaN(boost_duration) || float.IsInfinity(boost_duration) || boost_duration <= 0f)
            throw new ArgumentOutOfRangeException(nameof(boost_duration),
                "energy_settings.boost_duration must be greater than zero.");

        if (wave_rewards == null)
            return;

        for (int i = 0; i < wave_rewards.Length; i++)
        {
            var reward = wave_rewards[i];
            if (reward == null)
                continue;
            if (reward.energy < 0)
                throw new ArgumentException($"energy_settings.wave_rewards rating {reward.rating} energy cannot be negative.");
            for (int j = 0; j < i; j++)
            {
                if (wave_rewards[j] != null && wave_rewards[j].rating == reward.rating)
                    throw new ArgumentException($"energy_settings.wave_rewards rating {reward.rating} is defined twice.");
            }
        }
    }

    public override string ToString()
    {
        return $"EnergySettingsConfig [initial_energy: {initial_energy}, speed_up_cost: {speed_up_cost}, " +
            $"boost_speed_multiplier: {boost_speed_multiplier}, boost_duration: {boost_duration}]";
    }
}

// NFR-09: nápovedy prvého hrania. Sekcia je voliteľná; JsonUtility pri chýbajúcej
// sekcii vytvorí inštanciu s týmito predvolenými hodnotami.
[Serializable]
public class HintSettingsConfig
{
    // Koľko sekúnd simulácie čaká nápoveda k prvému bottlenecku na presun Worker-a.
    public float bottleneck_hint_delay = 10f;
    // Koľko sekúnd reálneho času ostane nápoveda na obrazovke.
    public float hint_duration = 8f;

    public void Validate()
    {
        if (float.IsNaN(bottleneck_hint_delay) || float.IsInfinity(bottleneck_hint_delay) ||
            bottleneck_hint_delay < 0f)
            throw new ArgumentOutOfRangeException(nameof(bottleneck_hint_delay),
                "hint_settings.bottleneck_hint_delay cannot be negative.");
        if (float.IsNaN(hint_duration) || float.IsInfinity(hint_duration) || hint_duration <= 0f)
            throw new ArgumentOutOfRangeException(nameof(hint_duration),
                "hint_settings.hint_duration must be greater than zero.");
    }

    public override string ToString()
    {
        return $"HintSettingsConfig [bottleneck_hint_delay: {bottleneck_hint_delay}, hint_duration: {hint_duration}]";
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
    public EnergySettingsConfig energy_settings;
    public HintSettingsConfig hint_settings;
    public BuildingsConfig[] buildings;
    public WorkerInitialState[] workers;
    public WaveSettingsConfig wave_settings;

    public override string ToString()
    {
        return $"MainConfig:\n  {workerConfig}\n  {needStateConfig}\n  {resourceConfig}\n  {energy_settings}";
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
public class FastModeEnergySettings
{
    public float boost_duration;
}

[Serializable]
public class FastModeHintSettings
{
    // 0 alebo chýbajúca hodnota znamená, že platí hodnota z config.json.
    public float bottleneck_hint_delay;
}

[Serializable]
public class FastModeConfig
{
    public FastModeBuildings[] buildings;
    public FastModeWaveSettings wave_settings;
    public FastModeEnergySettings energy_settings;
    public FastModeHintSettings hint_settings;
}
