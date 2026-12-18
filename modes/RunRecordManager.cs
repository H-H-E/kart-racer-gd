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
            }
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
        data.DispatchRank = ProgressionRules.ComputeRankFromTotalXp(data.DispatchXp);
        using var file = FileAccess.Open(ResolvedRecordsFilePath, FileAccess.ModeFlags.Write);
        if (file == null)
            return;

        string json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
        file.StoreString(json);
    }

    /// <summary>
    /// Awards Dispatch XP, Scrap, and takedown tallies atomically and returns the rank transition summary.
    /// </summary>
    public static void AwardProgression(int earnedXp, int earnedScrap, int rivalsWrecked, int endlessTakedowns, out ProgressionRules.RunProgressionSummary summary)
    {
        RunRecordData current = Load();
        int oldRank = ProgressionRules.ComputeRankFromTotalXp(current.DispatchXp);
        int safeXp = Math.Max(0, earnedXp);
        int safeScrap = Math.Max(0, earnedScrap);

        current.DispatchXp += safeXp;
        current.Scrap += safeScrap;
        current.LifetimeRivalsWrecked += Math.Max(0, rivalsWrecked);
        current.LifetimeEndlessTakedowns += Math.Max(0, endlessTakedowns);

        int newRank = ProgressionRules.ComputeRankFromTotalXp(current.DispatchXp);
        current.DispatchRank = newRank;
        Save(current);

        summary = new ProgressionRules.RunProgressionSummary(safeXp, safeScrap, current.DispatchXp, oldRank, newRank);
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
