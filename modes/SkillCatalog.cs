using System;
using System.Collections.Generic;
using System.Text.Json;

/// <summary>
/// Pure-C# Pit Stop roguelite skill catalog and seeded draft generator shared between
/// Godot and the browser WebAssembly core. Zero Godot dependency.
/// </summary>
public static class SkillCatalog
{
    public const int MaxPassiveSkillsPerRun = 5;
    public const int RerollCost = 75;
    public const int PitRepairCost = 100;

    public readonly record struct SkillDef(
        string Id,
        string Name,
        string ShortTag,
        string Description,
        int RequiredRank,
        int Cost,
        bool Consumable);

    public static readonly SkillDef[] All =
    {
        new("armor_plating", "ARMOR PLATING", "ARM", "-25% hull damage & crash panic", 1, 200, false),
        new("nitrous_pack", "NITROUS PACK", "NOS", "+3 Nitrous charges (+100% boost)", 1, 150, true),
        new("fare_radar", "FARE RADAR", "RDR", "Prioritizes VIP & high-wealth fares", 1, 150, false),
        new("velvet_suspension", "VELVET SUSPENSION", "VLV", "-50% drift & light-bump panic", 1, 175, false),
        new("ramming_plow", "RAMMING PLOW", "RAM", "Boost rams deal 35 dmg & stun Rivals", 3, 225, false),
        new("drift_capacitor", "DRIFT CAPACITOR", "CAP", "4s of drift charges +1 Nitrous", 3, 200, false),
        new("surge_meter", "SURGE METER", "SRG", "Clean fare streak builds up to 2.0x payout", 3, 225, false),
        new("bounty_scanner", "BOUNTY SCANNER", "BNT", "+50% Rival bounty cash & Scrap", 3, 175, false),
        new("auto_flare", "AUTO-FLARE POD", "FLR", "Blocks 1st rocket hit per Shift", 5, 275, false),
        new("double_fare_rig", "DOUBLE-STACK TRUNK", "2X", "Hold 2 fares in queue simultaneously", 5, 300, false),
        new("turbo_bay_pass", "EXPRESS PIT PASS", "PIT", "Repair bays finish in 1.2s at 50% off", 5, 200, false),
        new("overclocked_ordnance", "OVERCLOCKED BARRELS", "OVC", "+50% weapon ammo, -35% cooldown", 5, 250, false),
    };

    public static SkillDef? Find(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return null;

        for (int i = 0; i < All.Length; i++)
        {
            if (string.Equals(All[i].Id, id, StringComparison.Ordinal))
                return All[i];
        }

        return null;
    }

    public static bool IsPassive(string id) => Find(id) is { Consumable: false };

    public static float SurgeMultiplier(int streak)
    {
        return streak <= 0 ? 1.0f : streak == 1 ? 1.25f : streak == 2 ? 1.5f : 2.0f;
    }

    public static int OverclockedAmmo(int baseAmmo, bool hasOverclocked)
    {
        return hasOverclocked ? (int)MathF.Ceiling(baseAmmo * 1.5f) : baseAmmo;
    }

    public static string[] RollDraft(
        int runSeed,
        int shiftNumber,
        int rerollCount,
        int playerRank,
        IReadOnlyCollection<string> ownedSkillIds)
    {
        var owned = new HashSet<string>(StringComparer.Ordinal);
        int ownedPassives = 0;
        if (ownedSkillIds != null)
        {
            foreach (string rawId in ownedSkillIds)
            {
                string trimmed = rawId?.Trim() ?? string.Empty;
                if (string.IsNullOrEmpty(trimmed) || !owned.Add(trimmed))
                    continue;
                if (IsPassive(trimmed))
                    ownedPassives++;
            }
        }

        int rank = Math.Max(1, playerRank);
        int shift = Math.Max(1, shiftNumber);
        int reroll = Math.Max(0, rerollCount);
        bool pinArmorSlot0 = shift == 1
            && reroll == 0
            && !owned.Contains("armor_plating")
            && ownedPassives < MaxPassiveSkillsPerRun;

        var eligible = new List<SkillDef>(All.Length);
        for (int i = 0; i < All.Length; i++)
        {
            SkillDef skill = All[i];
            if (skill.RequiredRank > rank)
                continue;
            if (!skill.Consumable && (owned.Contains(skill.Id) || ownedPassives >= MaxPassiveSkillsPerRun))
                continue;
            if (pinArmorSlot0 && skill.Id == "armor_plating")
                continue;
            eligible.Add(skill);
        }

        uint state = ((uint)runSeed * 0x9E3779B9u) ^ ((uint)shift * 0x85EBCA6Bu) ^ ((uint)(reroll + 1) * 0xC2B2AE35u);
        if (state == 0)
            state = 0x6D2B79F5u;

        uint NextUInt()
        {
            state += 0x9E3779B9u;
            uint z = state;
            z = (z ^ (z >> 16)) * 0x85EBCA6Bu;
            z = (z ^ (z >> 13)) * 0xC2B2AE35u;
            return z ^ (z >> 16);
        }

        for (int i = eligible.Count - 1; i > 0; i--)
        {
            int j = (int)(NextUInt() % (uint)(i + 1));
            (eligible[i], eligible[j]) = (eligible[j], eligible[i]);
        }

        var result = new List<string>(3);
        if (pinArmorSlot0)
            result.Add("armor_plating");

        for (int i = 0; i < eligible.Count && result.Count < 3; i++)
            result.Add(eligible[i].Id);

        if (result.Count < 3 && !result.Contains("nitrous_pack"))
            result.Add("nitrous_pack");

        return result.ToArray();
    }

    public static string RollDraftJson(int runSeed, int shiftNumber, int rerollCount, int playerRank, string ownedCsv)
    {
        string[] owned = string.IsNullOrWhiteSpace(ownedCsv)
            ? Array.Empty<string>()
            : ownedCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return JsonSerializer.Serialize(RollDraft(runSeed, shiftNumber, rerollCount, playerRank, owned));
    }
}
