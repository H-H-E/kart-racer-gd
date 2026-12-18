using System;

/// <summary>
/// Pure-C# signature cab passives, dual-path vehicle unlock rules, repair perk discounts,
/// and 5-tier Cab Mastery progression shared between Godot and WASM. Zero Godot dependency.
/// </summary>
public static class CabPerkRules
{
    public const int VehicleCount = 6;
    public const int MaxMasteryLevel = 5;

    public readonly record struct CabPerkDef(int VehicleIndex, string PerkName, string Summary);

    public readonly record struct VehicleUnlockRule(
        string Description,
        int RequiredCash,
        int RequiredEndlessDistance,
        int RequiredRank);

    public static readonly CabPerkDef[] Perks =
    {
        new(0, "METER HUSTLE", "+15% fare base when boarding within 15s of drop-off"),
        new(1, "STEEL BUMPER", "Glance-immune; +50% ram knockback & +10 ram dmg"),
        new(2, "APEX DRIFTER", "+20% drift exit surge; 2.5x ThrillSeeker tips"),
        new(3, "SLIPSTREAM PHASE", "Near-misses grant +18% top speed for 2.0s"),
        new(4, "VIP LOUNGE", "VIPs cannot bail above 40% HP; +25% VIP clean bonus"),
        new(5, "OLD-SCHOOL GRIT", "-50% repair cost; +10% tip per 25% hull missing"),
    };

    public static readonly VehicleUnlockRule[] UnlockRules =
    {
        new("STARTER CAB", 0, 0, 1),
        new("$2,500 RUN OR RANK 2", 2500, 0, 2),
        new("1,500 M ENDLESS OR RANK 3", 0, 1500, 3),
        new("4,000 M ENDLESS OR RANK 5", 0, 4000, 5),
        new("$8,500 RUN OR RANK 7", 8500, 0, 7),
        new("CROWN VICTORIA", 0, 0, 1),
    };

    private static readonly int[] MasteryThresholds = { 0, 300, 900, 2000, 4000 };

    public static CabPerkDef GetPerk(int vehicleIndex)
        => Perks[Math.Clamp(vehicleIndex, 0, Perks.Length - 1)];

    public static VehicleUnlockRule GetUnlockRule(int option)
        => UnlockRules[Math.Clamp(option, 0, UnlockRules.Length - 1)];

    public static bool CheckVehicleUnlock(int option, int highestCash, int bestEndlessDistance, int dispatchRank)
    {
        VehicleUnlockRule rule = GetUnlockRule(option);
        if (rule.RequiredCash == 0 && rule.RequiredEndlessDistance == 0 && rule.RequiredRank <= 1)
            return true;

        bool cashMet = rule.RequiredCash > 0 && highestCash >= rule.RequiredCash;
        bool distanceMet = rule.RequiredEndlessDistance > 0 && bestEndlessDistance >= rule.RequiredEndlessDistance;
        bool rankMet = rule.RequiredRank > 1 && dispatchRank >= rule.RequiredRank;
        return cashMet || distanceMet || rankMet;
    }

    public static int ComputeMasteryLevel(int xp)
    {
        int safeXp = Math.Max(0, xp);
        for (int i = MasteryThresholds.Length - 1; i >= 0; i--)
        {
            if (safeXp >= MasteryThresholds[i])
                return i + 1;
        }
        return 1;
    }

    public static int MasteryXpForLevel(int level)
        => MasteryThresholds[Math.Clamp(level - 1, 0, MasteryThresholds.Length - 1)];

    public static int NextMasteryThreshold(int level)
        => level >= MaxMasteryLevel ? MasteryThresholds[4] : MasteryThresholds[Math.Clamp(level, 1, 4)];

    public static float MasteryPayoutBonus(int level)
        => level >= 5 ? 0.05f : level >= 2 ? 0.03f : 0.0f;

    public static bool GrantsStartingNitrous(int level) => level >= 4;

    public static int ComputeRepairCost(int baseFee, int perHp, int maxCost, int currentHp, int vehicleIndex, bool hasExpressPass)
    {
        int missing = Math.Max(0, 100 - Math.Clamp(currentHp, 0, 100));
        int raw = Math.Min(maxCost, baseFee + missing * perHp);
        float mult = (vehicleIndex == 5 ? 0.5f : 1.0f) * (hasExpressPass ? 0.5f : 1.0f);
        return Math.Max(10, (int)MathF.Round(raw * mult));
    }

    public static int ComputePitRepairCost(int vehicleIndex)
        => vehicleIndex == 5 ? SkillCatalog.PitRepairCost / 2 : SkillCatalog.PitRepairCost;

    public static float ComputeBattleScarredTipBonus(int vehicleIndex, int currentHp)
    {
        if (vehicleIndex != 5)
            return 0.0f;

        int missing = 100 - Math.Clamp(currentHp, 0, 100);
        int stacks = Math.Clamp(missing / 25, 0, 3);
        return stacks * 0.10f;
    }
}
