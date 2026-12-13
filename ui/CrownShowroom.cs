using Godot;

/// <summary>A compact, self-contained real-time Crown Victoria display stage.</summary>
public partial class CrownShowroom : SubViewportContainer
{
    private const string CrownScenePath = "res://assets/crown-victoria/crown_victoria_game.tscn";
    private SubViewport _viewport;
    private Camera3D _camera;
    private CrownVictoriaVisual _appearance;
    private Node3D _crown;
    private int _paint;
    private bool _sign = true;
    private int _view;
    private bool _stageInitialized;

    public override void _Ready()
    {
        Stretch = true;
        StretchShrink = 1;
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(0.0f, 0.0f);
        _viewport = new SubViewport
        {
            Name = "ShowroomViewport",
            Size = new Vector2I(1280, 800),
            Msaa3D = Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled,
            OwnWorld3D = true,
            TransparentBg = false
        };
        AddChild(_viewport);
        Resized += OnResized;
        VisibilityChanged += OnVisibilityChanged;
        if (IsVisibleInTree()) Callable.From(InitializeVisibleStage).CallDeferred();
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(this))
        {
            Resized -= OnResized;
            VisibilityChanged -= OnVisibilityChanged;
        }
    }

    /// <summary>Selects one of the three game paint atlases.</summary>
    public void SetAppearance(int paint, bool sign)
    {
        _paint = Mathf.PosMod(paint, 3);
        _sign = sign;
        if (_appearance == null) return;
        _appearance.SetPaint(_paint);
        _appearance.SetRoofSignVisible(_sign);
        RequestRender();
    }

    /// <summary>Sets 0 to front quarter, 1 to side, or 2 to rear quarter.</summary>
    public void SetView(int view)
    {
        _view = Mathf.Clamp(view, 0, 2);
        if (_camera == null) return;
        UpdateCamera();
        RequestRender();
    }

    private void BuildStage()
    {
        WorldEnvironment world = new() { Name = "ShowroomEnvironment" };
        Environment environment = new()
        {
            BackgroundMode = Environment.BGMode.Color,
            BackgroundColor = Colors.Black,
            AmbientLightSource = Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.62f, 0.68f, 0.76f),
            AmbientLightEnergy = 1.05f,
            TonemapMode = Environment.ToneMapper.Filmic,
            GlowEnabled = true,
            GlowIntensity = 0.20f,
            GlowStrength = 0.28f
        };
        world.Environment = environment;
        _viewport.AddChild(world);

        Node3D stage = new() { Name = "ShowroomStage" };
        _viewport.AddChild(stage);

        // A seamless studio sweep, with the contact shadow in the floor material.
        // The underside stays grounded even on compatibility renderers without SSAO.
        var ground = new ShaderMaterial
        {
            Shader = new Shader { Code = @"
shader_type spatial;
render_mode unshaded;
varying vec3 p;
void vertex() { p = VERTEX; }
void fragment() {
    vec2 xz = p.xz;
    float falloff = exp(-0.24 * dot(xz, xz));
    float contact = exp(-pow(length(xz / vec2(0.59, 1.52)), 4.0));
    vec3 concrete = mix(vec3(0.05,0.07,0.13), vec3(0.21,0.24,0.33), falloff);
    concrete += vec3(0.012,0.067,0.085) * exp(-3.0 * length(xz - vec2(-0.8, 1.2)));
    concrete += vec3(0.076,0.006,0.068) * exp(-2.5 * length(xz - vec2(-0.7, -1.3)));
    ALBEDO = concrete * (1.0 - 0.93 * contact) * (1.0 - smoothstep(3.0, 9.0, length(xz)));
}" }
        };
        MeshInstance3D plinth = new()
        {
            Name = "DisplayPlinth",
            Position = new Vector3(0.0f, -0.002f, 0.0f),
            Mesh = new PlaneMesh { Size = new Vector2(80, 80) },
            MaterialOverride = ground
        };
        stage.AddChild(plinth);

        AddAccentRing(stage, "CyanStageRim", 2.015f, 0.008f, new Color(0.02f, 0.67f, 0.92f));
        AddAccentRing(stage, "VioletStageRim", 1.93f, 0.004f, new Color(0.64f, 0.12f, 0.78f));

        DirectionalLight3D key = new()
        {
            Name = "SoftboxKey",
            RotationDegrees = new Vector3(-43.0f, -34.0f, 0.0f),
            LightColor = new Color(0.80f, 0.88f, 1.0f),
            LightEnergy = 0.88f,
            ShadowEnabled = false
        };
        stage.AddChild(key);

        AddAreaLight(stage, "NeutralFrontFill", new Vector3(0.0f, 3.0f, 4.0f), new Color(0.82f, 0.88f, 1.0f), 1.1f, 8.0f);
        AddAreaLight(stage, "CyanRimLight", new Vector3(-3.2f, 2.8f, -0.6f), new Color(0.10f, 0.72f, 1.0f), 1.4f, 5.8f);
        AddAreaLight(stage, "WarmFrontFill", new Vector3(2.8f, 2.1f, 3.5f), new Color(1.0f, 0.72f, 0.43f), 1.0f, 4.6f);
        AddAreaLight(stage, "VioletRearRim", new Vector3(2.6f, 2.6f, -3.1f), new Color(0.64f, 0.24f, 1.0f), 1.8f, 5.0f);

        PackedScene packed = GD.Load<PackedScene>(CrownScenePath);
        if (packed == null)
        {
            GD.PushError($"Crown showroom could not load {CrownScenePath}");
            return;
        }
        _crown = packed.Instantiate<Node3D>();
        _crown.Name = "CrownVictoriaPreview";
        _crown.Position = Vector3.Zero;
        stage.AddChild(_crown);

        _appearance = new CrownVictoriaVisual { Name = "PreviewAppearance" };
        _crown.AddChild(_appearance);
        _appearance.Bind(null, _crown, _paint, _sign);

        _camera = new Camera3D
        {
            Name = "ShowroomCamera",
            Fov = 25.0f,
            Near = 0.05f,
            Far = 80.0f
        };
        stage.AddChild(_camera);
        UpdateCamera();
    }

    private static void AddAccentRing(Node3D parent, string name, float radius, float tubeRadius, Color color)
    {
        MeshInstance3D ring = new()
        {
            Name = name,
            Position = new Vector3(0.0f, 0.001f, 0.0f),
            Mesh = new TorusMesh { InnerRadius = radius - tubeRadius, OuterRadius = radius + tubeRadius, Rings = 96, RingSegments = 8 },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = color,
                EmissionEnabled = true,
                Emission = color,
                EmissionEnergyMultiplier = 0.7f,
                Metallic = 0.35f,
                Roughness = 0.25f
            }
        };
        parent.AddChild(ring);
    }

    private static void AddAreaLight(Node3D parent, string name, Vector3 position, Color color, float energy, float range)
    {
        OmniLight3D light = new()
        {
            Name = name,
            Position = position,
            LightColor = color,
            LightEnergy = energy,
            OmniRange = range,
            ShadowEnabled = false
        };
        parent.AddChild(light);
    }

    private void UpdateCamera()
    {
        if (_camera == null || _crown == null) return;
        float aspect = Size.Y > 1.0f ? Size.X / Size.Y : 1.5f;
        Vector3 direction = _view switch
        {
            1 => new Vector3(1.0f, 0.14f, 0.04f).Normalized(),
            2 => new Vector3(0.77f, 0.29f, -0.69f).Normalized(),
            _ => new Vector3(0.77f, 0.29f, 0.69f).Normalized()
        };

        Aabb bounds = GetWorldBounds(_crown);
        Vector3 target = bounds.Position + bounds.Size * 0.5f;
        _camera.Position = target + direction * 10.0f;
        _camera.LookAt(target, Vector3.Up);
        Basis cameraBasisInverse = _camera.GlobalBasis.Inverse();
        float halfVerticalFov = Mathf.DegToRad(_camera.Fov) * 0.5f;
        float tanVertical = Mathf.Tan(halfVerticalFov);
        float tanHorizontal = tanVertical * Mathf.Max(0.5f, aspect);
        float distance = 0.0f;

        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 worldCorner = new(
                (corner & 1) == 0 ? bounds.Position.X : bounds.End.X,
                (corner & 2) == 0 ? bounds.Position.Y : bounds.End.Y,
                (corner & 4) == 0 ? bounds.Position.Z : bounds.End.Z);
            Vector3 local = cameraBasisInverse * (worldCorner - target);
            distance = Mathf.Max(distance, local.Z + Mathf.Abs(local.X) / tanHorizontal);
            distance = Mathf.Max(distance, local.Z + Mathf.Abs(local.Y) / tanVertical);
        }

        // Leave a narrow, consistent margin while filling most of the preview card.
        _camera.Position = target + direction * Mathf.Max(2.0f, distance * (_view == 1 ? 1.05f : .96f));
        _camera.LookAt(target, Vector3.Up);
        // Center the projected silhouette despite the nearer bumper's perspective.
        _camera.HOffset = _view == 0 ? -.105f : _view == 2 ? .105f : 0f;
        _camera.VOffset = _view == 1 ? 0f : -.085f;
    }

    private static Aabb GetWorldBounds(Node3D root)
    {
        bool found = false;
        Vector3 minimum = new(float.MaxValue, float.MaxValue, float.MaxValue);
        Vector3 maximum = new(float.MinValue, float.MinValue, float.MinValue);
        AccumulateBounds(root, ref found, ref minimum, ref maximum);
        return found ? new Aabb(minimum, maximum - minimum) : new Aabb(new Vector3(-0.8f, 0.0f, -1.4f), new Vector3(1.6f, 1.3f, 2.8f));
    }

    private static void AccumulateBounds(Node node, ref bool found, ref Vector3 minimum, ref Vector3 maximum)
    {
        if (node is VisualInstance3D visual && visual.IsVisibleInTree())
        {
            Aabb localBounds = visual.GetAabb();
            Transform3D transform = visual.GlobalTransform;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 localCorner = new(
                    (corner & 1) == 0 ? localBounds.Position.X : localBounds.End.X,
                    (corner & 2) == 0 ? localBounds.Position.Y : localBounds.End.Y,
                    (corner & 4) == 0 ? localBounds.Position.Z : localBounds.End.Z);
                Vector3 worldCorner = transform * localCorner;
                minimum = new Vector3(
                    Mathf.Min(minimum.X, worldCorner.X),
                    Mathf.Min(minimum.Y, worldCorner.Y),
                    Mathf.Min(minimum.Z, worldCorner.Z));
                maximum = new Vector3(
                    Mathf.Max(maximum.X, worldCorner.X),
                    Mathf.Max(maximum.Y, worldCorner.Y),
                    Mathf.Max(maximum.Z, worldCorner.Z));
                found = true;
            }
        }
        foreach (Node child in node.GetChildren())
            AccumulateBounds(child, ref found, ref minimum, ref maximum);
    }

    private void OnResized()
    {
        if (_camera == null) return;
        UpdateCamera();
        RequestRender();
    }

    private void OnVisibilityChanged()
    {
        if (!IsInstanceValid(_viewport)) return;
        if (!IsVisibleInTree())
        {
            _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled;
            return;
        }
        Callable.From(InitializeVisibleStage).CallDeferred();
    }

    private void InitializeVisibleStage()
    {
        if (!IsVisibleInTree() || !IsInstanceValid(_viewport)) return;
        if (!_stageInitialized)
        {
            _stageInitialized = true;
            BuildStage();
        }
        if (_camera != null)
        {
            UpdateCamera();
            RequestRender();
        }
    }

    private void RequestRender()
    {
        if (!IsInstanceValid(_viewport) || !IsVisibleInTree() || _camera == null) return;
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }
}
