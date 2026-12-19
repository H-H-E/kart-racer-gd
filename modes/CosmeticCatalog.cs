using System;
using System.Collections.Generic;

/// <summary>
/// Pure-C# Full-Fleet cosmetic catalog across all 6 cabs and 5 slots.
/// Zero Godot dependency.
/// </summary>
public static class CosmeticCatalog
{
    public enum CosmeticSlot { Paint, Topper, Underglow, DriftTrail, Badge }

    public readonly record struct CosmeticDef(
        string Id,
        CosmeticSlot Slot,
        string Name,
        string HexColor,
        string Rarity, // "starter" | "achievement" | "rare" | "ultra"
        string SourceHint);

    public static readonly string[] StarterIds =
    {
        "taxi_yellow", "midnight_blue", "ivory",
        "classic_taxi", "topper_none",
        "underglow_none",
        "sparks",
        "badge_rookie_meter"
    };

    public static readonly CosmeticDef[] All =
    {
        new("taxi_yellow", CosmeticSlot.Paint, "Taxi Yellow", "#f2b705", "starter", "Free Starter"),
        new("midnight_blue", CosmeticSlot.Paint, "Midnight Blue", "#19263d", "starter", "Free Starter"),
        new("ivory", CosmeticSlot.Paint, "Pearl Ivory", "#e9e5d6", "starter", "Free Starter"),
        new("cyber_magenta", CosmeticSlot.Paint, "Cyber Magenta", "#ed297f", "achievement", "Chop-Shop Regular"),
        new("hazard_stripe", CosmeticSlot.Paint, "Hazard Amber", "#ff7a18", "achievement", "Street Bounty"),
        new("matte_carbon", CosmeticSlot.Paint, "Matte Carbon", "#1c1e26", "achievement", "Zero-Pit Ironman"),
        new("holo_chrome", CosmeticSlot.Paint, "Holo Chrome", "#bfe9ff", "rare", "Rare Drop"),
        new("gold_foil", CosmeticSlot.Paint, "24K Gold Foil", "#ffd84d", "ultra", "Ultra-Rare Drop / Shift 5"),

        new("classic_taxi", CosmeticSlot.Topper, "Classic TAXI Sign", "#f2b705", "starter", "Free Starter"),
        new("topper_none", CosmeticSlot.Topper, "Sleek Delete", "#000000", "starter", "Free Starter"),
        new("neon_fin", CosmeticSlot.Topper, "Cyber Fin", "#00f0ff", "achievement", "Full Motor Pool"),
        new("interceptor_bar", CosmeticSlot.Topper, "Interceptor Bar", "#ff2244", "achievement", "Above the Law"),
        new("holo_crown", CosmeticSlot.Topper, "Holo Crown", "#ffd84d", "rare", "Rare Drop"),

        new("underglow_none", CosmeticSlot.Underglow, "Stock Shadow", "#000000", "starter", "Free Starter"),
        new("cyan", CosmeticSlot.Underglow, "Cyan Pulse", "#00f0ff", "achievement", "Certified Ace"),
        new("magenta", CosmeticSlot.Underglow, "Neon Rose", "#ff2d7a", "rare", "Rare Drop"),
        new("amber", CosmeticSlot.Underglow, "Street Amber", "#ffb020", "achievement", "10K Night Runner"),
        new("toxic_green", CosmeticSlot.Underglow, "Acid Lime", "#24ffa1", "achievement", "Traffic Pinball"),
        new("prismatic", CosmeticSlot.Underglow, "Prismatic Shift", "#ffffff", "ultra", "Ultra-Rare Drop"),

        new("sparks", CosmeticSlot.DriftTrail, "Amber Sparks", "#ffd040", "starter", "Free Starter"),
        new("cyan_plasma", CosmeticSlot.DriftTrail, "Cyan Plasma", "#35e7f2", "achievement", "Rank 3"),
        new("magenta_smoke", CosmeticSlot.DriftTrail, "Magenta Burn", "#ff3b8d", "achievement", "Neon Drift King"),
        new("nitro_blue", CosmeticSlot.DriftTrail, "Cobalt Jet", "#3b82f6", "rare", "Rare Drop"),
        new("gold_confetti", CosmeticSlot.DriftTrail, "Gold Jackpot", "#ffe066", "ultra", "Ultra-Rare Drop"),

        new("badge_rookie_meter", CosmeticSlot.Badge, "[METER]", "#f5c451", "starter", "Free Starter"),
        new("badge_white_glove", CosmeticSlot.Badge, "[GLOVE]", "#ffffff", "achievement", "White-Glove Service"),
        new("badge_enforcer_bane", CosmeticSlot.Badge, "[WRECK]", "#ff5a1f", "achievement", "No-Rocket Wrecker"),
        new("badge_highway_ace", CosmeticSlot.Badge, "[ACE]", "#35e7f2", "achievement", "Pacifist Expressway"),
        new("badge_golden_cabby", CosmeticSlot.Badge, "[CROWN]", "#ffd84d", "achievement", "Golden Touch"),
        new("badge_syndicate_slayer", CosmeticSlot.Badge, "[BOSS]", "#ff2d7a", "achievement", "Co-op Raid Clear"),

        new("raid_crimson_chrome", CosmeticSlot.Paint, "Raid Crimson Chrome", "#ff1e4d", "raid", "Co-op Raid Drop"),
        new("syndicate_siren", CosmeticSlot.Topper, "Syndicate Siren", "#ff1e4d", "raid", "Co-op Raid Drop"),
        new("boss_aura", CosmeticSlot.Underglow, "Boss Aura", "#ff1e4d", "raid", "Co-op Raid Drop"),
    };

    public static CosmeticDef? Find(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        for (int i = 0; i < All.Length; i++)
            if (string.Equals(All[i].Id, id.Trim(), StringComparison.Ordinal))
                return All[i];
        return null;
    }

    public static CosmeticDef[] DropPool(string rarity)
    {
        var list = new List<CosmeticDef>();
        for (int i = 0; i < All.Length; i++)
            if (string.Equals(All[i].Rarity, rarity, StringComparison.Ordinal))
                list.Add(All[i]);
        return list.ToArray();
    }
}
