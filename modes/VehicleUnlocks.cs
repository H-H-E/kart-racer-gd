using System;

/// <summary>
/// Progression rules for the garage. Cars unlock from records the player already earns, so
/// each car has one clear target and there is no second currency to balance or migrate.
/// Keep the table in sync with Kart's vehicle roster: a car added without a rule here
/// inherits the last entry.
/// </summary>
public static class VehicleUnlocks
{
    public readonly record struct Requirement(string Description, int RequiredCash, int RequiredEndlessDistance, int RequiredRank)
    {
        public bool MetBy(RunRecordManager.RunRecordData records)
        {
            if (RequiredCash == 0 && RequiredEndlessDistance == 0 && RequiredRank <= 1)
                return true;
            bool statMet = (RequiredCash > 0 && records.HighestTotalCash >= RequiredCash)
                || (RequiredEndlessDistance > 0 && records.BestEndlessDistance >= RequiredEndlessDistance);
            bool rankMet = RequiredRank > 1 && records.DispatchRank >= RequiredRank;
            return statMet || rankMet;
        }
    }

    // Indexed by the same order as Kart's vehicle roster (synced with CabPerkRules.UnlockRules).
    private static readonly Requirement[] Requirements =
    {
        FromRule(CabPerkRules.UnlockRules[0]),
        FromRule(CabPerkRules.UnlockRules[1]),
        FromRule(CabPerkRules.UnlockRules[2]),
        FromRule(CabPerkRules.UnlockRules[3]),
        FromRule(CabPerkRules.UnlockRules[4]),
        FromRule(CabPerkRules.UnlockRules[5]),
    };

    private static Requirement FromRule(CabPerkRules.VehicleUnlockRule rule)
        => new(rule.Description, rule.RequiredCash, rule.RequiredEndlessDistance, rule.RequiredRank);

    public static int Count => Requirements.Length;

    public static Requirement Get(int option) => Requirements[Math.Clamp(option, 0, Requirements.Length - 1)];

    public static bool IsUnlocked(int option, RunRecordManager.RunRecordData records)
        => CabPerkRules.CheckVehicleUnlock(option, records.HighestTotalCash, records.BestEndlessDistance, records.DispatchRank);

    /// <summary>
    /// Index of the next car still locked, or -1 once every car is available. Used to tell
    /// the player what the garage is waiting for.
    /// </summary>
    public static int NextLocked(RunRecordManager.RunRecordData records)
    {
        for (int option = 0; option < Requirements.Length; option++)
        {
            if (!IsUnlocked(option, records))
                return option;
        }

        return -1;
    }
}
