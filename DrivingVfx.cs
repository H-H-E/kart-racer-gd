using Godot;

/// <summary>
/// High-performance visual juice: Headlights, neon underglow, speed streaks,
/// exhaust flames, brake lamps, and drift spark/smoke particles for the taxi.
/// </summary>
public partial class DrivingVfx : Node3D
{
    private Kart _kart;
    private MeshInstance3D[] _streaks;
    private StandardMaterial3D _streakMaterial;
    private MeshInstance3D _exhaust;
    private static ArrayMesh _jetMesh;
    private float _nitrousSeconds;
    private MeshInstance3D[] _brakeLamps;
    private StandardMaterial3D _brakeMaterial;
    private MeshInstance3D[] _headLamps;
    private StandardMaterial3D _headlampMaterial;
    private SpotLight3D _headlightSpot;
    private OmniLight3D _underglow;
    private MeshInstance3D[] _driftSparks;
    private StandardMaterial3D _driftSparkMaterial;
    private bool? _lastBraking;
    private float _sparkTimer;
    private bool _lightBudgetApplied;
    private int _lastVehicleOption = -1;

    public override void _Ready()
    {
        _kart = GetParent()?.GetParent() as Kart ?? GetParent() as Kart;
        
        // Speed/Drift Streaks
        _streaks = new MeshInstance3D[4];
        Vector3[] wheels = {
            new(-0.48f, 0.06f, 0.76f),
            new(0.48f, 0.06f, 0.76f),
            new(-0.48f, 0.06f, -0.82f),
            new(0.48f, 0.06f, -0.82f)
        };
        _streakMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            EmissionEnabled = true,
            Emission = new Color(0.0f, 0.9f, 1.0f),
            AlbedoColor = new Color(0.0f, 0.9f, 1.0f, 0.0f)
        };
        var streakMesh = new BoxMesh { Size = new Vector3(0.09f, 0.012f, 1.0f) };
        for (int i = 0; i < wheels.Length; i++)
        {
            var streak = new MeshInstance3D
            {
                Name = $"DriftStreak{i}",
                Mesh = streakMesh,
                MaterialOverride = _streakMaterial,
                Position = wheels[i] + Vector3.Back * 0.55f,
                Visible = false
            };
            AddChild(streak);
            _streaks[i] = streak;
        }

        // Keep the tail lamps clear at cruise. Both boost plumes share a draw.
        if (_kart != null) _kart.NitrousFired += OnNitrous;
        _exhaust = new MeshInstance3D
        {
            Name = "ExhaustGlow",
            Mesh = _jetMesh ??= BuildJets(),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
            Position = new Vector3(0, 0.015f, -1.41f)
        };
        AddChild(_exhaust);

        // Rear Brake Lamps
        _brakeLamps = new MeshInstance3D[2];
        _brakeMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            Emission = new Color(1f, 0.02f, 0.04f),
            AlbedoColor = new Color(0.35f, 0.01f, 0.02f)
        };
        var brakeMesh = new BoxMesh { Size = new Vector3(0.28f, 0.12f, 0.05f) };
        for (int i = 0; i < 2; i++)
        {
            var lamp = new MeshInstance3D
            {
                Name = $"BrakeLamp{i}",
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Mesh = brakeMesh,
                MaterialOverride = _brakeMaterial,
                Position = new Vector3(i == 0 ? -0.45f : 0.45f, 0.42f, -1.48f)
            };
            AddChild(lamp);
            _brakeLamps[i] = lamp;
        }

        // Front Headlight Lenses
        _headlampMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            Emission = new Color(0.95f, 0.98f, 1.0f),
            EmissionEnergyMultiplier = 2.2f,
            AlbedoColor = new Color(0.9f, 0.95f, 1.0f)
        };
        _headLamps = new MeshInstance3D[2];
        var headlampMesh = new BoxMesh { Size = new Vector3(0.24f, 0.10f, 0.05f) };
        for (int i = 0; i < 2; i++)
        {
            var lamp = new MeshInstance3D
            {
                Name = $"HeadLamp{i}",
                Mesh = headlampMesh,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                MaterialOverride = _headlampMaterial,
                Position = new Vector3(i == 0 ? -0.44f : 0.44f, 0.38f, 1.45f)
            };
            AddChild(lamp);
            _headLamps[i] = lamp;
        }

        // Forward Headlight Projection Spotlight
        _headlightSpot = new SpotLight3D
        {
            Name = "HeadlightSpot",
            Position = new Vector3(0, 0.42f, 1.40f),
            RotationDegrees = new Vector3(-8.0f, 180f, 0), // Forward is +Z on the cab.
            SpotRange = 26.0f,
            SpotAngle = 38.0f,
            LightColor = new Color(0.92f, 0.97f, 1.0f),
            LightEnergy = 1.85f,
            ShadowEnabled = false
        };
        AddChild(_headlightSpot);

        // Neon Chassis Underglow
        _underglow = new OmniLight3D
        {
            Name = "NeonUnderglow",
            Position = new Vector3(0, 0.14f, 0),
            OmniRange = 4.2f,
            LightColor = new Color(0.0f, 0.92f, 1.0f),
            LightEnergy = 1.25f,
            ShadowEnabled = false
        };
        AddChild(_underglow);

        // Drift Spark Particles
        _driftSparks = new MeshInstance3D[4];
        _driftSparkMaterial = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.85f, 0.1f),
            EmissionEnergyMultiplier = 3.0f,
            AlbedoColor = new Color(1.0f, 0.85f, 0.1f, 0.0f)
        };
        var driftSparkMesh = new SphereMesh { Radius = 0.08f, Height = 0.16f, RadialSegments = 12, Rings = 6 };
        for (int i = 0; i < 4; i++)
        {
            var spark = new MeshInstance3D
            {
                Name = $"DriftSpark{i}",
                Mesh = driftSparkMesh,
                MaterialOverride = _driftSparkMaterial,
                Position = new Vector3((i % 2 == 0 ? -0.48f : 0.48f), 0.05f, -0.85f),
                Visible = false
            };
            AddChild(spark);
            _driftSparks[i] = spark;
        }
    }

    private static ArrayMesh BuildJets()
    {
        using var builder = new SurfaceTool();
        builder.Begin(Mesh.PrimitiveType.Triangles);
        builder.SetMaterial(new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            VertexColorUseAsAlbedo = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        });
        foreach (float x in new[] { -0.41f, 0.41f })
        {
            // Two nested tapered fans. The core ends before the violet tip.
            for (int layer = 0; layer < 2; ++layer)
            {
                float radius = layer == 0 ? 0.105f : 0.064f;
                var hot = layer == 0 ? new Color(0.03f, 0.66f, 1f) : new Color(0.95f, 1f, 1f);
                for (int i = 0; i < 4; ++i)
                {
                    builder.SetColor(hot);
                    for (int j = i; j <= i + 1; ++j)
                    {
                        float angle = j * Mathf.Pi * 0.5f;
                        builder.AddVertex(new Vector3(x + radius * Mathf.Cos(angle), radius * Mathf.Sin(angle), 0));
                    }
                    builder.SetColor(layer == 0 ? new Color(0.8f, 0.04f, 1f, 0f) : new Color(0.04f, 0.86f, 1f, 0.4f));
                    builder.AddVertex(new Vector3(x, 0f, layer == 0 ? -1.3f : -0.55f));
                }
            }
        }
        return builder.Commit();
    }

    private void OnNitrous() => _nitrousSeconds = 0.48f;

    public override void _ExitTree()
    {
        if (IsInstanceValid(_kart)) _kart.NitrousFired -= OnNitrous;
        SetProcess(false);
    }

    private void ApplyLightBudget()
    {
        if (_lightBudgetApplied || _kart == null || !GodotObject.IsInstanceValid(_kart) || _headlightSpot == null || _underglow == null)
            return;

        // Every kart carried a realtime spot plus an omni. AI rivals keep their emissive
        // lenses and skip the clustered lights, which is where a full grid adds up.
        bool realtime = !_kart.IsAI;
        _headlightSpot.Visible = realtime;
        _underglow.Visible = realtime;
        if (!realtime)
        {
            // The base kart scene also has a pair of long-range spots.
            // The emissive headlamp lenses already identify approaching AI.
            foreach (string name in new[] { "HeadlightLeft", "HeadlightRight" })
                if (GetParent().GetNodeOrNull<SpotLight3D>(name) is { } spot)
                    spot.Visible = false;
        }
        _lightBudgetApplied = true;
    }

    public override void _Process(double delta)
    {
        ApplyLightBudget();
        using var perf = PerfProbe.Measure(PerfHotspot.DrivingVfxProcess);
        if (_kart == null || !GodotObject.IsInstanceValid(_kart)) return;

        bool crownVictoria = _kart.VehicleOption == 5;
        bool neonCab = _kart.VehicleOption == 0;
        if (_lastVehicleOption != _kart.VehicleOption)
        {
            _lastVehicleOption = _kart.VehicleOption;
            _lastBraking = null;
            // Neon has baked running lights. Crown manages its own lamps.
            foreach (MeshInstance3D lamp in _headLamps) lamp.Visible = !crownVictoria && !neonCab;
            for (int i = 0; i < _brakeLamps.Length; i++)
            {
                float side = i == 0 ? -1f : 1f;
                _brakeLamps[i].Position = neonCab
                    ? new Vector3(side * 0.37f, 0.36f, -1.39f)
                    : new Vector3(side * 0.45f, 0.42f, -1.48f);
            }
            _headlightSpot.Position = crownVictoria ? new Vector3(0, 0.165f, 1.32f) : new Vector3(0, 0.42f, 1.40f);
            _underglow.Visible = !crownVictoria && !_kart.IsAI;
        }

        float dt = (float)delta;
        float speed = _kart.LinearVelocity.Length();
        float speedRatio = Mathf.Clamp(speed / Mathf.Max(1.0f, _kart.MaxForwardSpeed), 0.0f, 1.0f);
        float drift = _kart.DriftAmount;

        // Speed/Drift Streaks
        float intensity = Mathf.Clamp((speed - 7.0f) / 14.0f, 0.0f, 1.0f) * Mathf.Lerp(0.25f, 1.0f, drift);
        bool streaking = intensity > 0.04f;
        if (streaking)
        {
            Color c = drift > 0.45f
                ? new Color(1.0f, 0.08f, 0.52f, intensity * 0.78f)
                : new Color(0.0f, 0.9f, 1.0f, intensity * 0.58f);
            _streakMaterial.AlbedoColor = c;
            _streakMaterial.Emission = new Color(c.R, c.G, c.B) * (0.7f + intensity);
        }
        for (int i = 0; i < _streaks.Length; i++)
        {
            bool visible = streaking && (!crownVictoria || i >= 2);
            _streaks[i].Visible = visible;
            if (!visible) continue;
            if (i >= 2)
                _streaks[i].Position = crownVictoria
                    ? new Vector3(i == 2 ? -.425f : .425f, -.185f, -.69f - intensity * 2.1f)
                    : new Vector3(i == 2 ? -.48f : .48f, .06f, -.27f);
            _streaks[i].Scale = new Vector3(1, 1, Mathf.Lerp(0.35f, 4.2f, intensity));
        }

        _nitrousSeconds = Mathf.Max(0f, _nitrousSeconds - dt);
        bool boosting = EndlessRoadMode.Instance?.IsBoostingFor(_kart) == true;
        bool showFlame = !crownVictoria && (boosting || _nitrousSeconds > 0f);
        _exhaust.Visible = showFlame;
        if (showFlame)
        {
            float length = boosting ? 0.65f + 0.55f * speedRatio : Mathf.Min(1f, _nitrousSeconds * 5f);
            _exhaust.Scale = new Vector3(1f, 1f, length);
        }

        // Braking lamps
        bool braking = _kart.CurrentDriftPhase != Kart.DriftPhase.None || (speed > 2.0f && _kart.BrakeInputActive);
        if (_lastBraking != braking)
        {
            _lastBraking = braking;
            foreach (MeshInstance3D lamp in _brakeLamps)
                lamp.Visible = !crownVictoria && (!neonCab || braking);
            _brakeMaterial.EmissionEnergyMultiplier = braking ? 3.2f : 0.45f;
            _brakeMaterial.AlbedoColor = braking ? new Color(1f, 0.03f, 0.05f) : new Color(0.22f, 0.01f, 0.02f);
        }

        // Drift Sparks & Tire Friction Particles
        bool isDrifting = drift > 0.2f && speed > 5.0f;
        _sparkTimer += dt * 35.0f;
        if (isDrifting)
        {
            float chargeRatio = _kart.DriftMaxChargeTime > 0.001f ? _kart.DriftCharge / _kart.DriftMaxChargeTime : 0.0f;
            Color sparkColor = chargeRatio >= 0.75f
                ? new Color(1.0f, 0.95f, 0.2f) // Tier 3 Gold/Yellow
                : chargeRatio >= 0.35f
                    ? new Color(1.0f, 0.15f, 0.65f) // Tier 2 Hot Pink
                    : new Color(0.0f, 0.85f, 1.0f);  // Tier 1 Cyan
            _driftSparkMaterial.AlbedoColor = new Color(sparkColor.R, sparkColor.G, sparkColor.B, 0.85f);
            _driftSparkMaterial.Emission = sparkColor * 2.5f;
        }

        for (int i = 0; i < _driftSparks.Length; i++)
        {
            _driftSparks[i].Visible = isDrifting;
            if (isDrifting)
            {
                float jitterX = Mathf.Sin(_sparkTimer + i * 1.7f) * 0.12f;
                float jitterY = Mathf.Abs(Mathf.Cos(_sparkTimer * 1.3f + i)) * 0.14f;
                float jitterZ = -0.85f - Mathf.Abs(Mathf.Sin(_sparkTimer * 0.9f + i)) * 0.45f;
                float baseWheelX = (i % 2 == 0 ? -0.48f : 0.48f);
                _driftSparks[i].Position = new Vector3(baseWheelX + jitterX, (crownVictoria ? -.19f : .05f) + jitterY, jitterZ);
            }
        }

        // Dynamic Underglow & Headlight modulation
        if (!crownVictoria && !_kart.IsAI)
        {
            Color underColor = drift > 0.35f ? new Color(1.0f, 0.05f, 0.6f) : new Color(0.0f, 0.9f, 1.0f);
            _underglow.LightColor = underColor;
            _underglow.LightEnergy = 1.0f + speedRatio * 0.6f;
        }
    }
}
