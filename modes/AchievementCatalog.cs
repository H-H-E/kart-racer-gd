using System;
using System.Text.Json;

/// <summary>
/// Pure-C# Achievement definitions and Daily Contract templates shared between Godot and WASM.
/// Zero Godot dependency.
/// </summary>
public static class AchievementCatalog
{
    public readonly record struct AchievementDef(
        string Id,
        string Category,
        string Title,
        string Description,
        int XpReward,
        int ScrapReward,
        int NeonReward,
        int TechReward,
        string CosmeticRewardId);

    public readonly record struct DailyTemplate(
        string Id,
        string Label,
        int Target,
        int XpReward,
        int ScrapReward,
        int NeonReward,
        int TechReward,
        bool GrantsDropRoll);

    public static readonly AchievementDef[] All =
    {
        new("white_glove", "Precision", "WHITE-GLOVE SERVICE", "Deliver 3 VIP fares with < 10% panic in one run", 200, 0, 0, 0, "badge_white_glove"),
        new("zero_pit_ironman", "Precision", "ZERO-PIT IRONMAN", "Clear Shift 3 with 0 repairs used", 300, 80, 0, 0, "matte_carbon"),
        new("drift_king", "Precision", "NEON DRIFT KING", "Earn $500 drift style tips in one Shift", 200, 0, 0, 0, "magenta_smoke"),
        new("speed_demon", "Precision", "FLAT-OUT EXPRESS", "Deliver a Far fare in < 22s", 200, 0, 40, 0, ""),
        new("pacifist_highway", "Precision", "PACIFIST EXPRESSWAY", "Reach 2,500m on Endless Road with 0 collisions", 350, 0, 0, 0, "badge_highway_ace"),
        new("demolition_dispatch", "Combat", "NO-ROCKET WRECKER", "Wreck 3 Rivals in one Shift without rockets", 250, 0, 0, 0, "badge_enforcer_bane"),
        new("bounty_hunter", "Combat", "STREET BOUNTY", "Collect 5 Bounty Crates in one run", 200, 75, 0, 0, "hazard_stripe"),
        new("cop_breaker", "Combat", "ABOVE THE LAW", "Wreck a Metro Interceptor", 300, 0, 0, 40, "interceptor_bar"),
        new("window_justice", "Combat", "DRIVER-SIDE JUSTICE", "Score 3 Side-Window Flak hits in one Shift", 200, 50, 0, 0, ""),
        new("pack_wrecker", "Combat", "TRAFFIC PINBALL", "Trigger 2 pack takedowns in Endless Road", 250, 0, 0, 0, "toxic_green"),
        new("full_license", "World", "MASTER DISPATCHER", "Own all 4 Dispatcher Permits", 400, 100, 0, 0, ""),
        new("chop_shop_regular", "World", "CHOP-SHOP REGULAR", "Craft 3 different Chop-Shop weapons", 300, 0, 0, 50, "cyber_magenta"),
        new("district_tour", "World", "ALL-CITY TOUR", "Deliver a fare in all 4 districts in one run", 300, 0, 60, 0, ""),
        new("golden_touch", "World", "GOLDEN TOUCH", "Deliver 3 Golden Fares lifetime", 400, 0, 0, 0, "badge_golden_cabby"),
        new("shift_five_legend", "Fleet", "FIVE-SHIFT LEGEND", "Clear Shift 5 in one run", 500, 0, 0, 0, "gold_foil"),
        new("ten_k_express", "Fleet", "10K NIGHT RUNNER", "Reach 10,000m on Endless / Daily Road", 500, 0, 0, 0, "amber"),
        new("cab_master", "Fleet", "CERTIFIED ACE", "Reach Cab Mastery Lv 5 on any vehicle", 400, 0, 0, 0, "cyan"),
        new("full_fleet", "Fleet", "FULL MOTOR POOL", "Unlock all 6 cabs in the Garage", 400, 0, 0, 0, "neon_fin"),
    };

    public static readonly DailyTemplate[] DailyTemplates =
    {
        new("daily_fares_6", "Deliver 6 Fares", 6, 150, 60, 0, 0, false),
        new("daily_wrecks_4", "Wreck 4 Rivals", 4, 150, 0, 50, 0, false),
        new("daily_road_2500", "Drive 2,500m Endless Road", 2500, 150, 50, 0, 0, false),
        new("daily_outer_2", "Deliver 2 Harbor/Docks Fares", 2, 180, 0, 45, 0, false),
        new("daily_nearmiss_15", "Perform 15 Near-Misses", 15, 150, 0, 0, 40, false),
        new("daily_shift_2", "Clear Shift 2", 1, 220, 0, 0, 0, true),
    };

    public static AchievementDef? Find(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        for (int i = 0; i < All.Length; i++)
            if (string.Equals(All[i].Id, id.Trim(), StringComparison.Ordinal))
                return All[i];
        return null;
    }

    public static int[] PickDailyContractIndices(int dailySeed)
    {
        uint s = (uint)(dailySeed == 0 ? 20261219 : dailySeed);
        int n = DailyTemplates.Length;
        int[] indices = new int[n];
        for (int i = 0; i < n; i++) indices[i] = i;
        for (int i = n - 1; i > 0; i--)
        {
            s = s * 1664525u + 1013904223u;
            int j = (int)(s % (uint)(i + 1));
            (indices[i], indices[j]) = (indices[j], indices[i]);
        }
        return new[] { indices[0], indices[1], indices[2] };
    }

    public static string DailyContractsJson(int dailySeed)
    {
        int[] picked = PickDailyContractIndices(dailySeed);
        return JsonSerializer.Serialize(new[]
        {
            DailyTemplates[picked[0]],
            DailyTemplates[picked[1]],
            DailyTemplates[picked[2]]
        });
    }
}
