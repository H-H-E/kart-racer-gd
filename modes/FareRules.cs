using System;

public static class FareRules
{
    public readonly record struct Payout(int Base, int Clean, int Tip, int Penalty, int Total);

    public static Payout Calculate(int distance, int passengers, int tip, float panic, bool vip, bool thrill)
    {
        int gross = (distance switch { 1 => 150, 2 => 300, _ => 50 }) * passengers;
        int clean = panic < 25f ? (int)MathF.Round(gross * .1f) : 0;
        int deduction = (int)MathF.Round(gross * .4f * (panic / 100f));
        if (vip) gross = (int)MathF.Round(gross * 1.5f);
        else if (thrill) tip *= 2;
        return new(gross, clean, tip, deduction, Math.Max(10, gross + clean + tip - deduction));
    }
}
