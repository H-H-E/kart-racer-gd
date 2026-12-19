using System;
using System.Text.Json;

/// <summary>
/// Pure-C# Daily City mutator definitions and deterministic pair picker shared between Godot and WASM.
/// Zero Godot dependency.
/// </summary>
public static class MutatorRules
{
    public readonly record struct MutatorDef(string Id, string Name, string Description, float RewardMultiplier);

    public static readonly MutatorDef[] All =
    {
        new("all_vips", "VIP GALA", "100% VIP fares", 1.20f),
        new("glass_cannons", "GLASS CANNONS", "50 max HP; 2x weapon damage", 1.25f),
        new("double_rockets", "ORDNANCE SURGE", "6x Rocket pickups & fast fire", 1.15f),
        new("no_repair_bays", "NO PIT SERVICE", "Street repair bays closed", 1.30f),
        new("hyper_drift", "SLIPPERY STREETS", "2x drift speed & style tips", 1.20f),
        new("interceptor_swarm", "HOT PURSUIT", "Metro Interceptors start active", 1.35f),
        new("golden_rush", "GOLD RUSH", "45% Golden Fare spawn rate", 1.15f),
        new("speed_demon", "OVERDRIVE", "+20% top speed & acceleration", 1.15f)
    };

    public static (int First, int Second) PickDailyMutators(int dailySeed)
    {
        uint h = (uint)dailySeed * 2654435761u;
        int a = (int)(h % (uint)All.Length);
        h = (h ^ (h >> 13)) * 1597334677u;
        int b = (int)(h % (uint)(All.Length - 1));
        if (b >= a) b++;
        return (a, b);
    }

    public static string DailyMutatorsJson(int dailySeed)
    {
        var (a, b) = PickDailyMutators(dailySeed);
        return JsonSerializer.Serialize(new[] { All[a], All[b] });
    }
}
