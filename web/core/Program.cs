using System.Runtime.InteropServices.JavaScript;

[System.Runtime.Versioning.SupportedOSPlatform("browser")]
public partial class Program
{
    public static void Main() { }

    [JSExport]
    public static int Fare(int distance, int passengers, int tip, float panic, bool vip, bool thrill)
        => FareRules.Calculate(distance, passengers, tip, panic, vip, thrill).Total;

    [JSExport]
    public static int FareV2(int distance, int passengers, int tip, float panic, bool vip, bool thrill, int brawlEvents, float rescuedMult)
        => FareRules.Calculate(distance, passengers, tip, panic, vip, thrill, brawlEvents, rescuedMult).Total;

    [JSExport]
    public static int FareV3(
        int distance,
        int passengers,
        int tip,
        float panic,
        bool vip,
        bool thrill,
        int brawlEvents,
        float rescuedMult,
        float fareBaseMult,
        float thrillTipMult,
        float vipCleanMult,
        float battleScarredRate)
        => FareRules.CalculateWithModifiers(
            distance, passengers, tip, panic, vip, thrill, brawlEvents, rescuedMult,
            fareBaseMult, thrillTipMult, vipCleanMult, battleScarredRate).Total;

    [JSExport]
    public static string RollPitSkillsJson(int runSeed, int shiftNumber, int rerollCount, int playerRank, string ownedCsv)
        => SkillCatalog.RollDraftJson(runSeed, shiftNumber, rerollCount, playerRank, ownedCsv);

    [JSExport]
    public static int ComputeCabMasteryLevel(int xp) => CabPerkRules.ComputeMasteryLevel(xp);

    [JSExport]
    public static int CabMasteryXpForLevel(int level) => CabPerkRules.MasteryXpForLevel(level);

    [JSExport]
    public static int RepairCostWithPerks(int baseFee, int perHp, int maxCost, int currentHp, int vehicleIndex, bool hasExpressPass)
        => CabPerkRules.ComputeRepairCost(baseFee, perHp, maxCost, currentHp, vehicleIndex, hasExpressPass);

    [JSExport]
    public static bool CheckVehicleUnlock(int option, int highestCash, int bestEndlessDistance, int dispatchRank)
        => CabPerkRules.CheckVehicleUnlock(option, highestCash, bestEndlessDistance, dispatchRank);

    [JSExport]
    public static float SurgeMultiplier(int streak) => SkillCatalog.SurgeMultiplier(streak);

    [JSExport]
    public static int ClassifyDistrict(float x, float z, float maxHalfX, float maxHalfZ)
        => (int)DistrictRules.Classify(x, z, maxHalfX, maxHalfZ);

    [JSExport]
    public static int SelectHighwaySector(float distanceMeters)
        => DistrictRules.SelectHighwaySector(distanceMeters);

    [JSExport]
    public static float DistrictBonusRate(int districtIndex, bool hasPermit)
        => DistrictRules.DistrictFareMultiplier(districtIndex, hasPermit);

    [JSExport]
    public static int PickRivalArchetype(int shift, int districtIndex, float roll)
        => (int)RivalArchetypeRules.PickForShiftAndDistrict(shift, districtIndex, roll);

    [JSExport]
    public static bool CanCraftWeapon(string id, int currentTier, int scrap, int neon, int tech)
        => WeaponCatalog.CanCraftOrUpgrade(id, currentTier, scrap, neon, tech);

    [JSExport]
    public static string WeaponStatsJson(string id, int tier)
        => WeaponCatalog.WeaponStatsJson(id, tier);

    [JSExport]
    public static string RollCosmeticDropJson(int seed, int nonce, int pity, string ownedCsv, bool guaranteeCosmetic)
        => LootRollRules.RollJson(seed, nonce, pity, ownedCsv, guaranteeCosmetic);

    [JSExport]
    public static string DailyContractsJson(int dailySeed)
        => AchievementCatalog.DailyContractsJson(dailySeed);

    [JSExport]
    public static bool IsBossShift(int shift)
        => RaidRules.IsBossShift(shift);

    [JSExport]
    public static int SelectBossEvent(int runSeed, int shift)
        => (int)RaidRules.SelectBossEvent(runSeed, shift);

    [JSExport]
    public static string DailyMutatorsJson(int dailySeed)
        => MutatorRules.DailyMutatorsJson(dailySeed);

    [JSExport]
    public static int RaidQuotaForWave(int wave, int playerCount)
        => RaidRules.RaidQuotaForWave(wave, playerCount);

    [JSExport]
    public static int XpForRank(int rank) => ProgressionRules.XpForNextRank(rank);

    [JSExport]
    public static int RankFromXp(int totalXp) => ProgressionRules.ComputeRankFromTotalXp(totalXp);

    [JSExport]
    public static int XpIntoRank(int totalXp) => ProgressionRules.XpIntoCurrentRank(totalXp, out _);

    [JSExport]
    public static int ComputeEndlessXp(int distanceMeters, int takedowns, int nearMisses)
        => ProgressionRules.ComputeEndlessRunXp(distanceMeters, takedowns, nearMisses);

    [JSExport]
    public static int ComputeEndlessScrap(int distanceMeters, int takedowns)
        => ProgressionRules.ComputeEndlessRunScrap(distanceMeters, takedowns);

    [JSExport]
    public static int ComputeCityXp(int nearFares, int modFares, int farFares, int cleanVipCount, int clearedShiftsStart, int clearedShiftsEnd, int bountiesCollected, int cratesBroken)
        => ProgressionRules.ComputeCityRunXp(nearFares, modFares, farFares, cleanVipCount, clearedShiftsStart, clearedShiftsEnd, bountiesCollected, cratesBroken);

    [JSExport]
    public static int ComputeCityScrap(int clearedShiftsStart, int clearedShiftsEnd, int bountiesCollected, int cratesBroken)
        => ProgressionRules.ComputeCityRunScrap(clearedShiftsStart, clearedShiftsEnd, bountiesCollected, cratesBroken);

    [JSExport]
    public static float Drive(float speed, float gas, float limit, float acceleration, float approach, bool braking)
        => DriveForces.Longitudinal(speed, gas, limit, acceleration, approach, braking);

    [JSExport]
    public static float Grip(float slip, float grip, float max, float scale)
        => DriveForces.Lateral(slip, grip, max, scale);

    [JSExport]
    public static float Yaw(float input, float speed, float min, float top, float retention,
        float steering, float drift, float boost, bool backwards)
        => DriveForces.Yaw(input, speed, min, top, retention, steering, drift, boost, backwards);
}
