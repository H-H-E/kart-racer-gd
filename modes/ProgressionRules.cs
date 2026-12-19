using System;

/// <summary>
/// Pure-C# progression, bounty, EMP shunt, and Dispatch Rank formulas shared
/// between Godot and the browser WebAssembly runtime. Zero Godot dependency.
/// </summary>
public static class ProgressionRules
{
    public const int CurrentSchemaVersion = 7;
    public const int BountyCashReward = 125;
    public const int BountyScrapReward = 25;
    public const int BountyXpReward = 60;
    public const float BountyNitrousBoost = 0.35f;
    public const int ThrillBrawlTipPerEvent = 40;
    public const int ThrillBrawlMaxEvents = 5;
    public const int EmpShuntDamage = 25;
    public const float EmpShuntRadius = 8.5f;
    public const float EmpShuntImpulse = 18.0f;
    public const float EmpShuntStunSeconds = 1.5f;
    public const float RescuedFareMultiplier = 1.25f;

    public readonly record struct RunProgressionSummary(int EarnedXp, int EarnedScrap, int NewTotalXp, int OldRank, int NewRank)
    {
        public bool RankedUp => NewRank > OldRank;
    }

    public static int XpForNextRank(int currentRank)
    {
        int r = Math.Max(1, currentRank);
        int delta = r - 1;
        return 250 + delta * 150 + delta * delta * 25;
    }

    public static int ComputeRankFromTotalXp(int totalXp)
    {
        int remaining = Math.Max(0, totalXp);
        int rank = 1;
        while (true)
        {
            int needed = XpForNextRank(rank);
            if (remaining < needed) return rank;
            remaining -= needed;
            rank++;
        }
    }

    public static int XpIntoCurrentRank(int totalXp, out int xpForNext)
    {
        int remaining = Math.Max(0, totalXp);
        int rank = 1;
        while (true)
        {
            int needed = XpForNextRank(rank);
            if (remaining < needed)
            {
                xpForNext = needed;
                return remaining;
            }
            remaining -= needed;
            rank++;
        }
    }

    public static int ComputeCityRunXp(
        int nearFares,
        int modFares,
        int farFares,
        int cleanVipCount,
        int clearedShiftsStart,
        int clearedShiftsEnd,
        int bountiesCollected,
        int cratesBroken)
    {
        int xp = Math.Max(0, nearFares) * 40
            + Math.Max(0, modFares) * 75
            + Math.Max(0, farFares) * 120;
        xp += Math.Max(0, cleanVipCount) * 30;
        for (int s = Math.Max(1, clearedShiftsStart); s <= clearedShiftsEnd; s++)
            xp += 150 * s;
        xp += Math.Max(0, bountiesCollected) * BountyXpReward;
        xp += Math.Max(0, cratesBroken) * 10;
        return xp;
    }

    public static int ComputeCityRunScrap(
        int clearedShiftsStart,
        int clearedShiftsEnd,
        int bountiesCollected,
        int cratesBroken)
    {
        int scrap = 0;
        for (int s = Math.Max(1, clearedShiftsStart); s <= clearedShiftsEnd; s++)
            scrap += 30 * s;
        scrap += Math.Max(0, bountiesCollected) * BountyScrapReward;
        scrap += Math.Max(0, cratesBroken) * 10;
        return scrap;
    }

    public static int ComputeEndlessRunXp(int distanceMeters, int takedowns, int nearMisses)
    {
        int distXp = Math.Max(0, distanceMeters) / 15;
        int tdXp = Math.Max(0, takedowns) * 45;
        int nmXp = Math.Min(80, Math.Max(0, nearMisses)) * 8;
        return distXp + tdXp + nmXp;
    }

    public static int ComputeEndlessRunScrap(int distanceMeters, int takedowns)
    {
        return Math.Max(0, distanceMeters) / 40 + Math.Max(0, takedowns) * 15;
    }
}
