using Godot;
using System;

/// <summary>Local cab instrument. All timing below is in audio samples, independent of render FPS.</summary>
internal sealed class MeterMotor
{
    public const int Rate = 24000;
    private const float Step = 1f / Rate;
    private const float F1 = 43.65353f;
    private const float Ab1 = 51.91309f;
    private static readonly int[] Scale = { 0, 3, 5, 7, 10, 12, 15, 17, 19, 22, 24 };
    private static readonly int[] BoostNotes = { 0, 3, 7, 10, 12 };
    private static readonly int[] ReleaseNotes = { 7, 12 };

    internal readonly record struct Input(float Speed, float Gas, float Drift, float Charge,
        float Steering, bool Boost, bool RushHour);

    private int _gear, _driftStep;
    private float _hz = F1, _phase, _flutter, _gas, _speed, _slide, _pan, _boost, _fade;
    private float _shift, _vent, _kick, _wind, _rumble, _intake, _cruise;
    private bool _boosting;
    private uint _random = 314159;
    private int _nitrousSamples;

    // Short FM meter strikes, with a single stereo echo line shared by the exhaust and tires.
    private readonly Vector2[] _echo = new Vector2[Rate / 3];
    private int _cursor, _noteIndex, _untilNote;
    private int[] _phrase;
    private float _bellPhase, _bellHz, _strike, _ring;

    public float Frequency => _hz;

    public void FireNitrous() => _nitrousSamples = Rate * 4 / 5;

    public void ReleaseDrift()
    {
        _kick = 1f;
        if (!_boosting)
            PlayPhrase(ReleaseNotes);
    }

    private void PlayPhrase(int[] phrase)
    {
        _phrase = phrase;
        _noteIndex = _untilNote = 0;
    }

    private static float Ratio(float semitones) => MathF.Pow(2f, semitones / 12f);

    private float TargetPitch(float speed, float gas, float drift, bool boosting)
    {
        // Use separate up/down thresholds so hovering around a shift never chatters.
        int previous = _gear;
        if (speed > 0.71f) _gear = 2;
        else if (speed < 0.30f) _gear = 0;
        else if ((_gear == 0 && speed > 0.36f) || (_gear == 2 && speed < 0.65f)) _gear = 1;
        if (_gear > previous && gas > 0.2f)
            _shift = 1f;

        float note = _gear switch
        {
            0 => 12f * speed / 0.36f,
            1 => 7f + 8f * (speed - 0.36f) / 0.35f,
            // Rolling drag keeps the cab a little below its nominal top speed.
            _ => 10f + 9f * MathF.Min(1f, (speed - 0.71f) / 0.22f)
        };
        note += 3f * gas * MathF.Max(0f, 1f - speed * 3f) - 3f * (1f - gas) * speed;
        note = Math.Clamp(note + 2f * drift + (boosting ? 5f : 0f), 0f, 24f);
        // Flatten the curve around pentatonic notes, keeping a continuous bend between them.
        for (int i = 1; i < Scale.Length; i++)
        {
            if (note > Scale[i]) continue;
            float width = Scale[i] - Scale[i - 1];
            float t = (note - Scale[i - 1]) / width;
            return Scale[i - 1] + width * t * t * (3f - 2f * t);
        }
        return note;
    }

    public void Render(Span<Vector2> frames, Input input)
    {
        float root = input.RushHour ? Ab1 : F1;
        int sixteenth = (int)MathF.Round(Rate * 15f / (input.RushHour ? 153f : 150f));
        bool boosting = input.Boost || _nitrousSamples > 0;
        _nitrousSamples = Math.Max(0, _nitrousSamples - frames.Length);
        if (boosting && !_boosting)
            PlayPhrase(BoostNotes);
        if ((!boosting && _boosting) || (_gas > 0.7f && input.Gas < 0.15f && input.Speed > 0.25f))
            _vent = 1f;
        _boosting = boosting;
        float target = root * Ratio(TargetPitch(input.Speed, input.Gas, input.Drift, boosting));
        bool cruising = input.Speed > 0.87f && input.Drift < 0.1f && !boosting;
        int driftStep = input.Charge switch { >= 0.85f => 3, >= 0.52f => 2, >= 0.23f => 1, _ => 0 };
        if (driftStep > _driftStep && input.Drift > 0.2f && !boosting && _phrase == null)
        {
            _bellHz = root * 8f * Ratio(BoostNotes[driftStep - 1]);
            _strike = 0.66f;
        }
        _driftStep = driftStep;

        for (int i = 0; i < frames.Length; i++)
        {
            _fade = MathF.Min(1f, _fade + Step * 20f);
            _gas += (input.Gas - _gas) * (Step * 34f);
            _speed += (input.Speed - _speed) * (Step * 14f);
            _slide += (input.Drift - _slide) * (Step * 15f);
            _pan += (input.Steering - _pan) * (Step * 12f);
            _boost += ((boosting ? 1f : 0f) - _boost) * (Step * 12f);
            _cruise += ((cruising ? 1f : 0f) - _cruise) * Step * (cruising ? 1.8f : 12f);
            _hz += (target - _hz) * Step * (_shift > 0.3f ? 30f : 15f);
            _shift *= 1f - 19f * Step;
            _vent *= 1f - 8f * Step;
            _kick *= 1f - 6f * Step;

            // Slightly uneven firing, a half-speed cam, and a throat that opens under load.
            _random = unchecked(_random * 1664525u + 1013904223u);
            float noise = (_random >> 8) / 8388608f - 1f;
            _rumble += 0.012f * (noise - _rumble);
            _wind += 0.085f * (noise - _wind);
            _intake += 0.42f * (noise - _intake);
            _flutter += MathF.Tau * Step * 1.83f;
            if (_flutter >= MathF.Tau) _flutter -= MathF.Tau;
            _phase += MathF.Tau * Step * _hz * (1f + 0.0035f * MathF.Sin(_flutter) + 0.085f * _rumble);
            if (_phase >= 2f * MathF.Tau) _phase -= 2f * MathF.Tau;
            float cam = MathF.Sin(_phase * 0.5f);
            float load = _gas * (1f - 0.36f * _speed - 0.31f * _cruise) + _kick * 0.35f + _boost * 0.4f;
            float ignition = _phase + 0.18f * cam + (0.12f + load * 0.42f) * MathF.Sin(_phase * 2f);
            float piston = MathF.Sin(ignition);
            float growl = 0.72f * piston + 0.45f * MathF.Sin(2f * ignition + 0.5f)
                + (0.18f + load * 0.3f) * MathF.Sin(3f * ignition) + 0.24f * cam;
            float motor = growl * (0.052f + 0.085f * load + 0.026f * _speed) * (1f - 0.82f * _shift)
                * (1f - 0.25f * _cruise - 0.13f * _boost);
            motor += (0.06f + 0.12f * load) * _wind * (1f + piston * 0.75f);
            motor += _shift * (0.12f * cam + 0.13f * _wind);
            float air = (_intake - _wind) * (0.012f * _speed + 0.085f * _vent + 0.068f * _boost);

            // The tires sing a fifth above the octave. Charge opens the upper octave.
            float ribbon = _slide * (0.057f * MathF.Sin(3f * _phase + _wind)
                + 0.039f * input.Charge * MathF.Sin(4f * _phase + 0.35f * cam));
            float bell = MeterStrike(root, sixteenth);
            float halo = ribbon + bell + _boost * 0.026f * MathF.Sin(2f * _phase + cam);
            int tap = (_cursor + _echo.Length - sixteenth * 3) % _echo.Length;
            Vector2 tail = _echo[tap];
            float side = ribbon * _pan * 0.65f + 0.32f * bell + air * 0.22f;
            Vector2 wet = new Vector2(halo - side, halo + side) + tail * 0.36f;
            _echo[_cursor] = new Vector2(wet.Y, wet.X);
            _cursor = (_cursor + 1) % _echo.Length;
            float dry = motor + air;
            frames[i] = new Vector2(Soften(dry + wet.X), Soften(dry + wet.Y)) * _fade;
        }
    }

    private float MeterStrike(float root, int sixteenth)
    {
        if (_phrase != null && _untilNote-- <= 0)
        {
            _bellHz = root * 8f * Ratio(_phrase[_noteIndex++]);
            _strike = 1f;
            _untilNote = sixteenth - 1;
            if (_noteIndex == _phrase.Length)
                _phrase = null;
        }
        _strike *= 1f - 13f * Step;
        _ring += (_strike - _ring) * (Step * 430f);
        _bellPhase += _bellHz * MathF.Tau * Step;
        if (_bellPhase >= MathF.Tau) _bellPhase -= MathF.Tau;
        return 0.115f * _ring * MathF.Sin(_bellPhase + 1.65f * _ring * MathF.Sin(3f * _bellPhase));
    }

    private static float Soften(float x) => x / (1f + 1.7f * x * x);
}
