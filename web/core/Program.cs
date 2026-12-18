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
