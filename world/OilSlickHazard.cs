using Godot;
using System;

/// <summary>
/// Road oil slick hazard spawned by the crafted oil_slick weapon.
/// Lasts 12 s, spins out and stuns pursuing Rivals, and deals damage attributed to OwnerPeerId.
/// </summary>
public partial class OilSlickHazard : Area3D
{
    public const float LifetimeSeconds = 12.0f;

    [Export] public int OwnerPeerId = 1;
    [Export] public int Damage = 20;
    [Export] public float Radius = 3.2f;
    [Export] public float StunSeconds = 2.2f;

    private float _remainingLifetime = LifetimeSeconds;
    private readonly System.Collections.Generic.HashSet<int> _hitPeers = new();

    public override void _Ready()
    {
        Monitoring = true;
        Monitorable = false;
        CollisionLayer = 0;
        CollisionMask = 1;

        var shape = new CollisionShape3D { Name = "CollisionShape" };
        shape.Shape = new CylinderShape3D { Radius = Radius, Height = 0.6f };
        AddChild(shape);

        var disc = new MeshInstance3D
        {
            Name = "VisualDisc",
            Mesh = new CylinderMesh { TopRadius = Radius, BottomRadius = Radius, Height = 0.06f, RadialSegments = 20 },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.08f, 0.06f, 0.14f, 0.85f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                Metallic = 0.65f,
                Roughness = 0.15f,
                EmissionEnabled = true,
                Emission = new Color(0.28f, 0.08f, 0.42f),
                EmissionEnergyMultiplier = 0.8f
            }
        };
        disc.Position = new Vector3(0.0f, 0.04f, 0.0f);
        AddChild(disc);

        BodyEntered += OnBodyEntered;
    }

    public override void _PhysicsProcess(double delta)
    {
        _remainingLifetime -= (float)delta;
        if (_remainingLifetime <= 0.0f)
        {
            QueueFree();
        }
    }

    private void OnBodyEntered(Node3D body)
    {
        if (body is not Kart kart || !kart.IsAI)
            return;
        if (_hitPeers.Contains(kart.OwnerPeerId))
            return;

        _hitPeers.Add(kart.OwnerPeerId);
        kart.ApplyStun(StunSeconds);
        kart.LinearVelocity *= 0.25f;
        kart.TriggerSpeechBubble("OIL SPIN!");
        GameManager.Instance?.ApplyVehicleDamageFrom(kart.OwnerPeerId, Damage, OwnerPeerId);
    }
}
