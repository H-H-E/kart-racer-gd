using System;

/// <summary>
/// Pure-C# Rival Faction archetype stats and spawn weighting shared between Godot and WASM.
/// Zero Godot dependency.
/// </summary>
public static class RivalArchetypeRules
{
    public enum RivalArchetype
    {
        Hustler = 0,
        Enforcer = 1,
        Gunner = 2,
        MetroInterceptor = 3
    }

    public readonly record struct ArchetypeSpec(
        RivalArchetype Kind,
        string Label,
        int VehicleOption,
        int MaxHp,
        float SpeedScale,
        float RamDamageMultiplier,
        float CashMultiplier,
        float ScrapMultiplier,
        bool ChasesPlayerOnly,
        string HexColor);

    public static readonly ArchetypeSpec[] All =
    {
        new(RivalArchetype.Hustler, "HUSTLER", 2, 80, 1.12f, 0.85f, 1.0f, 1.0f, false, "#19dbe8"),
        new(RivalArchetype.Enforcer, "ENFORCER", 4, 150, 0.92f, 1.40f, 1.2f, 2.0f, true, "#ff5a1f"),
        new(RivalArchetype.Gunner, "GUNNER", 3, 95, 1.05f, 1.00f, 1.2f, 1.0f, false, "#f7cb53"),
        new(RivalArchetype.MetroInterceptor, "INTERCEPTOR", 5, 130, 1.20f, 1.25f, 2.0f, 2.0f, true, "#111827"),
    };

    public static ArchetypeSpec Get(RivalArchetype kind)
        => All[Math.Clamp((int)kind, 0, All.Length - 1)];

    public static ArchetypeSpec Get(int index)
        => All[Math.Clamp(index, 0, All.Length - 1)];

    public static RivalArchetype PickForShiftAndDistrict(int shiftNumber, int districtIndex, float roll01)
    {
        float roll = Math.Clamp(roll01, 0.0f, 1.0f);
        if (districtIndex == 3)
            return roll < 0.20f ? RivalArchetype.Hustler : roll < 0.55f ? RivalArchetype.Enforcer : RivalArchetype.Gunner;
        if (shiftNumber >= 3 || districtIndex == 2)
            return roll < 0.30f ? RivalArchetype.Hustler : roll < 0.70f ? RivalArchetype.Enforcer : RivalArchetype.Gunner;
        if (shiftNumber == 2 || districtIndex == 1)
            return roll < 0.60f ? RivalArchetype.Hustler : RivalArchetype.Enforcer;
        return RivalArchetype.Hustler;
    }
}
