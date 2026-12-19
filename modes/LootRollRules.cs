using System;
using System.Collections.Generic;
using System.Text.Json;

/// <summary>
/// Pure-C# deterministic cosmetic drop roller with 8-roll pity guarantee and duplicate salvage.
/// Zero Godot dependency.
/// </summary>
public static class LootRollRules
{
    public const float GoldenFareChance = 0.12f;
    public const float AceRivalChance = 0.15f;
    public const int PityThreshold = 8;
    public const int ResourceJackpotScrap = 100;
    public const int ResourceJackpotNeon = 50;
    public const int DuplicateScrap = 150;
    public const int DuplicateXp = 100;

    public readonly record struct DropOutcome(
        string Kind, // "resource" | "cosmetic" | "duplicate"
        string CosmeticId,
        int ScrapBonus,
        int NeonBonus,
        int XpBonus,
        int NewPityCounter);

    public static DropOutcome Roll(
        int seed,
        int rollNonce,
        int pityCounter,
        IReadOnlyCollection<string> ownedCosmetics,
        bool guaranteeCosmetic = false)
    {
        uint s = (uint)(seed * 397 ^ rollNonce * 7919 ^ 0x9E3779B9);
        s = s * 1664525u + 1013904223u;
        float u = (s & 0xFFFFFFu) / 16777216.0f;
        s = s * 1664525u + 1013904223u;
        uint pick = s;

        int nextPity = Math.Max(0, pityCounter) + 1;
        bool pityHit = guaranteeCosmetic || nextPity >= PityThreshold;

        if (!pityHit && u < 0.70f)
        {
            return new DropOutcome("resource", "", ResourceJackpotScrap, ResourceJackpotNeon, 0, nextPity);
        }

        string rarity = (!pityHit && u >= 0.92f) || (pityHit && (pick % 10) >= 7) ? "ultra" : "rare";
        CosmeticCatalog.CosmeticDef[] pool = CosmeticCatalog.DropPool(rarity);
        if (pool.Length == 0)
            return new DropOutcome("resource", "", ResourceJackpotScrap, ResourceJackpotNeon, 0, nextPity);

        var owned = new HashSet<string>(StringComparer.Ordinal);
        if (ownedCosmetics != null)
            foreach (string id in ownedCosmetics) owned.Add(id);

        if (pityHit)
        {
            var unowned = new List<CosmeticCatalog.CosmeticDef>();
            foreach (var c in pool) if (!owned.Contains(c.Id)) unowned.Add(c);
            if (unowned.Count == 0)
            {
                var other = CosmeticCatalog.DropPool(rarity == "ultra" ? "rare" : "ultra");
                foreach (var c in other) if (!owned.Contains(c.Id)) unowned.Add(c);
            }
            if (unowned.Count > 0)
            {
                var chosen = unowned[(int)(pick % (uint)unowned.Count)];
                return new DropOutcome("cosmetic", chosen.Id, 0, 0, 0, 0);
            }
            return new DropOutcome("duplicate", pool[(int)(pick % (uint)pool.Length)].Id, DuplicateScrap, 0, DuplicateXp, 0);
        }

        var rolled = pool[(int)(pick % (uint)pool.Length)];
        if (owned.Contains(rolled.Id))
            return new DropOutcome("duplicate", rolled.Id, DuplicateScrap, 0, DuplicateXp, 0);

        return new DropOutcome("cosmetic", rolled.Id, 0, 0, 0, 0);
    }

    public static string RollJson(int seed, int rollNonce, int pityCounter, string ownedCsv, bool guaranteeCosmetic)
    {
        var owned = string.IsNullOrWhiteSpace(ownedCsv)
            ? Array.Empty<string>()
            : ownedCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        DropOutcome outcome = Roll(seed, rollNonce, pityCounter, owned, guaranteeCosmetic);
        return JsonSerializer.Serialize(new
        {
            kind = outcome.Kind,
            cosmeticId = outcome.CosmeticId,
            scrapBonus = outcome.ScrapBonus,
            neonBonus = outcome.NeonBonus,
            xpBonus = outcome.XpBonus,
            newPityCounter = outcome.NewPityCounter
        });
    }
}
