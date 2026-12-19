using System;

/// <summary>
/// Pure-C# City District spatial classifier, Highway Biome Sector selector,
/// and City Heat constants shared between Godot and WASM. Zero Godot dependency.
/// </summary>
public static class DistrictRules
{
    public enum DistrictId
    {
        Downtown = 0,
        Harbor = 1,
        Docks = 2,
        Ringway = 3
    }

    public const int DistrictCount = 4;
    public const int SectorCount = 4;
    public const int DocksExpressBonusScrap = 35;
    public const float HeatWeaponGain = 25.0f;
    public const float HeatCrashGain = 15.0f;
    public const float HeatWreckGain = 40.0f;
    public const float HeatDecayPerSec = 4.0f;
    public const float InterceptorCooldownSeconds = 20.0f;
    public const int InterceptorCashBounty = 250;
    public const int InterceptorXpBounty = 150;

    public static readonly string[] DistrictNames =
    {
        "DOWNTOWN CORE",
        "NEON HARBOR",
        "INDUSTRIAL DOCKS",
        "LOCKDOWN RINGWAY"
    };

    public static readonly string[] HighwaySectorNames =
    {
        "DOWNTOWN EXPRESSWAY",
        "WATERFRONT CAUSEWAY",
        "INDUSTRIAL VIADUCT",
        "LOCKDOWN TUNNEL"
    };

    public static DistrictId Classify(float x, float z, float maxHalfX, float maxHalfZ)
    {
        float hx = Math.Max(40.0f, maxHalfX);
        float hz = Math.Max(40.0f, maxHalfZ);
        if (Math.Abs(x) >= 0.78f * hx || Math.Abs(z) >= 0.78f * hz)
            return DistrictId.Ringway;
        if (x < -0.15f * hx)
            return DistrictId.Harbor;
        if (x > 0.15f * hx && z > 0.0f)
            return DistrictId.Docks;
        return DistrictId.Downtown;
    }

    public static string GetDistrictName(int districtIndex)
        => DistrictNames[Math.Clamp(districtIndex, 0, DistrictNames.Length - 1)];

    public static int SelectHighwaySector(float distanceMeters)
        => ((int)Math.Max(0.0f, distanceMeters) / 1000) % SectorCount;

    public static string GetSectorName(int sector)
        => HighwaySectorNames[Math.Clamp(sector, 0, HighwaySectorNames.Length - 1)];

    public static float DistrictFareMultiplier(int districtIndex, bool hasPermit)
    {
        if (!hasPermit && districtIndex > 0)
            return 1.0f;
        return PermitCatalog.ForDistrict(districtIndex).FareMultiplier;
    }

    public static float DistrictTipMultiplier(int districtIndex, bool hasPermit)
        => hasPermit && districtIndex == (int)DistrictId.Harbor ? 1.20f : 1.0f;

    public static float SectorScoreMultiplier(int sector)
        => sector == 3 ? 2.0f : 1.0f;

    public static float SectorTakedownScrapMultiplier(int sector)
        => sector == 2 ? 1.25f : 1.0f;

    public static float SectorDriftBoostMultiplier(int sector)
        => sector == 1 ? 1.15f : 1.0f;
}
