using Godot;

/// <summary>
/// Burnout Paradise-style scoring: near-miss, drift, drafting, takedown, boost.
/// Lives alongside EndlessRoadMode so scoring survives even if mode is idle.
/// </summary>
public partial class EndlessRoadScoreSystem : Node
{
    public static EndlessRoadScoreSystem Instance { get; private set; }

    private float _nearMissCooldown;
    private float _draftTimer;
    public bool IsDrafting => _draftTimer > 0.1f;
    private Kart _kart;

    private const float DriftAwardIntervalSeconds = 1.0f;
    private const int DriftPointsPerAward = 18;

    // Keep hit buffers native. These casts run manually, only while driving.
    private readonly ShapeCast3D _nearMiss = new()
    {
        Enabled = false, CollisionMask = uint.MaxValue, MaxResults = 8,
        Shape = new SphereShape3D { Radius = 1.35f }, TargetPosition = Vector3.Zero
    };
    private readonly RayCast3D _draft = new() { Enabled = false, CollisionMask = uint.MaxValue };
    private float _driftAwardTimer;

    public override void _Ready()
    {
        if (Instance != null && Instance != this) { QueueFree(); return; }
        Instance = this;
        AddChild(_draft);
        AddChild(_nearMiss);
    }

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
    }

    public void BindKart(Kart kart)
    {
        _nearMissCooldown = _draftTimer = _driftAwardTimer = 0f;
        _kart = kart;
        _draft.ClearExceptions();
        _nearMiss.ClearExceptions();
        if (kart == null) return;
        _draft.AddException(kart);
        _nearMiss.AddException(kart);
    }

    // Query each simulated pose once, even on high refresh rate displays.
    public override void _PhysicsProcess(double delta)
    {
        var mode = EndlessRoadMode.Instance;
        if (mode == null || mode.State != EndlessRoadMode.RunState.Running || _kart == null || !IsInstanceValid(_kart)) return;

        float dt = (float)delta;
        _nearMissCooldown = Mathf.Max(0.0f, _nearMissCooldown - dt);

        // Drift tick: award on a fixed interval. The old per-frame tick was frame-rate
        // dependent and bumped the score multiplier once per frame while drifting.
        if (_kart.CurrentDriftPhase == Kart.DriftPhase.Holding)
        {
            _driftAwardTimer += dt;
            if (_driftAwardTimer >= DriftAwardIntervalSeconds)
            {
                _driftAwardTimer -= DriftAwardIntervalSeconds;
                mode.AddScore(DriftPointsPerAward);
                mode.AddBoost(mode.Settings.BoostAwardDrift);
            }
        }
        else
        {
            _driftAwardTimer = 0.0f;
        }

        // Drafting: sitting ~4-9m behind traffic/rival gives a steady tick.
        UpdateDrafting(dt);

        // Near-miss: lateral pass within 0.35-1.5m at speed. Checked by proximity to traffic nodes.
        UpdateNearMiss();
    }

    private static bool IsTrafficOrRival(Node node)
    {
        return node is EndlessRoadTraffic || node is EndlessRoadRival;
    }

    private void UpdateDrafting(float dt)
    {
        if (_kart == null) return;
        // Drafting only counts when the body ahead is traffic or a rival. The road,
        // shoulders, and barriers are colliders too, so an unfiltered ray always hits.
        float speed = _kart.LinearVelocity.Length();
        if (speed < 14.0f) { _draftTimer = 0.0f; return; }

        Vector3 origin = _kart.GlobalPosition + _kart.GlobalTransform.Basis.Z * 1.2f;
        Vector3 ahead = origin + _kart.GlobalTransform.Basis.Z * 9.0f;
        _draft.GlobalPosition = origin;
        _draft.TargetPosition = ahead - origin;
        _draft.ForceRaycastUpdate();
        if (_draft.IsColliding() && IsTrafficOrRival(_draft.GetCollider() as Node))
        {
            _draftTimer += dt;
            if (_draftTimer > 0.9f)
            {
                var mode = EndlessRoadMode.Instance;
                if (mode != null)
                {
                    mode.AddScore(18);
                    mode.AddBoost(mode.Settings.BoostAwardDraft);
                }
                _draftTimer = 0.45f;
            }
        }
        else
        {
            _draftTimer = Mathf.Max(0.0f, _draftTimer - dt * 1.5f);
        }
    }

    private void UpdateNearMiss()
    {
        if (_nearMissCooldown > 0.0f || _kart == null) return;
        float speed = _kart.LinearVelocity.Length();
        if (speed < 12.0f) return;

        var mode = EndlessRoadMode.Instance;
        if (mode == null) return;

        // Look sideways for a close lateral pass.
        Vector3 pos = _kart.GlobalPosition;
        Vector3 right = _kart.GlobalTransform.Basis.X;
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 to = pos + right * side * 2.2f;
            _nearMiss.GlobalPosition = to;
            _nearMiss.ForceShapecastUpdate();
            // The road, shoulders, and barriers are bodies inside the same sphere, and the
            // result order is not sorted, so scan every overlap. Checking only the first hit
            // meant a near miss usually resolved to the road surface and never scored.
            for (int i = 0, count = _nearMiss.GetCollisionCount(); i < count; i++)
            {
                Node collider = _nearMiss.GetCollider(i) as Node;
                if (!IsTrafficOrRival(collider))
                    continue;

                // Require forward motion to count as a pass.
                Vector3 otherPos = collider is Node3D n ? n.GlobalPosition : to;
                float lateral = Mathf.Abs((otherPos - pos).Dot(right));
                if (lateral < 0.35f || lateral > 2.2f)
                    continue;

                _nearMissCooldown = 0.55f;
                mode.AddScore(95);
                mode.AddBoost(mode.Settings.BoostAwardNearMiss);
                mode.RecordNearMiss();
                if (_kart.VehicleOption == 3)
                    _kart.TriggerSlipstreamPhase();
                AudioManager.Instance?.PlayLocal(AudioManager.Cue.CollisionLight, -8.0f, 1.35f);
                RetroNeonCabShell.Instance?.TriggerFloatingCash("+95 NEAR MISS! +BOOST", new Color(0.0f, 0.94f, 1.0f));
                RetroNeonCabShell.Instance?.TriggerPassengerSpeech("CLOSE ONE!", new Color(1.0f, 0.9f, 0.2f));
                return;
            }
        }
    }
}
