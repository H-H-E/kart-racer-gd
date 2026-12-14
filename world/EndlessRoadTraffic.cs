using Godot;

/// <summary>
/// Reusable traffic / hazard car that lives inside an EndlessRoadChunk.
/// Civilians drive straight at SpeedMps; wrecks, barricades, and debris are parked.
/// Vehicles use one shared LOD mesh each and keep simple box collisions.
/// </summary>
public partial class EndlessRoadTraffic : AnimatableBody3D
{
    public enum TrafficKind { Civilian, Wreck, Barricade, Debris }

    [Export] public TrafficKind Kind = TrafficKind.Civilian;
    [Export] public float SpeedMps = 0.0f;
    [Export] public int Lane = 2;

    /// <summary>
    /// Current travel velocity. Impact scoring reads this instead of assuming parked
    /// geometry, so rear-ending moving traffic is not scored like hitting a wall.
    /// </summary>
    public Vector3 Velocity { get; private set; }

    private MeshInstance3D _mesh;
    private CollisionShape3D _col;

    public void Configure(TrafficKind kind, int lane, float speed, Color color, Vector3 size)
    {
        Kind = kind;
        Velocity = Vector3.Zero;
        Lane = lane;
        SpeedMps = kind == TrafficKind.Civilian ? speed : 0.0f;

        if (_mesh == null)
            BuildVisual(size);

        if (kind == TrafficKind.Civilian)
            EndlessRoadChunk.Fleet.Equip(_mesh, color);
        else
            EndlessRoadChunk.Fleet.EquipObstacle(_mesh, kind);

        if (_col.Shape is BoxShape3D box && box.Size != size)
            box.Size = size;

        Vector3 wreckTilt = kind == TrafficKind.Wreck
            ? new Vector3(0.0f, Lane % 2 == 0 ? -0.12f : 0.12f, Lane % 2 == 0 ? 0.05f : -0.05f)
            : Vector3.Zero;
        _mesh.Rotation = wreckTilt;
        SetPhysicsProcess(SpeedMps > 0.0f);
    }

    public override void _Ready()
    {
        if (_mesh == null)
            Configure(Kind, Lane, SpeedMps, new Color(0.6f, 0.6f, 0.62f), new Vector3(1.8f, 1.1f, 3.2f));

        SetPhysicsProcess(SpeedMps > 0.0f);
    }

    public override void _PhysicsProcess(double delta)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.EndlessTrafficDrive);
        if (SpeedMps <= 0.0f)
            return;

        // The road runs along +Z and the player travels the same way, so a civilian that
        // holds its lane simply advances along local Z.
        Position = new Vector3(Position.X, Position.Y, Position.Z + SpeedMps * (float)delta);
        Velocity = new Vector3(0.0f, 0.0f, SpeedMps);
    }

    private void BuildVisual(Vector3 size)
    {
        _mesh = new MeshInstance3D { Name = "TrafficMesh" };
        AddChild(_mesh);

        _col = new CollisionShape3D { Name = "TrafficCol", Shape = new BoxShape3D { Size = size } };
        AddChild(_col);
    }
}
