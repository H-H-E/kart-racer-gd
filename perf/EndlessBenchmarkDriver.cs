using Godot;
using System;

// Only instantiated by the command-line benchmark. Drive through the same
// input path as the player, including steering response, tire grip and impacts.
internal sealed class EndlessBenchmarkDriver
{
    private static readonly StringName Left = "move_left", Right = "move_right";
    private int _ticks;
    private int _lane = 2;

    public void Tick(Kart kart)
    {
        var settings = EndlessRoadMode.Instance.Settings;
        Vector3 position = kart.GlobalPosition;
        if (_ticks++ % 6 == 0)
            Plan(position, settings);
        float target = (_lane - (settings.LaneCount - 1) * 0.5f) * settings.LaneWidth;
        float desired = Mathf.Clamp((target - position.X) * 0.105f - kart.LinearVelocity.X * 0.017f, -0.31f, 0.31f);
        float correction = Mathf.AngleDifference(kart.Rotation.Y, desired) - 0.05f * kart.AngularVelocity.Y;
        float turn = Mathf.Clamp(correction * 3f, -1, 1);
        if (turn > 0.012f) Input.ActionPress(Left, Mathf.Max(0.16f, turn));
        else Input.ActionRelease(Left);
        if (turn < -0.012f) Input.ActionPress(Right, Mathf.Max(0.16f, -turn));
        else Input.ActionRelease(Right);
    }

    private void Plan(Vector3 position, EndlessRoadSettings settings)
    {
        int count = settings.LaneCount;
        Span<float> clearance = stackalloc float[count];
        clearance.Fill(60f);
        var chunks = EndlessRoadStreamer.Instance.ActiveChunks;
        for (int i = 0; i < chunks.Count; i++)
        {
            var chunk = chunks[i];
            if (chunk.EntryPoint.Z > position.Z + 60f) break;
            // Moving cars can travel past the end of their original chunk.
            for (int j = 0, n = chunk.GetChildCount(); j < n; j++)
            {
                if (chunk.GetChild(j) is not EndlessRoadTraffic traffic) continue;
                float gap = traffic.GlobalPosition.Z - position.Z;
                if (gap > -5 && gap < clearance[traffic.Lane]) clearance[traffic.Lane] = gap;
            }
        }
        if (clearance[_lane] > 34) return;
        float best = float.NegativeInfinity;
        int choice = _lane;
        for (int lane = 0; lane < count; lane++)
        {
            float score = clearance[lane] - 9 * Math.Abs(lane - _lane);
            if (score <= best) continue;
            best = score;
            choice = lane;
        }
        _lane = choice;
    }

    public void Clear()
    {
        Input.ActionRelease(Left);
        Input.ActionRelease(Right);
    }
}
