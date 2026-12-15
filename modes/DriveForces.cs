using System;

// Per-axis forces shared by the native rigid body and browser integrator.
// Units are metres, seconds and radians. Mass is applied by the host.
public static class DriveForces
{
    public static float Longitudinal(float speed, float gas, float limit, float acceleration, float approach, bool braking)
    {
        float factor = braking ? 1f : Math.Clamp((limit - speed * MathF.Sign(gas)) / MathF.Max(.01f, approach), 0f, 1f);
        return gas * acceleration * factor;
    }

    public static float Lateral(float slip, float grip, float max, float scale)
        => Math.Clamp(-slip * grip * scale, -max * scale, max * scale);

    public static float Yaw(float input, float speed, float minSpeed, float topSpeed, float retention,
        float steering, float drift, float driftBoost, bool reversing)
    {
        float authority = Math.Clamp(speed / minSpeed, 0f, 1f);
        float fade = 1f + (retention - 1f) * Math.Clamp(speed / topSpeed, 0f, 1f);
        return -input * (reversing ? -1f : 1f) * steering * authority * fade * (1f + (driftBoost - 1f) * drift);
    }
}
