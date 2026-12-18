using System;

public static class FareRules
{
    public readonly record struct Payout(int Base, int Clean, int Tip, int Penalty, int Total);

    public static Payout Calculate(int distance, int passengers, int tip, float panic, bool vip, bool thrill)
        => Calculate(distance, passengers, tip, panic, vip, thrill, 0, 1.0f);

    public static Payout Calculate(int distance, int passengers, int tip, float panic, bool vip, bool thrill, int brawlEvents, float rescuedMultiplier = 1.0f)
    {
        float mult = MathF.Max(1.0f, rescuedMultiplier);
        int gross = (int)MathF.Round((distance switch { 1 => 150, 2 => 300, _ => 50 }) * passengers * mult);
        int clean = panic < 25f ? (int)MathF.Round(gross * .1f) : 0;
        int deduction = (int)MathF.Round(gross * .4f * (panic / 100f));
        if (vip) gross = (int)MathF.Round(gross * 1.5f);
        else if (thrill) tip *= 2;
        int brawlTip = thrill ? Math.Clamp(brawlEvents, 0, ProgressionRules.ThrillBrawlMaxEvents) * ProgressionRules.ThrillBrawlTipPerEvent : 0;
        int totalTip = tip + brawlTip;
        return new(gross, clean, totalTip, deduction, Math.Max(10, gross + clean + totalTip - deduction));
    }
}
