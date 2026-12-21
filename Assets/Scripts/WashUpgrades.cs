using System;
using UnityEngine;

public enum UpgradeType
{
    Restaurant,
    Soap,
    Sponge,
    Timer,
    GoldenPlate,
    AutoOrder,
    AutoWash
}

[Serializable]
public class UpgradeConfig
{
    public UpgradeType type;
    public string label;
    public float baseValue;
    public float valuePerLevel;
}

public sealed class WashUpgrades
{
    private static readonly decimal[] RestaurantRates = { 0.50m, 1m, 1.75m, 3m, 5m, 10m, 25m, 60m, 100m, 300m };

    private static decimal[] Costs(UpgradeType type) => Prices[(int)type];

    private static readonly decimal[][] Prices =
    {
        new decimal[] { 3, 7, 15, 40, 80, 175, 300, 1000, 5000 }, // Restaurant
        new decimal[] { 5, 10, 30, 50 }, // Soap
        new decimal[] { 2, 5, 10, 30, 75, 150, 350, 800, 1500 }, // Sponge
        new decimal[] { 50, 75, 100, 200, 350, 700, 1500, 3000, 5000, 10000 }, // Timer
        new decimal[] { 150, 750, 1500, 3500, 8000, 15000, 40000, 75000, 150000, 500000 }, // Golden plate
        new decimal[] { 3000 }, // Auto order
        new decimal[] { 50000 } // Auto wash
    };

    public bool AutoOrder => IsMaxed(UpgradeType.AutoOrder);
    public bool AutoWash => IsMaxed(UpgradeType.AutoWash);
    private readonly UpgradeConfig[] _configs;
    private readonly int[] _levels;

    public WashUpgrades() : this(CreateDefaultConfigs())
    {
    }

    public WashUpgrades(UpgradeConfig[] configs)
    {
        _configs = BuildConfigTable(configs);
        _levels = new int[_configs.Length];
        Reset();
    }

    public static UpgradeConfig[] CreateDefaultConfigs()
    {
        return new[]
        {
            new UpgradeConfig { type = UpgradeType.Restaurant, label = "Restaurant" },
            new UpgradeConfig { type = UpgradeType.Soap, label = "Soap", baseValue = 0.25f, valuePerLevel = 0.08f },
            new UpgradeConfig { type = UpgradeType.Sponge, label = "Sponge", baseValue = 0.12f, valuePerLevel = 0.025f },
            new UpgradeConfig { type = UpgradeType.Timer, label = "Timer", baseValue = 30f, valuePerLevel = 3f },
            new UpgradeConfig { type = UpgradeType.GoldenPlate, label = "Golden Plate", baseValue = 0.01f, valuePerLevel = 0.02f },
            new UpgradeConfig { type = UpgradeType.AutoOrder, label = "Auto Order" },
            new UpgradeConfig { type = UpgradeType.AutoWash, label = "Auto Wash" }
        };
    }

    public void ApplyConfigs(UpgradeConfig[] configs)
    {
        UpgradeConfig[] table = BuildConfigTable(configs);
        for (int i = 0; i < table.Length; i++)
        {
            _configs[i] = table[i];
            _levels[i] = Mathf.Clamp(_levels[i], 1, Prices[i].Length + 1);
        }
    }

    public int GetLevel(UpgradeType type) => _levels[(int)type];

    public float GetIncrement(UpgradeType type) => _configs[(int)type].valuePerLevel;

    public int GetMaxLevel(UpgradeType type) => Costs(type).Length + 1;

    public bool IsMaxed(UpgradeType type) => GetLevel(type) >= GetMaxLevel(type);

    public string GetLabel(UpgradeType type)
    {
        string label = _configs[(int)type].label;
        return string.IsNullOrWhiteSpace(label) ? type.ToString() : label;
    }

    public float GetValue(UpgradeType type)
    {
        if (type == UpgradeType.Restaurant)
            return (float)RegularPlatePrice;
        UpgradeConfig config = _configs[(int)type];
        return config.baseValue + (GetLevel(type) - 1) * config.valuePerLevel;
    }

    public decimal GetCost(UpgradeType type) => IsMaxed(type) ? 0m : Costs(type)[GetLevel(type) - 1];

    public bool TryBuy(UpgradeType type, ref decimal balance)
    {
        if (IsMaxed(type))
        {
            return false;
        }

        decimal cost = GetCost(type);
        if (balance < cost)
        {
            return false;
        }

        balance -= cost;
        _levels[(int)type]++;
        return true;
    }

    public void Reset()
    {
        for (int i = 0; i < _levels.Length; i++)
        {
            _levels[i] = 1;
        }
    }

    public decimal RegularPlatePrice => RestaurantRate(GetLevel(UpgradeType.Restaurant));

    public decimal RestaurantRate(int level) => RestaurantRates[level - 1];

    public decimal BatchPrice(int restaurant) => 0.01m * (1 << (restaurant - 1));

    public float EraseStrength => Mathf.Clamp(GetValue(UpgradeType.Soap), 0.01f, 5f);
    public float BrushRadius => Mathf.Clamp(GetValue(UpgradeType.Sponge), 0.03f, 0.8f);
    public float ShiftDuration => Mathf.Max(1f, GetValue(UpgradeType.Timer));
    public float GoldenChance => Mathf.Clamp01(GetValue(UpgradeType.GoldenPlate));

    private static UpgradeConfig[] BuildConfigTable(UpgradeConfig[] source)
    {
        UpgradeConfig[] defaults = CreateDefaultConfigs();
        var table = new UpgradeConfig[defaults.Length];

        for (int i = 0; i < defaults.Length; i++)
        {
            table[i] = defaults[i];
        }

        if (source == null)
        {
            return table;
        }

        for (int i = 0; i < source.Length; i++)
        {
            UpgradeConfig entry = source[i];
            if (entry == null)
            {
                continue;
            }

            int index = (int)entry.type;
            if (index >= 0 && index < table.Length)
            {
                table[index] = new UpgradeConfig
                {
                    type = entry.type,
                    label = string.IsNullOrWhiteSpace(entry.label) ? defaults[index].label : entry.label,
                    baseValue = entry.baseValue,
                    valuePerLevel = entry.valuePerLevel
                };
            }
        }

        return table;
    }
}
