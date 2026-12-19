using System;
using System.Text.Json;

/// <summary>
/// Pure-C# craftable Special weapon definitions, Mk.II upgrade costs, and stats
/// shared between Godot and WASM. Zero Godot dependency.
/// </summary>
public static class WeaponCatalog
{
    public const int AmmoReloadCost = 60;
    public const int HarborFareNeonCells = 15;
    public const int HarborPickupNeonCells = 10;
    public const int BoostPickupNeonCells = 5;
    public const int HighwayBoostNeonCells = 6;
    public const int HighwayWaterfrontNeonBonus = 20;
    public const int GunnerTechDrop = 15;
    public const int InterceptorTechDrop = 30;
    public const int RingwayFareTech = 20;
    public const int Shift3ClearTech = 25;
    public const int HighwayMilestoneTech = 25;
    public const int HarpoonCashBountyMk1 = 75;
    public const int HarpoonCashBountyMk2 = 110;
    public const int HarpoonScrapBounty = 15;

    public readonly record struct WeaponDef(
        string Id,
        string Name,
        string DropHint,
        int CraftScrap,
        int CraftNeon,
        int CraftTech,
        int UpgradeScrap,
        int UpgradeNeon,
        int UpgradeTech,
        int AmmoMk1,
        int AmmoMk2,
        int DamageMk1,
        int DamageMk2,
        float Range,
        float CooldownSeconds);

    public static readonly WeaponDef[] Craftables =
    {
        new("oil_slick", "OIL SLICK DROPPER", "Scrap: Enforcers/Docks • Neon: Harbor", 100, 40, 0, 150, 0, 60, 4, 6, 20, 25, 3.2f, 0.45f),
        new("emp_horn", "EMP HORN", "Scrap: Docks • Neon: Harbor/Highway", 80, 90, 0, 0, 120, 80, 3, 4, 30, 35, 11.0f, 0.55f),
        new("side_flak", "SIDE-WINDOW FLAK", "Scrap: Docks • Tech: Gunners/Ringway", 140, 0, 60, 200, 0, 120, 6, 9, 35, 45, 24.0f, 0.35f),
        new("magnet_harpoon", "BOUNTY HARPOON", "Neon: Harbor • Tech: Gunners/Interceptors", 0, 100, 100, 0, 160, 160, 3, 4, 25, 35, 32.0f, 0.50f),
    };

    public static WeaponDef? Find(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return null;

        string normalized = id.Trim();
        for (int i = 0; i < Craftables.Length; i++)
        {
            if (string.Equals(Craftables[i].Id, normalized, StringComparison.Ordinal))
                return Craftables[i];
        }

        return null;
    }

    public static bool CanCraftOrUpgrade(string id, int currentTier, int scrap, int neon, int tech)
    {
        WeaponDef? def = Find(id);
        if (def == null || currentTier >= 2)
            return false;

        if (currentTier <= 0)
            return scrap >= def.Value.CraftScrap && neon >= def.Value.CraftNeon && tech >= def.Value.CraftTech;

        return scrap >= def.Value.UpgradeScrap && neon >= def.Value.UpgradeNeon && tech >= def.Value.UpgradeTech;
    }

    public static int GetAmmo(string id, int tier)
    {
        WeaponDef? def = Find(id);
        if (def == null) return 0;
        return tier >= 2 ? def.Value.AmmoMk2 : def.Value.AmmoMk1;
    }

    public static int GetDamage(string id, int tier)
    {
        WeaponDef? def = Find(id);
        if (def == null) return 0;
        return tier >= 2 ? def.Value.DamageMk2 : def.Value.DamageMk1;
    }

    public static string GetShortLabel(string id) => id switch
    {
        "oil_slick" => "OIL SLICK",
        "emp_horn" => "EMP HORN",
        "side_flak" => "SIDE FLAK",
        "magnet_harpoon" => "HARPOON",
        "emp_shunt" => "EMP SHUNT",
        _ => (id ?? "READY").ToUpperInvariant()
    };

    public static string WeaponStatsJson(string id, int tier)
    {
        WeaponDef? def = Find(id);
        if (def == null)
            return "{}";

        bool mk2 = tier >= 2;
        return JsonSerializer.Serialize(new
        {
            id = def.Value.Id,
            name = def.Value.Name,
            ammo = mk2 ? def.Value.AmmoMk2 : def.Value.AmmoMk1,
            damage = mk2 ? def.Value.DamageMk2 : def.Value.DamageMk1,
            range = def.Value.Range,
            cooldown = def.Value.CooldownSeconds,
            tier = mk2 ? 2 : 1
        });
    }
}
