using System;
using System.Collections.Generic;

/// <summary>
/// Pure-C# Dispatcher Permit definitions and unlock gates shared between Godot and WASM.
/// Zero Godot dependency.
/// </summary>
public static class PermitCatalog
{
    public readonly record struct PermitDef(
        string Id,
        string Name,
        int DistrictIndex,
        int RequiredRank,
        int ScrapCost,
        float FareMultiplier,
        string Description);

    public static readonly PermitDef[] All =
    {
        new("permit_downtown", "DOWNTOWN STANDARD", 0, 1, 0, 1.00f, "Core metro fares and Hustler dispatch."),
        new("permit_harbor", "WATERFRONT CONCIERGE", 1, 3, 120, 1.20f, "+20% Neon Harbor fares, high-VIP rate, +15% wet-drift bonus."),
        new("permit_docks", "NIGHT-HAUL CONTRABAND", 2, 5, 220, 1.25f, "+25% Industrial Docks express fares, +35 Scrap, extra Docks crates."),
        new("permit_ringway", "LOCKDOWN INTERCEPTOR", 3, 7, 350, 1.35f, "+35% Ringway fares, extra Rocket pickups & Interceptor bounties.")
    };

    public static PermitDef? Find(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return null;

        for (int i = 0; i < All.Length; i++)
        {
            if (string.Equals(All[i].Id, id.Trim(), StringComparison.Ordinal))
                return All[i];
        }

        return null;
    }

    public static PermitDef ForDistrict(int districtIndex)
        => All[Math.Clamp(districtIndex, 0, All.Length - 1)];

    public static bool CanUnlock(string id, int rank, int scrap, IReadOnlyCollection<string> ownedPermits)
    {
        PermitDef? found = Find(id);
        if (found == null)
            return false;

        var p = found.Value;
        if (ownedPermits != null)
        {
            foreach (string existing in ownedPermits)
            {
                if (string.Equals(existing, p.Id, StringComparison.Ordinal))
                    return false;
            }
        }

        return rank >= p.RequiredRank && scrap >= p.ScrapCost;
    }
}
