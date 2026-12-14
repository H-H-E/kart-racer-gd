using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Spawns and maintains the rival pack behind the player. Both the count and the skill
/// of the pack escalate with distance travelled.
/// </summary>
public partial class EndlessRoadRivalDirector : Node
{
    private const float SkillRampDistance = 900.0f;
    private const float FirstRivalDistanceFactor = 20.0f;

    public static EndlessRoadRivalDirector Instance { get; private set; }

    private readonly List<EndlessRoadRival> _rivals = new();
    public int RivalCount => _rivals.Count;
    internal IReadOnlyList<EndlessRoadRival> Rivals => _rivals;
    private Kart _kart;
    private float _nextSpawnCheck;
    private bool _hasSpawned;
    private readonly PhysicsShapeQueryParameters3D _rejoinSpace = new()
    {
        Shape = new BoxShape3D { Size = new Vector3(2.4f, 1.5f, 7.5f) }
    };

    public override void _Ready()
    {
        if (Instance != null && Instance != this) { QueueFree(); return; }
        Instance = this;
    }

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
    }

    public void BindKart(Kart kart) => _kart = kart;

    public override void _Process(double delta)
    {
        var mode = EndlessRoadMode.Instance;
        if (mode == null || _kart == null || !IsInstanceValid(_kart)) return;
        if (mode.State != EndlessRoadMode.RunState.Running) return;

        _nextSpawnCheck -= (float)delta;
        if (_nextSpawnCheck > 0.0f) return;
        _nextSpawnCheck = 1.0f;

        PruneRivals();

        // First rival after ~20s of running, matching the tuning target.
        if (!_hasSpawned && mode.DistanceMeters > mode.Settings.OpeningSpeed * FirstRivalDistanceFactor)
        {
            SpawnRival(mode);
            _hasSpawned = true;
        }

        if (!_hasSpawned)
            return;

        // Count and skill share one ramp so the pack grows and sharpens together. Checking the
        // count also covers a rival that fell off or was freed.
        float diff = Mathf.Clamp(mode.DistanceMeters / SkillRampDistance, 0.0f, 1.0f);
        int maxRivals = Mathf.Max(1, mode.Settings.MaxRivals);
        int targetCount = Mathf.Clamp(
            Mathf.RoundToInt(Mathf.Lerp(mode.Settings.StartingRivals, maxRivals, diff)),
            1,
            maxRivals);

        if (_rivals.Count < targetCount)
            SpawnRival(mode);

        float skill = Mathf.Lerp(mode.Settings.RivalSkillStart, mode.Settings.RivalSkillMax, diff);
        for (int index = 0; index < _rivals.Count; index++)
        {
            var rival = _rivals[index];
            rival.SetDifficulty(skill);
            // A blocked pursuer used to fall forever once its road was retired.
            // Recycle only distant stragglers, with a full second of margin
            // before the two trailing chunks can scroll out from under them.
            var p = rival.GlobalPosition;
            var settings = mode.Settings;
            float trailing = settings.ChunkLength * settings.ActiveChunksBehind;
            if (p.Y < -2f || _kart.GlobalPosition.Z - p.Z > Mathf.Max(65f, trailing - settings.MaxSpeed))
                TryRejoin(rival, index, settings);
        }
    }

    private void TryRejoin(EndlessRoadRival rival, int slot, EndlessRoadSettings settings)
    {
        var space = _kart.GetWorld3D().DirectSpaceState;
        for (int row = 0; row < 3; row++)
        for (int i = 0; i < settings.LaneCount; i++)
        {
            int lane = (slot + i) % settings.LaneCount;
            var position = new Vector3((lane - (settings.LaneCount - 1) * 0.5f) * settings.LaneWidth,
                1.0f, _kart.GlobalPosition.Z - 42f - 10f * row);
            if (EndlessRoadStreamer.Instance?.GetChunkForZ(position.Z) == null) continue;
            _rejoinSpace.Transform = new Transform3D(Basis.Identity, position);
            if (space.IntersectShape(_rejoinSpace, 1).Count != 0) continue;
            rival.Rejoin(position - Vector3.Up * 0.5f);
            return;
        }
    }

    private void PruneRivals()
    {
        for (int index = _rivals.Count - 1; index >= 0; index--)
        {
            EndlessRoadRival rival = _rivals[index];
            if (rival == null || !IsInstanceValid(rival))
                _rivals.RemoveAt(index);
        }
    }

    private void SpawnRival(EndlessRoadMode mode)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.EndlessRivalSpawn);
        int slot = _rivals.Count;
        var rival = new EndlessRoadRival();
        rival.SetTarget(_kart);
        rival.SetDifficulty(mode.Settings.RivalSkillStart);

        Vector3 spawnPos = _kart.GlobalPosition + new Vector3(0, 0.35f, -18.0f);
        // Fan the pack across adjacent lanes and stagger it so no two spawn on top of each other.
        float laneOffset = mode.Settings.LaneWidth * (slot % 2 == 0 ? 1.0f : -1.0f) * (1 + slot / 2);
        spawnPos.X += laneOffset;
        spawnPos.Z -= slot * 4.0f;
        float half = mode.Settings.LaneCount * mode.Settings.LaneWidth * 0.5f;
        spawnPos.X = Mathf.Clamp(spawnPos.X, -half + 1.2f, half - 1.2f);

        // SceneTree harnesses can run a loaded game without a CurrentScene.
        // Keep the new body owned in that case as well.
        (GetTree().CurrentScene ?? this).AddChild(rival);
        rival.GlobalPosition = spawnPos;
        rival.ResetPhysicsInterpolation();
        _rivals.Add(rival);
        GD.Print($"EndlessRoad: rival {slot + 1} spawned at {spawnPos} (dist {mode.DistanceMeters:F0}m)");
    }

    public void Clear()
    {
        for (int index = 0; index < _rivals.Count; index++)
        {
            EndlessRoadRival rival = _rivals[index];
            if (rival != null && IsInstanceValid(rival))
                rival.QueueFree();
        }

        _rivals.Clear();
        _hasSpawned = false;
        _nextSpawnCheck = 0.0f;
    }
}
