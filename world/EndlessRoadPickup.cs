using Godot;

/// <summary>
/// A pickup's native scene is loaded with the road geometry. Plain managed
/// state keeps first-use Godot script registration off the streaming frame.
/// </summary>
internal sealed class EndlessRoadPickup
{
    public enum PickupKind { Boost, Repair, Score }

    private static readonly Color[] ColorsByKind =
    {
        new(0.15f, 0.75f, 1.0f),
        new(0.2f, 1.0f, 0.4f),
        new(1.0f, 0.82f, 0.15f)
    };
    private static readonly string[] LabelsByKind = { "BOOST", "REPAIR", "SCORE" };

    private readonly Area3D _area;
    private readonly Node3D _visual;
    private readonly PickupKind _kind;
    private float _pulseTime;
    private bool _collected;

    public EndlessRoadPickup(PackedScene scene, StandardMaterial3D material, PickupKind kind)
    {
        _kind = kind;
        _area = scene.Instantiate<Area3D>();
        _visual = _area.GetNode<Node3D>("Visual");
        _visual.GetNode<MeshInstance3D>("PickupMesh").MaterialOverride = material;
        Color color = ColorsByKind[(int)kind];
        // The emissive ring marks the pickup without introducing the first
        // moving omni light and its shader variant into the highway view.
        _visual.GetNode<MeshInstance3D>("PickupRing").MaterialOverride = material;
        var label = _visual.GetNode<Label3D>("PickupLabel");
        label.Modulate = color;
        label.Text = LabelsByKind[(int)kind];
        _area.BodyEntered += Collect;
    }

    public static StandardMaterial3D CreateMaterial(PickupKind kind)
    {
        Color color = ColorsByKind[(int)kind];
        return new StandardMaterial3D { AlbedoColor = color, EmissionEnabled = true, Emission = color * 0.7f };
    }

    public void Place(Node3D chunk, Vector3 position)
    {
        _area.Position = position;
        chunk.AddChild(_area, forceReadableName: true);
    }

    public bool Animate(float delta)
    {
        if (_collected)
            return false;

        _pulseTime += delta;
        _visual.RotateY(delta * 1.6f);
        _visual.Position = new Vector3(0, Mathf.Sin(_pulseTime * 3.0f) * 0.1f, 0);
        return true;
    }

    private void Collect(Node3D body)
    {
        if (_collected || body is not Kart || EndlessRoadMode.Instance is not { Health: > 0 } mode)
            return;
        if (_area.Multiplayer.HasMultiplayerPeer() && !_area.Multiplayer.IsServer())
            return;
        _collected = true;

        switch (_kind)
        {
            case PickupKind.Boost:
                mode.AddScore(75);
                mode.AddBoost(0.45f);
                AudioManager.Instance?.PlayLocal(AudioManager.Cue.WeaponPickup, -3.0f, 1.15f);
                break;
            case PickupKind.Repair:
                mode.Health = Mathf.Min(mode.Settings.VehicleHealth, mode.Health + 28.0f);
                mode.AddScore(40);
                AudioManager.Instance?.PlayLocal(AudioManager.Cue.WeaponPickup, -3.0f, 0.95f);
                break;
            case PickupKind.Score:
                mode.AddScore(300);
                AudioManager.Instance?.PlayLocal(AudioManager.Cue.WeaponPickup, -3.0f, 1.25f);
                break;
        }

        _area.Visible = false;
        _area.QueueFree();
    }
}
