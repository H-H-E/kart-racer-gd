using System;

public static class FareRules
{
    public readonly record struct Payout(int Base, int Clean, int Tip, int Penalty, int Total);

    public static Payout Calculate(int distance, int passengers, int tip, float panic, bool vip, bool thrill)
        => Calculate(distance, passengers, tip, panic, vip, thrill, 0, 1.0f);

    public static Payout Calculate(int distance, int passengers, int tip, float panic, bool vip, bool thrill, int brawlEvents, float rescuedMultiplier = 1.0f)
        => CalculateWithModifiers(distance, passengers, tip, panic, vip, thrill, brawlEvents, rescuedMultiplier, 1.0f, 2.0f, 1.0f, 0.0f);

    public static Payout CalculateWithModifiers(
        int distance,
        int passengers,
        int tip,
        float panic,
        bool vip,
        bool thrill,
        int brawlEvents,
        float rescuedMultiplier,
        float fareBaseMultiplier,
        float thrillTipMultiplier,
        float vipCleanBonusMultiplier,
        float battleScarredTipRate)
    {
        float rescuedMult = MathF.Max(1.0f, rescuedMultiplier);
        float baseMult = MathF.Max(0.1f, fareBaseMultiplier);
        int gross = (int)MathF.Round((distance switch { 1 => 150, 2 => 300, _ => 50 }) * passengers * rescuedMult * baseMult);
        int clean = panic < 25f
            ? (int)MathF.Round(gross * 0.1f * (vip ? MathF.Max(1.0f, vipCleanBonusMultiplier) : 1.0f))
            : 0;
        int deduction = (int)MathF.Round(gross * 0.4f * (panic / 100f));
        if (vip) gross = (int)MathF.Round(gross * 1.5f);
        int brawlTip = thrill ? Math.Clamp(brawlEvents, 0, ProgressionRules.ThrillBrawlMaxEvents) * ProgressionRules.ThrillBrawlTipPerEvent : 0;
        int scaledStyleTip = thrill ? (int)MathF.Round(tip * MathF.Max(1.0f, thrillTipMultiplier)) : tip;
        int scarTip = battleScarredTipRate > 0.0f ? (int)MathF.Round(gross * MathF.Max(0.0f, battleScarredTipRate)) : 0;
        int totalTip = scaledStyleTip + brawlTip + scarTip;
        return new(gross, clean, totalTip, deduction, Math.Max(10, gross + clean + totalTip - deduction));
    }
}
