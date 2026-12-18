using Godot;
using System;

/// <summary>
/// A Burnout Paradise-style rival that shadows and tries to ram the player.
/// Telegraphs its ram (indicator + audio), then commits. Uses the same
/// Kart physics so it collides fairly — no teleporting into your lane.
/// </summary>
public partial class EndlessRoadRival : RigidBody3D
{
    public enum RivalState { Approach, Shadow, TelegraphRam, Ram, Recover, Disabled }

    [Export] public float BaseSpeed = 22.0f;
    [Export] public float Aggression = 0.35f;

    public RivalState State { get; private set; } = RivalState.Approach;

    private Node3D _visual;
    private Kart _target;
    private float _stateTimer;
    private float _ramCooldown;
    private float _takedownCooldown;
    private int _lane = 2;
    private MeshInstance3D _telegraphMesh;
    private RandomNumberGenerator _rng = new();

    /// <summary>
    /// The player must be genuinely faster than the rival to wreck it, so matched-speed trading
    /// of paint stays a failed ram. Boost is what closes the gap, which is the Burnout loop:
    /// earn boost by driving dangerously, then spend it to hunt rivals.
    /// </summary>
    private const float PlayerTakedownSpeed = 14.0f;
    private const float PlayerTakedownSpeedMargin = 2.0f;

    /// <summary>
    /// A rival wrecked by its own pack. Rivals that commit to a ram run well above the pack's
    /// shadowing speed, so the fast one ploughs through the slow one. Only the slower rival is
    /// wrecked, which stops a pair from wrecking each other on the same contact.
    /// </summary>
    private const float RivalTakedownSpeedMargin = 3.0f;
    private const int RivalTakedownScore = 200;
    private const float RivalTakedownBoostShare = 0.4f;

    public override void _Ready()
    {
        _rng.Randomize();
        Mass = 155.0f;
        ContinuousCd = true;
        ContactMonitor = true;
        MaxContactsReported = 4;
        BodyEntered += OnBodyEntered;
        BuildVisual();
    }

    public void SetTarget(Kart kart) => _target = kart;

    internal void Rejoin(Vector3 position)
    {
        GlobalTransform = new Transform3D(Basis.Identity, position);
        AngularVelocity = Vector3.Zero;
        LinearVelocity = Vector3.Back * BaseSpeed;
        Sleeping = false;
        Transition(RivalState.Approach, 0f);
        ResetPhysicsInterpolation();
    }

    public void SetDifficulty(float t)
    {
        t = Mathf.Clamp(t, 0.0f, 1.0f);
        BaseSpeed = Mathf.Lerp(21.0f, 29.0f, t);
        Aggression = Mathf.Lerp(0.25f, 0.78f, t);
    }

    private void BuildVisual()
    {
        _visual = new Node3D { Name = "RivalVisual" };
        AddChild(_visual);
        var body = new MeshInstance3D { Name = "RivalBody", Scale = new Vector3(.9f, .91f, .9f),
            Position = Vector3.Up * .285f };
        EndlessRoadChunk.Fleet.Equip(body, Colors.Red, rival: true);
        _visual.AddChild(body);
        AddChild(new CollisionShape3D { Name = "RivalCol", Shape = new BoxShape3D { Size = new Vector3(1.55f, 0.95f, 2.9f) }, Position = new Vector3(0, 0.35f, 0) });
        _telegraphMesh = new MeshInstance3D { Name = "Telegraph", Mesh = new BoxMesh { Size = new Vector3(1.8f, 0.12f, 0.4f) }, Position = new Vector3(0, 1.35f, 0.9f), Visible = false };
        _telegraphMesh.MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(1, 0.2f, 0.2f), EmissionEnabled = true, Emission = new Color(1, 0.15f, 0.15f) * 1.2f };
        _visual.AddChild(_telegraphMesh);
        var light = new SpotLight3D
        {
            Name = "RivalHeadlight",
            LightColor = new Color(1, 0.95f, 0.7f),
            LightEnergy = 1.6f,
            SpotRange = 18.0f,
            SpotAngle = 22.0f,
            Position = new Vector3(0, 0.5f, 1.35f),
            // The rival drives along +Z (the yaw in DriveToward matches that), and a spot light
            // points along its own -Z, so it needs a half turn to light the road ahead of itself.
            RotationDegrees = new Vector3(0, 180, 0)
        };
        _visual.AddChild(light);
    }

    public override void _PhysicsProcess(double delta)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.EndlessRivalProcess);
        if (_target == null || !IsInstanceValid(_target)) return;
        var mode = EndlessRoadMode.Instance;
        if (mode == null || mode.State != EndlessRoadMode.RunState.Running) return;

        float dt = (float)delta;
        _ramCooldown = Mathf.Max(0.0f, _ramCooldown - dt);
        _takedownCooldown = Mathf.Max(0.0f, _takedownCooldown - dt);
        _stateTimer -= dt;

        Vector3 toTarget = _target.GlobalPosition - GlobalPosition;
        float dist = toTarget.Length();
        float laneWidth = mode.Settings.LaneWidth;
        float roadHalf = mode.Settings.LaneCount * laneWidth * 0.5f;

        switch (State)
        {
            case RivalState.Approach:
                DriveToward(_target.GlobalPosition + new Vector3(0, 0, -6.0f), dt);
                if (dist < 18.0f) Transition(RivalState.Shadow, 2.5f + (float)_rng.RandfRange(0.8f, 2.2f));
                break;

            case RivalState.Shadow:
                // Stay in adjacent lane, matching speed.
                float targetX = Mathf.Clamp(_target.GlobalPosition.X + Mathf.Sign(GlobalPosition.X - _target.GlobalPosition.X + 0.5f) * laneWidth, -roadHalf + 1.2f, roadHalf - 1.2f);
                DriveToward(new Vector3(targetX, GlobalPosition.Y, _target.GlobalPosition.Z - 2.5f), dt);
                if (_stateTimer <= 0.0f && _ramCooldown <= 0.0f && dist < 14.0f && _rng.Randf() < Aggression * 0.45f)
                    Transition(RivalState.TelegraphRam, 0.85f);
                else if (_stateTimer <= 0.0f)
                    Transition(RivalState.Shadow, 2.0f + (float)_rng.RandfRange(0.5f, 2.5f));
                break;

            case RivalState.TelegraphRam:
                _telegraphMesh.Visible = true;
                DriveToward(_target.GlobalPosition, dt, 1.15f);
                if (_stateTimer <= 0.0f)
                {
                    _telegraphMesh.Visible = false;
                    AudioManager.Instance?.PlayLocal(AudioManager.Cue.Warning, -4.0f, 1.05f);
                    Transition(RivalState.Ram, 0.55f);
                }
                break;

            case RivalState.Ram:
                DriveToward(_target.GlobalPosition, dt, 1.55f);
                if (_stateTimer <= 0.0f)
                {
                    _ramCooldown = 4.5f;
                    Transition(RivalState.Recover, 1.2f);
                }
                break;

            case RivalState.Recover:
                DriveToward(GlobalPosition + Vector3.Back * 6.0f, dt, 0.65f);
                if (_stateTimer <= 0.0f) Transition(RivalState.Shadow, 1.5f);
                break;

            case RivalState.Disabled:
                if (_stateTimer <= 0.0f) Transition(RivalState.Approach, 1.0f);
                break;
        }
    }

    private void DriveToward(Vector3 targetPos, float dt, float speedMul = 1.0f)
    {
        Vector3 flat = targetPos - GlobalPosition;
        flat.Y = 0.0f;
        if (flat.LengthSquared() < 0.001f) return;
        Vector3 dir = flat.Normalized();
        float speed = BaseSpeed * speedMul;
        Vector3 desiredVel = dir * speed;
        desiredVel.Y = LinearVelocity.Y;
        Vector3 steer = (desiredVel - LinearVelocity) * 2.2f;
        ApplyCentralForce(steer * Mass * 0.9f);
        // Yaw toward movement
        if (LinearVelocity.LengthSquared() > 1.0f)
        {
            float yaw = Mathf.Atan2(LinearVelocity.X, LinearVelocity.Z);
            Rotation = new Vector3(Rotation.X, Mathf.LerpAngle(Rotation.Y, yaw, dt * 4.0f), Rotation.Z);
        }
    }

    private void Transition(RivalState next, float duration)
    {
        State = next;
        _stateTimer = duration;
        if (next != RivalState.TelegraphRam)
            _telegraphMesh.Visible = false;
    }

    /// <summary>
    /// The road and its shoulders are static bodies too, and resting on them is not a
    /// takedown; only barriers, buildings, and vehicles read as eating a wall.
    /// </summary>
    private static bool IsObstacle(Node body)
    {
        string name = body.Name.ToString();
        return !name.StartsWith("RoadBody", StringComparison.Ordinal)
            && !name.StartsWith("RoadSegment", StringComparison.Ordinal)
            && !name.StartsWith("Intersection", StringComparison.Ordinal)
            && !name.StartsWith("LeftShoulder", StringComparison.Ordinal)
            && !name.StartsWith("RightShoulder", StringComparison.Ordinal)
            && !name.StartsWith("Ground", StringComparison.Ordinal);
    }

    private void OnBodyEntered(Node body)
    {
        if (body is Kart kart && kart == _target)
        {
            // The player slammed us. A real speed advantage wrecks the rival outright; that is
            // the signature Burnout takedown, and it is the payoff for spending earned boost.
            float playerSpeed = kart.LinearVelocity.Length();
            float rivalSpeed = LinearVelocity.Length();
            if (State != RivalState.Disabled && _takedownCooldown <= 0.0f &&
                playerSpeed >= PlayerTakedownSpeed && playerSpeed > rivalSpeed + PlayerTakedownSpeedMargin)
            {
                AwardTakedown();
                return;
            }

            // Failed ram — player gets a takedown window if rival hits barrier next.
            EndlessRoadMode.Instance?.AddScore(120);
            _ramCooldown = 3.0f;
            Transition(RivalState.Recover, 1.4f);
            AudioManager.Instance?.PlayLocal(AudioManager.Cue.CollisionMedium, -2.0f, 1.0f);
        }
        else if (body is StaticBody3D && State == RivalState.Ram && IsObstacle(body))
        {
            // Rival ate a wall on its own ram — the player gets the takedown.
            AwardTakedown();
        }
        else if (body is EndlessRoadRival other)
        {
            // Pack-on-pack carnage. The player still gets paid, because herding the pack into
            // itself is the point, but less than a takedown they landed themselves.
            if (State != RivalState.Disabled && other.State != RivalState.Disabled &&
                _takedownCooldown <= 0.0f &&
                LinearVelocity.Length() + RivalTakedownSpeedMargin < other.LinearVelocity.Length())
            {
                AwardRivalTakedown();
            }
        }
    }

    private void AwardRivalTakedown()
    {
        var mode = EndlessRoadMode.Instance;
        if (mode != null)
        {
            mode.AddScore(RivalTakedownScore);
            mode.AddBoost(mode.Settings.BoostAwardTakedown * RivalTakedownBoostShare);
            mode.RecordTakedown();
        }
        AudioManager.Instance?.PlayLocal(AudioManager.Cue.CollisionHeavy, -4.0f, 1.05f);
        RetroNeonCabShell.Instance?.TriggerFloatingCash("RIVAL WRECKED!", new Color(1.0f, 0.62f, 0.12f));

        _takedownCooldown = 3.0f;
        Transition(RivalState.Disabled, 3.0f);
        ApplyCentralImpulse(new Vector3((float)GD.RandRange(-1, 1), 0.6f, -1) * 200.0f);
    }

    /// <summary>
    /// Big score, a chunk of earned boost, and a camera kick so the moment lands. The rival is
    /// disabled and shoved, so a takedown reads as a wreck rather than a bump.
    /// </summary>
    private void AwardTakedown()
    {
        var mode = EndlessRoadMode.Instance;
        if (mode != null)
        {
            mode.AddScore(450);
            mode.AddBoost(mode.Settings.BoostAwardTakedown);
            mode.RecordTakedown();
        }
        AudioManager.Instance?.PlayLocal(AudioManager.Cue.CollisionHeavy, -1.0f, 0.95f);
        RetroNeonCabShell.Instance?.TriggerFloatingCash("TAKEDOWN! +BOOST", new Color(1.0f, 0.35f, 0.05f));
        if (GetViewport()?.GetCamera3D() is TrackCamera takedownCamera)
            takedownCamera.AddTrauma(0.7f);

        _ramCooldown = 4.5f;
        _takedownCooldown = 3.0f;
        Transition(RivalState.Disabled, 3.5f);
        ApplyCentralImpulse(new Vector3((float)GD.RandRange(-1, 1), 0.6f, -1) * 260.0f);
    }
}
