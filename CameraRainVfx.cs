using Godot;

/// <summary>
/// Camera-relative neon rain. Keeping it attached to the camera guarantees readable weather
/// at driving speeds without filling the procedurally generated city with hundreds of nodes.
/// </summary>
public partial class CameraRainVfx : MultiMeshInstance3D
{
    [Export] public int DropCount = 104;
    private float[] _transforms;
    private readonly RandomNumberGenerator _rng = new();
    private Kart _kart;

    public override void _Ready()
    {
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        DropCount = Mathf.Max(1, DropCount);
        _transforms = new float[DropCount * 12];
        _kart = GetNodeOrNull<Kart>("../../Kart");
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            VertexColorUseAsAlbedo = true,
            AlbedoColor = new Color(0.2f, 0.84f, 1.0f, 0.46f),
            EmissionEnabled = true,
            Emission = new Color(0.05f, 0.7f, 1.0f)
        };
        var mesh = new QuadMesh { Size = new Vector2(0.04f, 0.9f), Material = material };
        Multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = DropCount,
            Mesh = mesh,
            // Camera-relative drops move far outside the default zero-sized MultiMesh bounds.
            CustomAabb = new Aabb(new Vector3(-18.0f, -11.0f, -33.0f), new Vector3(36.0f, 23.0f, 33.0f))
        };

        _rng.Seed = 8088;
        for (int index = 0; index < DropCount; index++)
        {
            SetDrop(index * 12, NewDrop(_rng, true));
            _transforms[index * 12 + 5] = 0.75f;
        }
        Multimesh.Buffer = _transforms;
    }

    public override void _ExitTree()
    {
        SetProcess(false);
        Multimesh = null;
    }

    public override void _Process(double delta)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.CameraRainProcess);
        MultiMesh mesh = Multimesh;
        if (mesh == null) return;
        float speed = _kart != null && GodotObject.IsInstanceValid(_kart) ? _kart.LinearVelocity.Length() : 0.0f;
        float fall = (13.0f + speed * 1.18f) * (float)delta;
        float advance = speed * 0.14f * (float)delta;
        float stretch = 0.75f + Mathf.Clamp(speed / 28.0f, 0.0f, 1.0f) * 2.0f;
        for (int i = 0; i < _transforms.Length; i += 12)
        {
            _transforms[i + 5] = stretch;
            _transforms[i + 7] -= fall;
            _transforms[i + 11] += advance;
            if (_transforms[i + 7] < -10.0f || _transforms[i + 11] > -1.1f)
                SetDrop(i, NewDrop(_rng, false));
        }
        mesh.Buffer = _transforms;
    }

    private Vector3 NewDrop(RandomNumberGenerator rng, bool scattered)
    {
        float z = scattered ? rng.RandfRange(-30.0f, -2.0f) : rng.RandfRange(-32.0f, -20.0f);
        return new Vector3(rng.RandfRange(-17.0f, 17.0f), rng.RandfRange(-7.0f, 11.0f), z);
    }

    // MultiMesh stores a 3x4 row-major matrix per drop. Keep the simulation
    // in its translation column so the entire rain field uploads in one call.
    private void SetDrop(int i, Vector3 position)
    {
        _transforms[i] = _transforms[i + 10] = 1.0f;
        _transforms[i + 3] = position.X;
        _transforms[i + 7] = position.Y;
        _transforms[i + 11] = position.Z;
    }
}
