using Godot;
using System;

/// <summary>
/// Bounty drop spawned when a player wrecks a Rival in Downtown Shift.
/// Despawns after 15 s, gently magnetizes within 5.5 m, and awards shift cash,
/// persistent Scrap, Nitrous, and Dispatch XP when collected by a player cab.
/// </summary>
public partial class BountyCrate : Area3D
{
    public const float LifetimeSeconds = 15.0f;
    public const float MagnetRadius = 5.5f;
    public const float CollectRadius = 4.5f;

    [Export] public int CashOverride = 0;
    [Export] public float ScrapMultiplier = 1.0f;
    [Export] public int BonusXp = 0;
    [Export] public bool IsInterceptorBounty = false;
    [Export] public int NeonAmount = 0;
    [Export] public int TechAmount = 0;

    private Node3D _visual;
    private float _remainingLifetime = LifetimeSeconds;
    private bool _collected;

    public override void _Ready()
    {
        Monitoring = true;
        Monitorable = false;
        CollisionLayer = 0;
        CollisionMask = 1;

        var shape = new CollisionShape3D { Name = "CollisionShape" };
        shape.Shape = new SphereShape3D { Radius = CollectRadius };
        AddChild(shape);

        _visual = new Node3D { Name = "Visual" };
        AddChild(_visual);

        Color gold = IsInterceptorBounty ? new Color(1.0f, 0.25f, 0.45f) : new(1.0f, 0.82f, 0.16f);
        Color cyan = IsInterceptorBounty ? new Color(0.20f, 0.55f, 1.0f) : new(0.10f, 0.92f, 1.0f);

        var diamond = new MeshInstance3D
        {
            Name = "BountyMesh",
            Mesh = new BoxMesh { Size = new Vector3(1.1f, 1.1f, 1.1f) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = gold,
                EmissionEnabled = true,
                Emission = gold * 0.85f,
                Roughness = 0.25f,
                Metallic = 0.3f
            },
            Position = Vector3.Up * 1.1f,
            RotationDegrees = new Vector3(35.0f, 45.0f, 35.0f)
        };
        _visual.AddChild(diamond);

        var ring = new MeshInstance3D
        {
            Name = "BountyRing",
            Mesh = new TorusMesh { InnerRadius = 1.15f, OuterRadius = 1.45f, Rings = 6, RingSegments = 24 },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(cyan.R, cyan.G, cyan.B, 0.72f),
                EmissionEnabled = true,
                Emission = cyan * 0.85f,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            },
            Position = Vector3.Up * 0.22f
        };
        _visual.AddChild(ring);

        int previewCash = CashOverride > 0 ? CashOverride : ProgressionRules.BountyCashReward;
        _visual.AddChild(new Label3D
        {
            Name = "BountyLabel",
            Text = IsInterceptorBounty ? $"INTERCEPTOR +${previewCash}" : $"BOUNTY +${previewCash}",
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = 30,
            PixelSize = 0.016f,
            Modulate = gold,
            OutlineModulate = Colors.Black,
            OutlineSize = 6,
            Position = Vector3.Up * 2.5f
        });

        BodyEntered += OnBodyEntered;
    }

    public override void _Process(double delta)
    {
        if (_collected)
            return;

        float dt = (float)delta;
        _remainingLifetime -= dt;
        if (_remainingLifetime <= 0.0f)
        {
            QueueFree();
            return;
        }

        if (_visual != null)
        {
            _visual.RotateY(dt * 2.4f);
            _visual.Position = Vector3.Up * (Mathf.Sin(_remainingLifetime * 5.0f) * 0.14f);
        }

        if (Multiplayer.HasMultiplayerPeer() && !Multiplayer.IsServer())
            return;

        if (GameManager.Instance == null)
            return;

        Kart nearestPlayer = null;
        float nearestDist = float.MaxValue;
        foreach (int id in GameManager.Instance.GetRegisteredPlayerIds())
        {
            if (id >= 100)
                continue;
            Kart candidate = GameManager.Instance.GetKart(id);
            if (candidate == null || !GodotObject.IsInstanceValid(candidate))
                continue;

            float d = GlobalPosition.DistanceTo(candidate.GlobalPosition);
            if (d < nearestDist)
            {
                nearestDist = d;
                nearestPlayer = candidate;
            }
        }

        if (nearestPlayer == null)
            return;

        if (nearestDist <= CollectRadius)
        {
            Collect(nearestPlayer);
        }
        else if (nearestDist <= MagnetRadius)
        {
            Vector3 target = new(nearestPlayer.GlobalPosition.X, GlobalPosition.Y, nearestPlayer.GlobalPosition.Z);
            GlobalPosition = GlobalPosition.MoveToward(target, dt * 14.0f);
        }
    }

    private void OnBodyEntered(Node body)
    {
        if (_collected || body is not Kart kart || kart.IsAI || kart.OwnerPeerId >= 100)
            return;

        if (Multiplayer.HasMultiplayerPeer() && !Multiplayer.IsServer())
            return;

        Collect(kart);
    }

    private void Collect(Kart kart)
    {
        if (_collected)
            return;

        _collected = true;
        int peerId = kart.OwnerPeerId;
        bool hasScanner = GameManager.Instance?.HasSkill(peerId, "bounty_scanner") ?? false;
        int baseCash = CashOverride > 0 ? CashOverride : ProgressionRules.BountyCashReward;
        int cashReward = hasScanner ? Mathf.RoundToInt(baseCash * 1.5f) : baseCash;
        float scrapMult = MathF.Max(1.0f, ScrapMultiplier) * (hasScanner ? 1.5f : 1.0f);
        int scrapReward = Mathf.RoundToInt(ProgressionRules.BountyScrapReward * scrapMult);
        int extraScrap = Math.Max(0, scrapReward - ProgressionRules.BountyScrapReward);

        GameManager.Instance?.AwardPayout(peerId, cashReward);
        TaxiMode.Instance?.AddCashScore(peerId, cashReward);
        GameManager.Instance?.TryGrantNitrous(peerId, 1, 3);
        TaxiMode.Instance?.RecordBountyCollected(peerId, extraScrap, BonusXp);
        if (NeonAmount > 0 || TechAmount > 0)
            RunRecordManager.AwardResources(0, NeonAmount, TechAmount);

        if (kart.IsLocalPlayer)
        {
            AudioManager.Instance?.PlayLocal(AudioManager.Cue.Cash, -1.0f, 1.08f);
            string xpTag = BonusXp > 0 ? $" • +{BonusXp} XP" : "";
            string techTag = TechAmount > 0 ? $" • +{TechAmount} TECH" : "";
            string neonTag = NeonAmount > 0 ? $" • +{NeonAmount} NEON" : "";
            RetroNeonCabShell.Instance?.TriggerFloatingCash(
                $"+${cashReward} BOUNTY • +{scrapReward} SCRAP{neonTag}{techTag}{xpTag}",
                new Color(1.0f, 0.84f, 0.2f));
        }
        else
        {
            AudioManager.Instance?.PlayWorld(AudioManager.Cue.Cash, GlobalPosition);
        }

        kart.TriggerSpeechBubble($"BOUNTY +${cashReward}!");
        QueueFree();
    }
}
