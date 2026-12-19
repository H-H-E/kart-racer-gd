using Godot;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

public static class RunRecordManager
{
    private const string RecordsFilePath = "user://pain_taxi_records.json";
    private static string ResolvedRecordsFilePath => HarnessProfile.Resolve(RecordsFilePath);

    public class RunRecordData
    {
        public int SchemaVersion { get; set; } = ProgressionRules.CurrentSchemaVersion;
        public int BestShiftNumber { get; set; } = 1;
        public int HighestTotalCash { get; set; } = 0;
        public int HighestSingleFare { get; set; } = 0;
        public int TotalFaresDelivered { get; set; } = 0;
        public int TotalStyleTipsEarned { get; set; } = 0;

        /// <summary>
        /// Best endless distance per run seed, keyed by the seed as text. Seeded runs are
        /// repeatable, so a seed is a fair yardstick for comparing attempts.
        /// </summary>
        public Dictionary<string, int> BestEndlessDistanceBySeed { get; set; } = new();

        /// <summary>Best endless distance across every seed, used for garage unlocks.</summary>
        public int BestEndlessDistance { get; set; } = 0;

        // Stage 01 (SchemaVersion 2) progression fields
        public int DispatchXp { get; set; } = 0;
        public int DispatchRank { get; set; } = 1;
        public int Scrap { get; set; } = 0;
        public int LifetimeRivalsWrecked { get; set; } = 0;
        public int LifetimeEndlessTakedowns { get; set; } = 0;

        // Stage 02 (SchemaVersion 3) Cab Mastery & Pit Stop draft tracking
        public int[] CabMasteryXp { get; set; } = new int[CabPerkRules.VehicleCount];
        public int TotalSkillDraftsBought { get; set; } = 0;

        // Stage 03 (SchemaVersion 4) Dispatcher Permits, Districts & Rival Factions
        public List<string> UnlockedPermits { get; set; } = new() { "permit_downtown" };
        public int[] DistrictFaresDelivered { get; set; } = new int[DistrictRules.DistrictCount];
        public int LifetimeInterceptorsWrecked { get; set; } = 0;

        // Stage 04 (SchemaVersion 5) 3-Resource Economy & Craftable Special Weapons
        public int NeonCells { get; set; } = 0;
        public int ContrabandTech { get; set; } = 0;
        public Dictionary<string, int> CraftedWeapons { get; set; } = new();
        public string EquippedStartingWeaponId { get; set; } = string.Empty;

        // Stage 05 (SchemaVersion 6) Achievements, Daily Contracts & Full-Fleet Cosmetics
        public List<string> UnlockedAchievements { get; set; } = new();
        public int DailyContractSeed { get; set; } = 0;
        public int[] DailyContractProgress { get; set; } = new int[3];
        public bool DailyContractRewardClaimed { get; set; } = false;
        public List<string> UnlockedCosmetics { get; set; } = new(CosmeticCatalog.StarterIds);
        public int CosmeticPityCounter { get; set; } = 0;
        public int CosmeticRollNonce { get; set; } = 0;
        public Dictionary<string, Dictionary<string, string>> EquippedCosmeticsByCab { get; set; } = new();
        public string EquippedBadgeId { get; set; } = "badge_rookie_meter";
        public int GoldenFaresDelivered { get; set; } = 0;
        public int AceRivalsWrecked { get; set; } = 0;

        // Stage 06 (SchemaVersion 7) Boss Shifts, Co-op Raids, Daily City & Endless Pace Splits
        public int BossShiftsCleared { get; set; } = 0;
        public int CoopRaidsCleared { get; set; } = 0;
        public Dictionary<string, int> DailyCityBestBySeed { get; set; } = new();
        public Dictionary<string, float[]> EndlessSplitsBySeed { get; set; } = new();
    }

    private static int[] NormalizeIntArray(int[] raw, int length)
    {
        var result = new int[length];
        if (raw == null)
            return result;

        int count = Math.Min(raw.Length, result.Length);
        for (int i = 0; i < count; i++)
            result[i] = Math.Max(0, raw[i]);

        return result;
    }

    private static List<string> NormalizePermits(List<string> raw)
    {
        var set = new HashSet<string>(StringComparer.Ordinal) { "permit_downtown" };
        var result = new List<string> { "permit_downtown" };
        if (raw != null)
        {
            foreach (string id in raw)
            {
                string trimmed = id?.Trim() ?? string.Empty;
                if (!string.IsNullOrEmpty(trimmed) && PermitCatalog.Find(trimmed) != null && set.Add(trimmed))
                    result.Add(trimmed);
            }
        }
        return result;
    }

    private static Dictionary<string, int> NormalizeCraftedWeapons(Dictionary<string, int> raw)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        if (raw == null)
            return result;
        foreach (var kv in raw)
        {
            if (WeaponCatalog.Find(kv.Key) != null && kv.Value >= 1)
                result[kv.Key.Trim()] = Math.Clamp(kv.Value, 1, 2);
        }
        return result;
    }

    public static RunRecordData Load()
    {
        if (!FileAccess.FileExists(ResolvedRecordsFilePath))
            return new RunRecordData();

        using var file = FileAccess.Open(ResolvedRecordsFilePath, FileAccess.ModeFlags.Read);
        if (file == null)
            return new RunRecordData();

        string json = file.GetAsText();
        try
        {
            RunRecordData data = JsonSerializer.Deserialize<RunRecordData>(json) ?? new RunRecordData();
            // Records written before endless tracking existed have no map for it.
            data.BestEndlessDistanceBySeed ??= new Dictionary<string, int>();
            if (data.SchemaVersion < ProgressionRules.CurrentSchemaVersion)
            {
                data.SchemaVersion = ProgressionRules.CurrentSchemaVersion;
                data.DispatchXp = Math.Max(0, data.DispatchXp);
                data.Scrap = Math.Max(0, data.Scrap);
                data.LifetimeRivalsWrecked = Math.Max(0, data.LifetimeRivalsWrecked);
                data.LifetimeEndlessTakedowns = Math.Max(0, data.LifetimeEndlessTakedowns);
                data.TotalSkillDraftsBought = Math.Max(0, data.TotalSkillDraftsBought);
                data.LifetimeInterceptorsWrecked = Math.Max(0, data.LifetimeInterceptorsWrecked);
                data.NeonCells = Math.Max(0, data.NeonCells);
                data.ContrabandTech = Math.Max(0, data.ContrabandTech);
            }
            data.CabMasteryXp = NormalizeIntArray(data.CabMasteryXp, CabPerkRules.VehicleCount);
            data.UnlockedPermits = NormalizePermits(data.UnlockedPermits);
            data.DistrictFaresDelivered = NormalizeIntArray(data.DistrictFaresDelivered, DistrictRules.DistrictCount);
            data.CraftedWeapons = NormalizeCraftedWeapons(data.CraftedWeapons);
            data.EquippedStartingWeaponId = data.EquippedStartingWeaponId != null && data.CraftedWeapons.ContainsKey(data.EquippedStartingWeaponId)
                ? data.EquippedStartingWeaponId
                : string.Empty;
            data.DispatchRank = ProgressionRules.ComputeRankFromTotalXp(data.DispatchXp);
            return data;
        }
        catch
        {
            return new RunRecordData();
        }
    }

    public static void Save(RunRecordData data)
    {
        data.SchemaVersion = ProgressionRules.CurrentSchemaVersion;
        data.CabMasteryXp = NormalizeIntArray(data.CabMasteryXp, CabPerkRules.VehicleCount);
        data.UnlockedPermits = NormalizePermits(data.UnlockedPermits);
        data.DistrictFaresDelivered = NormalizeIntArray(data.DistrictFaresDelivered, DistrictRules.DistrictCount);
        data.CraftedWeapons = NormalizeCraftedWeapons(data.CraftedWeapons);
        data.EquippedStartingWeaponId = data.EquippedStartingWeaponId != null && data.CraftedWeapons.ContainsKey(data.EquippedStartingWeaponId)
            ? data.EquippedStartingWeaponId
            : string.Empty;
        data.TotalSkillDraftsBought = Math.Max(0, data.TotalSkillDraftsBought);
        data.LifetimeInterceptorsWrecked = Math.Max(0, data.LifetimeInterceptorsWrecked);
        data.NeonCells = Math.Max(0, data.NeonCells);
        data.ContrabandTech = Math.Max(0, data.ContrabandTech);
        data.DispatchRank = ProgressionRules.ComputeRankFromTotalXp(data.DispatchXp);
        using var file = FileAccess.Open(ResolvedRecordsFilePath, FileAccess.ModeFlags.Write);
        if (file == null)
            return;

        string json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
        file.StoreString(json);
    }

    public static void AwardResources(int scrapDelta, int neonDelta, int techDelta)
    {
        if (scrapDelta <= 0 && neonDelta <= 0 && techDelta <= 0)
            return;
        RunRecordData current = Load();
        current.Scrap += Math.Max(0, scrapDelta);
        current.NeonCells += Math.Max(0, neonDelta);
        current.ContrabandTech += Math.Max(0, techDelta);
        Save(current);
    }

    public static int GetWeaponTier(RunRecordData data, string weaponId)
    {
        if (data?.CraftedWeapons == null || string.IsNullOrWhiteSpace(weaponId))
            return 0;
        return data.CraftedWeapons.TryGetValue(weaponId.Trim(), out int tier) ? Math.Clamp(tier, 0, 2) : 0;
    }

    public static bool TryCraftOrUpgradeWeapon(string weaponId)
    {
        WeaponCatalog.WeaponDef? found = WeaponCatalog.Find(weaponId);
        if (found == null)
            return false;
        RunRecordData current = Load();
        int tier = GetWeaponTier(current, found.Value.Id);
        if (!WeaponCatalog.CanCraftOrUpgrade(found.Value.Id, tier, current.Scrap, current.NeonCells, current.ContrabandTech))
            return false;

        if (tier <= 0)
        {
            current.Scrap -= found.Value.CraftScrap;
            current.NeonCells -= found.Value.CraftNeon;
            current.ContrabandTech -= found.Value.CraftTech;
            current.CraftedWeapons[found.Value.Id] = 1;
        }
        else
        {
            current.Scrap -= found.Value.UpgradeScrap;
            current.NeonCells -= found.Value.UpgradeNeon;
            current.ContrabandTech -= found.Value.UpgradeTech;
            current.CraftedWeapons[found.Value.Id] = 2;
        }
        Save(current);
        return true;
    }

    public static bool TryEquipStartingWeapon(string weaponId)
    {
        RunRecordData current = Load();
        if (string.IsNullOrWhiteSpace(weaponId))
        {
            current.EquippedStartingWeaponId = string.Empty;
            Save(current);
            return true;
        }
        if (GetWeaponTier(current, weaponId) < 1)
            return false;
        current.EquippedStartingWeaponId = weaponId.Trim();
        Save(current);
        return true;
    }

    public static bool HasCosmetic(RunRecordData data, string cosmeticId)
    {
        if (string.IsNullOrWhiteSpace(cosmeticId)) return false;
        if (Array.IndexOf(CosmeticCatalog.StarterIds, cosmeticId) >= 0) return true;
        return data?.UnlockedCosmetics != null && data.UnlockedCosmetics.Contains(cosmeticId);
    }

    public static bool TryUnlockAchievement(string achievementId, out AchievementCatalog.AchievementDef unlocked)
    {
        unlocked = default;
        var found = AchievementCatalog.Find(achievementId);
        if (found == null) return false;
        var current = Load();
        current.UnlockedAchievements ??= new List<string>();
        if (current.UnlockedAchievements.Contains(found.Value.Id)) return false;

        current.UnlockedAchievements.Add(found.Value.Id);
        current.DispatchXp += Math.Max(0, found.Value.XpReward);
        current.Scrap += Math.Max(0, found.Value.ScrapReward);
        current.NeonCells += Math.Max(0, found.Value.NeonReward);
        current.ContrabandTech += Math.Max(0, found.Value.TechReward);
        current.UnlockedCosmetics ??= new List<string>(CosmeticCatalog.StarterIds);
        if (!string.IsNullOrEmpty(found.Value.CosmeticRewardId) && !current.UnlockedCosmetics.Contains(found.Value.CosmeticRewardId))
            current.UnlockedCosmetics.Add(found.Value.CosmeticRewardId);
        Save(current);
        unlocked = found.Value;
        return true;
    }

    public static LootRollRules.DropOutcome ExecuteCosmeticDropRoll(int seed, bool guaranteeCosmetic = false)
    {
        var current = Load();
        current.UnlockedCosmetics ??= new List<string>(CosmeticCatalog.StarterIds);
        int nonce = ++current.CosmeticRollNonce;
        var outcome = LootRollRules.Roll(seed, nonce, current.CosmeticPityCounter, current.UnlockedCosmetics, guaranteeCosmetic);
        current.CosmeticPityCounter = outcome.NewPityCounter;
        if (outcome.Kind == "cosmetic" && !string.IsNullOrEmpty(outcome.CosmeticId) && !current.UnlockedCosmetics.Contains(outcome.CosmeticId))
            current.UnlockedCosmetics.Add(outcome.CosmeticId);
        current.Scrap += Math.Max(0, outcome.ScrapBonus);
        current.NeonCells += Math.Max(0, outcome.NeonBonus);
        current.DispatchXp += Math.Max(0, outcome.XpBonus);
        Save(current);
        return outcome;
    }

    public static bool TryEquipCosmetic(int vehicleOption, string cosmeticId)
    {
        var found = CosmeticCatalog.Find(cosmeticId);
        if (found == null) return false;
        var current = Load();
        if (!HasCosmetic(current, found.Value.Id)) return false;
        if (found.Value.Slot == CosmeticCatalog.CosmeticSlot.Badge)
        {
            current.EquippedBadgeId = found.Value.Id;
        }
        else
        {
            current.EquippedCosmeticsByCab ??= new Dictionary<string, Dictionary<string, string>>();
            string key = Math.Clamp(vehicleOption, 0, CabPerkRules.VehicleCount - 1).ToString(CultureInfo.InvariantCulture);
            if (!current.EquippedCosmeticsByCab.TryGetValue(key, out var slotMap))
            {
                slotMap = new Dictionary<string, string>(StringComparer.Ordinal);
                current.EquippedCosmeticsByCab[key] = slotMap;
            }
            slotMap[found.Value.Slot.ToString().ToLowerInvariant()] = found.Value.Id;
        }
        Save(current);
        return true;
    }

    public static bool HasPermit(RunRecordData data, string permitId)
    {
        if (string.IsNullOrWhiteSpace(permitId))
            return false;
        if (permitId == "permit_downtown")
            return true;
        return data?.UnlockedPermits != null && data.UnlockedPermits.Contains(permitId);
    }

    public static bool HasPermitForDistrict(RunRecordData data, int districtIndex)
    {
        if (districtIndex <= 0)
            return true;
        return HasPermit(data, PermitCatalog.ForDistrict(districtIndex).Id);
    }

    public static bool TryUnlockPermit(string permitId)
    {
        RunRecordData current = Load();
        if (!PermitCatalog.CanUnlock(permitId, current.DispatchRank, current.Scrap, current.UnlockedPermits))
            return false;

        PermitCatalog.PermitDef def = PermitCatalog.Find(permitId)!.Value;
        current.Scrap = Math.Max(0, current.Scrap - def.ScrapCost);
        current.UnlockedPermits.Add(def.Id);
        Save(current);
        return true;
    }

    public static void RecordDistrictProgress(int[] districtFaresDelta, int interceptorsWreckedDelta)
    {
        RunRecordData current = Load();
        if (districtFaresDelta != null)
        {
            int count = Math.Min(districtFaresDelta.Length, DistrictRules.DistrictCount);
            for (int i = 0; i < count; i++)
                current.DistrictFaresDelivered[i] += Math.Max(0, districtFaresDelta[i]);
        }
        current.LifetimeInterceptorsWrecked += Math.Max(0, interceptorsWreckedDelta);
        Save(current);
    }

    public static void AwardProgression(int earnedXp, int earnedScrap, int rivalsWrecked, int endlessTakedowns, out ProgressionRules.RunProgressionSummary summary)
        => AwardProgression(earnedXp, earnedScrap, rivalsWrecked, endlessTakedowns, -1, out summary);

    /// <summary>
    /// Awards Dispatch XP, Scrap, Cab Mastery XP (when a valid vehicleOption is supplied), and takedown tallies atomically.
    /// </summary>
    public static void AwardProgression(int earnedXp, int earnedScrap, int rivalsWrecked, int endlessTakedowns, int vehicleOption, out ProgressionRules.RunProgressionSummary summary)
    {
        RunRecordData current = Load();
        int oldRank = ProgressionRules.ComputeRankFromTotalXp(current.DispatchXp);
        int safeXp = Math.Max(0, earnedXp);
        int safeScrap = Math.Max(0, earnedScrap);

        current.DispatchXp += safeXp;
        current.Scrap += safeScrap;
        current.LifetimeRivalsWrecked += Math.Max(0, rivalsWrecked);
        current.LifetimeEndlessTakedowns += Math.Max(0, endlessTakedowns);
        if (vehicleOption >= 0 && vehicleOption < CabPerkRules.VehicleCount && safeXp > 0)
            current.CabMasteryXp[vehicleOption] += safeXp;

        int newRank = ProgressionRules.ComputeRankFromTotalXp(current.DispatchXp);
        current.DispatchRank = newRank;
        Save(current);

        summary = new ProgressionRules.RunProgressionSummary(safeXp, safeScrap, current.DispatchXp, oldRank, newRank);
    }

    public static void RecordSkillDraftPurchased(int count = 1)
    {
        if (count <= 0)
            return;

        RunRecordData current = Load();
        current.TotalSkillDraftsBought = Math.Max(0, current.TotalSkillDraftsBought) + count;
        Save(current);
    }

    /// <summary>
    /// Records an endless run against its seed and reports the previous best, so the
    /// results screen can say whether the attempt beat it.
    /// </summary>
    public static int RecordEndlessRun(int seed, int distanceMeters)
    {
        RunRecordData current = Load();
        string key = RoadKey(seed);

        current.BestEndlessDistanceBySeed.TryGetValue(key, out int previousBest);
        if (distanceMeters > previousBest)
            current.BestEndlessDistanceBySeed[key] = distanceMeters;

        if (distanceMeters > current.BestEndlessDistance)
            current.BestEndlessDistance = distanceMeters;

        Save(current);
        return previousBest;
    }

    // Plain numeric keys were estimated from a timer. Preserve them and all garage
    // unlocks, but compare new runs only against measured progress on the same road.
    private static string RoadKey(int seed) => "z:" + seed.ToString(CultureInfo.InvariantCulture);

    public static int GetEndlessBest(int seed)
    {
        RunRecordData current = Load();
        string key = RoadKey(seed);
        return current.BestEndlessDistanceBySeed.TryGetValue(key, out int best) ? best : 0;
    }

    public static bool CheckAndRecordRun(int shiftNumber, int totalCash, int singleFare, int faresCount, int styleTips, out List<string> newRecords)
    {
        newRecords = new List<string>();
        RunRecordData current = Load();
        bool isNewRecord = false;

        if (shiftNumber > current.BestShiftNumber)
        {
            current.BestShiftNumber = shiftNumber;
            newRecords.Add($"BEST SHIFT: SHIFT {shiftNumber}");
            isNewRecord = true;
        }

        if (totalCash > current.HighestTotalCash)
        {
            current.HighestTotalCash = totalCash;
            newRecords.Add($"HIGHEST CASH: ${totalCash:N0}");
            isNewRecord = true;
        }

        if (singleFare > current.HighestSingleFare)
        {
            current.HighestSingleFare = singleFare;
            newRecords.Add($"BEST SINGLE FARE: ${singleFare:N0}");
            isNewRecord = true;
        }

        current.TotalFaresDelivered += Math.Max(0, faresCount);
        current.TotalStyleTipsEarned += Math.Max(0, styleTips);

        Save(current);
        return isNewRecord;
    }
}
