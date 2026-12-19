using System;

/// <summary>
/// Pure-C# Boss Shift event definitions and Co-op Raid wave quotas shared between Godot and WASM.
/// Zero Godot dependency.
/// </summary>
public static class RaidRules
{
    public enum BossEventKind { SyndicateConvoy = 0, BlackoutSurge = 1, TurfWar = 2 }

    public readonly record struct BossEventDef(
        BossEventKind Kind,
        string Id,
        string Name,
        string BannerText,
        float QuotaMultiplier,
        float RewardMultiplier,
        int BossHp);

    public static readonly BossEventDef[] BossEvents =
    {
        new(BossEventKind.SyndicateConvoy, "syndicate_convoy", "SYNDICATE CONVOY", "BOSS LIMO ON RINGWAY — WRECK FOR +$1,000!", 1.00f, 1.50f, 350),
        new(BossEventKind.BlackoutSurge, "blackout_surge", "BLACKOUT RUSH HOUR", "LIGHTS OUT • VIPS ONLY • 2X XP & RESOURCES", 1.35f, 2.00f, 0),
        new(BossEventKind.TurfWar, "turf_war", "SYNDICATE TURF WAR", "HEAVY WEAPONS • 2X BOUNTIES • ARMED RIVALS", 1.15f, 1.75f, 0)
    };

    public const int RaidWaveCount = 3;
    public const double RaidWaveSeconds = 120.0;
    public const double RaidPitSeconds = 20.0;
    public const float EscortRadiusMeters = 15.0f;

    public static bool IsBossShift(int shiftNumber) => shiftNumber >= 4 && shiftNumber % 2 == 0;

    public static BossEventKind SelectBossEvent(int runSeed, int shiftNumber)
        => (BossEventKind)(Math.Abs(runSeed + shiftNumber * 13) % 3);

    public static BossEventDef GetEvent(BossEventKind kind)
        => BossEvents[Math.Clamp((int)kind, 0, BossEvents.Length - 1)];

    public static int RaidQuotaForWave(int wave, int playerCount)
    {
        int players = Math.Clamp(playerCount, 1, 4);
        int basePerPlayer = wave switch { 1 => 1800, 2 => 2600, _ => 3500 };
        return basePerPlayer * players;
    }
}
