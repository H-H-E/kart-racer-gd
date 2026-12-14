using Godot;
using System.Collections.Generic;

/// <summary>
/// Collision-free, camera-parallax skyline used to extend the playable city beyond its road grid.
/// Three seeded depth bands (far/mid/near) with instanced window rhythm, pulsing crown
/// beacons, and a small drifting hover-traffic ring. No physics bodies, no per-frame
/// allocations; all variation derives from SkylineSeed so layouts are stable.
/// </summary>
public partial class DistantSkyline : Node3D
{
    [Export] public int TowersPerBand { get; set; } = 34;
    [Export] public int SkylineSeed { get; set; } = 7;
    [Export] public float FarParallax { get; set; } = 0.07f;
    [Export] public float MidParallax { get; set; } = 0.11f;
    [Export] public float NearParallax { get; set; } = 0.16f;
    [Export] public float BeaconPulseSpeed { get; set; } = 1.6f;
    [Export] public int HoverTrafficCount { get; set; } = 24;

    private Camera3D _camera;
    private Node3D _farBand;
    private Node3D _midBand;
    private Node3D _nearBand;
    private Node3D _trafficBand;
    private Node3D _highway;
    private const float SectionLength = 640f;
    // The camera looks along +Z. Negative X is the sunlit side of the road.
    private const float BayStart = 100f;
    private const float BayEnd = 320f;
    private enum BuildingStyle { Hotel, DecoTower, GlassTower, Terrace }
    private readonly record struct FacadeInstance(Transform3D Transform, Color Design);
    private Shader _facade;
    private int _towerCount;
    private float _elapsed;
    private StandardMaterial3D _farCrownMat;
    private StandardMaterial3D _midCrownMat;
    private StandardMaterial3D _nearCrownMat;
    private float _farCrownBase = 1.8f;
    private float _midCrownBase = 1.8f;
    private float _nearCrownBase = 1.8f;
    private MultiMesh _trafficMesh;
    private float[] _trafficTransforms;
    private float[] _trafficAngle = System.Array.Empty<float>();
    private float[] _trafficRadius = System.Array.Empty<float>();
    private float[] _trafficHeight = System.Array.Empty<float>();
    private float[] _trafficSpeed = System.Array.Empty<float>();

    public override void _Ready()
    {
        PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        _facade = GD.Load<Shader>("res://assets/shader/night_facade.gdshader");
        _camera = GetViewport().GetCamera3D();

        _farBand = new Node3D { Name = "FarSkyline" };
        _midBand = new Node3D { Name = "MidSkyline" };
        _nearBand = new Node3D { Name = "NearSkyline" };
        _trafficBand = new Node3D { Name = "SkylineTraffic" };
        AddChild(_farBand);
        AddChild(_midBand);
        AddChild(_nearBand);
        AddChild(_trafficBand);

        BuildHorizon();
        _farCrownMat = BuildBand(_farBand, 214f, new Color(0.045f, 0.025f, 0.11f, 0.52f), new Color(0.14f, 0.65f, 1f, 0.75f), SkylineSeed + 11, 54f);
        _midCrownMat = BuildBand(_midBand, 186f, new Color(0.06f, 0.022f, 0.12f, 0.64f), new Color(1f, 0.62f, 0.12f, 0.85f), SkylineSeed + 23, 62f);
        _nearCrownMat = BuildBand(_nearBand, 158f, new Color(0.085f, 0.02f, 0.14f, 0.76f), new Color(1f, 0.1f, 0.57f, 0.92f), SkylineSeed + 37, 70f);
        _farCrownBase = _farCrownMat != null ? _farCrownMat.EmissionEnergyMultiplier : 1.8f;
        _midCrownBase = _midCrownMat != null ? _midCrownMat.EmissionEnergyMultiplier : 1.8f;
        _nearCrownBase = _nearCrownMat != null ? _nearCrownMat.EmissionEnergyMultiplier : 1.8f;
        BuildHoverTraffic();
        BuildCityPalms();
    }

    public void SetHighway(bool active)
    {
        if (active && _highway == null)
        {
            _highway = new Node3D { Name = "ExpresswayDistrict", TopLevel = true };
            AddChild(_highway);
            var random = new RandomNumberGenerator { Seed = (ulong)(SkylineSeed + 170) };
            var towers = new List<FacadeInstance>(420);
            // Each side runs through shorter hotels and taller blocks in
            // different sequences, copied into three seamless repeats.
            for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < 32; i++)
            {
                float width = random.RandfRange(8f, 16f);
                float depth = random.RandfRange(8f, 15f);
                float x = side * random.RandfRange(27f, 86f);
                float z = (i + 0.5f) * (SectionLength / 32f);
                int block = (i / 4 + (side > 0 ? 3 : 0)) % 8;
                BuildingStyle style = (BuildingStyle)((block + random.RandiRange(0, 2)) % 4);
                float height = style == BuildingStyle.Hotel ? random.RandfRange(6f, 13f) : random.RandfRange(14f, 33f);
                float palette = random.Randf();
                float windows = random.Randf();
                // Consume the same sequence even for the open lots. The other
                // side and the adjoining blocks keep their seeded silhouettes.
                if (side < 0 && z > BayStart && z < BayEnd)
                    continue;
                bool promenade = side > 0
                    ? z > BayStart - 40f && z < BayEnd
                    : z > BayStart - 60f && z < BayEnd + 60f;
                if (promenade)
                {
                    // Low pastel hotels punctuated by stepped corner towers.
                    // Recess the taller lots to reveal the next marquee.
                    bool corner = i % 4 == 0;
                    style = corner ? BuildingStyle.DecoTower : BuildingStyle.Hotel;
                    x = side * ((corner ? 36f : 24f) + windows * 6f);
                    height = corner ? 20f + palette * 7f : 6.5f + palette * 5f;
                    depth = 16f + 2f * windows;
                    palette = (i % 3) * 0.40f + 0.13f;
                }
                for (int tile = -1; tile <= 1; tile++)
                {
                    var lot = new Vector3(x, -1f, z + tile * SectionLength);
                    AddBuilding(towers, lot,
                        new Vector3(width, height, depth), style, palette, windows, profile: true);
                    if (promenade && style == BuildingStyle.Hotel)
                    {
                        // Vertical fluting distinguishes the projecting hotel fin.
                        var blade = lot + new Vector3(-side * width * .5f, 0f, -depth * .31f);
                        towers.Add(BoxInstance(blade, new Vector3(1.2f, height + 1.4f, 1.6f),
                            new Color(palette, 1f / 3f, windows, 0.75f)));
                    }
                }
            }
            AddWaterfront(towers);
            AddInstancedBand(_highway, "ExpresswayTowers", towers, Facade(new Color("191535"), new Color("44cde2")),
                new Aabb(new Vector3(-140, -2, -SectionLength), new Vector3(236, 40, 3 * SectionLength)));

            var palms = new List<Transform3D>(144);
            var palmRng = new RandomNumberGenerator { Seed = (ulong)(SkylineSeed + 313) };
            // Line the expressway shoulder-to-building promenade with rhythmic palm clusters
            // so fronds silhouette against the sunset and neon facades without crowding lanes.
            for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < 22; i++)
            {
                float z = (i + 0.5f) * (SectionLength / 22f) + palmRng.RandfRange(-4.5f, 4.5f);
                float x = side * palmRng.RandfRange(12.2f, 20.5f);
                float heightScale = palmRng.RandfRange(0.82f, 1.38f);
                float widthScale = heightScale * palmRng.RandfRange(0.9f, 1.15f);
                float yaw = palmRng.RandfRange(0f, Mathf.Tau);
                float lean = palmRng.RandfRange(-0.11f, 0.11f);
                if (side < 0 && z > BayStart && z < BayEnd)
                {
                    // Pairs at the ends, an open view across the middle.
                    // Keep trunks on the narrow seawall, clear of the rail.
                    int slot = i - 3;
                    z = BayStart + 8f + (slot / 2) * 64f + (slot % 2) * 7f;
                    x = -12.6f - (slot % 2) * 1.8f;
                    if (slot % 2 == 0) heightScale *= 0.77f;
                }
                var basis = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Forward, lean) * Basis.FromScale(new Vector3(widthScale, heightScale, widthScale));
                for (int tile = -1; tile <= 1; tile++)
                    palms.Add(new Transform3D(basis, new Vector3(x, -0.35f, z + tile * SectionLength)));
            }
            AddPalmBand(_highway, "ExpresswayPalms", palms,
                new Aabb(new Vector3(-30, -2, -SectionLength), new Vector3(60, 22, 3 * SectionLength)));
        }
        if (_highway != null) _highway.Visible = active;
    }

    private static void AddWaterfront(List<FacadeInstance> instances)
    {
        // Use the same opaque box batch as the hotels. Custom alpha 0.5
        // selects the water finish. No reflection camera or moving lights.
        float length = BayEnd - BayStart;
        for (int tile = -1; tile <= 1; tile++)
        {
            float center = BayStart + length * 0.5f + tile * SectionLength;
            instances.Add(BoxInstance(new Vector3(-75, -0.9f, center),
                new Vector3(120f, 1f, length), new Color(0, 0, 0, 0.5f)));
            instances.Add(BoxInstance(new Vector3(-12.5f, -0.7f, center),
                new Vector3(5f, 0.88f, length), new Color(0.65f, 1f, 0.24f, 0f)));
            // Low moored boats, with a clear gap between each silhouette.
            // Keep them beyond the quay and below the horizon at chase height.
            AddLaunch(instances, new Vector3(-27f, 0.1f, center - 43f), 1.0f, false);
            AddLaunch(instances, new Vector3(-40f, 0.1f, center + 18f), 1.25f, true);
            AddLaunch(instances, new Vector3(-24f, 0.1f, center + 73f), 0.83f, true);
        }
    }

    private static void AddLaunch(List<FacadeInstance> instances, Vector3 waterline, float scale, bool reverse)
    {
        // Alpha 0.25 uses the RGB channels as solid paint in the facade batch.
        var ivory = new Color(0.92f, 0.76f, 0.62f, 0.25f);
        var glass = new Color(0.025f, 0.10f, 0.24f, 0.25f);
        var stripe = reverse ? new Color(0.95f, 0.09f, 0.22f, 0.25f) : new Color(0.05f, 0.86f, 0.94f, 0.25f);
        var hull = new Transform3D(reverse ? new Basis(Vector3.Up, Mathf.Pi) : Basis.Identity, waterline);
        void Deck(float y, float z, Vector3 size, Color tint)
        {
            var part = BoxInstance(new Vector3(0f, y, z) * scale, size * scale, tint);
            instances.Add(new FacadeInstance(hull * part.Transform, part.Design));
        }
        Deck(-0.3f, 0, new Vector3(3.3f, 0.92f, 10.8f), ivory);
        Deck(0.42f, 0, new Vector3(3.36f, 0.22f, 10.85f), stripe);
        Deck(0.64f, 0.2f, new Vector3(3.55f, 0.23f, 11.7f), ivory);
        Deck(0.87f, -0.6f, new Vector3(2.65f, 0.83f, 4.4f), glass);
        Deck(1.7f, -0.8f, new Vector3(2.8f, 0.18f, 4.75f), ivory);
        Deck(1.88f, -2f, new Vector3(0.11f, 1.4f, 0.11f), ivory);
    }

    private void BuildHorizon()
    {
        // One opaque batch behind all three parallax layers. Keep a corridor
        // wider than the roadway open even at the far end of the draw range.
        var random = new RandomNumberGenerator { Seed = (ulong)(SkylineSeed + 201) };
        var blocks = new List<FacadeInstance>(192);
        for (int i = 0; i < 192; ++i)
        {
            float angle = Mathf.Tau * i / 192f;
            float radius = random.RandfRange(398f, 482f);
            float x = Mathf.Sin(angle) * radius;
            if (Mathf.Abs(x) < 25f) continue;
            float height = random.RandfRange(12f, 47f);
            float width = random.RandfRange(10f, 23f);
            AddBuilding(blocks, new Vector3(x, -2f, Mathf.Cos(angle) * radius),
                new Vector3(width, height, 14f), (BuildingStyle)(i % 4), i % 13 / 13f, i % 17 / 17f, profile: false);
        }
        _towerCount += blocks.Count;
        AddInstancedBand(_farBand, "Horizon", blocks, Facade(new Color("672a66"), new Color("ff957d")),
            new Aabb(new Vector3(-500, -3, -500), new Vector3(1000, 55, 1000)));
    }

    private ShaderMaterial Facade(Color baseColor, Color accent)
    {
        var material = new ShaderMaterial { Shader = _facade };
        material.SetShaderParameter("base_tint", new Vector3(baseColor.R, baseColor.G, baseColor.B));
        material.SetShaderParameter("accent", new Vector3(accent.R, accent.G, accent.B));
        return material;
    }

    public override void _Process(double delta)
    {
        if (!IsInstanceValid(_camera))
            _camera = GetViewport()?.GetCamera3D();

        if (!IsInstanceValid(_camera))
            return;

        _elapsed += (float)delta;
        Vector3 cameraPlanar = _camera.GlobalPosition;
        cameraPlanar.Y = 0f;
        if (_highway != null && _highway.Visible)
        {
            // Keep the horizon beyond the road for arbitrarily long runs.
            _highway.Position = Vector3.Back * (Mathf.Floor(cameraPlanar.Z / SectionLength) * SectionLength);
            Position = Vector3.Back * cameraPlanar.Z;
            cameraPlanar.Z = 0f;
        }
        else if (Position != Vector3.Zero)
            Position = Vector3.Zero;
        _farBand.Position = cameraPlanar * FarParallax;
        _midBand.Position = cameraPlanar * MidParallax;
        _nearBand.Position = cameraPlanar * NearParallax;
        _trafficBand.Position = cameraPlanar * MidParallax;
        PulseCrowns();
        DriftTraffic((float)delta);
    }

    public int GetTowerCount() => _towerCount;

    private StandardMaterial3D BuildBand(Node3D band, float radius, Color bodyColor, Color crownColor, int seed, float maxHeight)
    {
        var random = new RandomNumberGenerator { Seed = (ulong)seed };
        var bodyMaterial = Facade(bodyColor, crownColor);
        var crownMaterial = new StandardMaterial3D
        {
            AlbedoColor = crownColor,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            Emission = crownColor,
            EmissionEnergyMultiplier = 1.8f
        };

        var towerTransforms = new List<FacadeInstance>(TowersPerBand * 2);
        var crownTransforms = new List<FacadeInstance>(TowersPerBand / 3 + 1);

        for (int index = 0; index < TowersPerBand; index++)
        {
            bool alongX = index % 2 == 0;
            float side = index % 4 < 2 ? -1f : 1f;
            float span = Mathf.Lerp(-radius, radius, random.Randf());
            // Leave the vanishing point clear of opaque skyline geometry.
            if (alongX && Mathf.Abs(span) < 26f)
                span = Mathf.Sign(span) * (26f + Mathf.Abs(span));
            float depth = radius + random.RandfRange(-16f, 16f);
            Vector3 position = alongX ? new Vector3(span, 0f, side * depth) : new Vector3(side * depth, 0f, span);
            float height = random.RandfRange(20f, maxHeight);
            float width = random.RandfRange(5f, 12f);
            float depthSize = random.RandfRange(5f, 12f);

            BuildingStyle style = (BuildingStyle)((index / 3 + seed) % 4);
            AddBuilding(towerTransforms, position, new Vector3(width, height, depthSize), style,
                index % 17 / 17f, (index * 7) % 19 / 19f, profile: true);
            _towerCount++;

            if (index % 3 == 0)
            {
                float crownWidth = style == BuildingStyle.DecoTower ? 0.44f : 0.72f;
                crownTransforms.Add(BoxInstance(position + Vector3.Up * height,
                    new Vector3(width * crownWidth, 0.7f, depthSize * crownWidth), Colors.White));
            }
        }

        // A band used to be one mesh node per tower and crown. The instance transforms
        // below describe the same boxes, so only the draw submission count changes.
        float extent = radius + 23f;
        var bandBounds = new Aabb(new Vector3(-extent, 0f, -extent), new Vector3(extent * 2f, 90f, extent * 2f));

        AddInstancedBand(band, "SkylineTowers", towerTransforms, bodyMaterial, bandBounds);
        AddInstancedBand(band, "SkylineCrowns", crownTransforms, crownMaterial, bandBounds);
        return crownMaterial;
    }

    private static FacadeInstance BoxInstance(Vector3 ground, Vector3 size, Color design)
    {
        return new FacadeInstance(new Transform3D(Basis.FromScale(size), ground + Vector3.Up * (size.Y * 0.5f)), design);
    }

    private static void AddBuilding(List<FacadeInstance> instances, Vector3 ground, Vector3 size,
        BuildingStyle style, float palette, float windows, bool profile)
    {
        // Color channels are per-instance shader data, not material overrides.
        var design = new Color(palette, (float)style / 3f, windows, 0);
        bool hasSetbacks = style is BuildingStyle.DecoTower or BuildingStyle.Terrace;
        float mainHeight = profile && hasSetbacks ? 0.79f : 1f;
        instances.Add(BoxInstance(ground, new Vector3(size.X, mainHeight * size.Y, size.Z), design));
        if (!profile)
            return;

        if (style == BuildingStyle.DecoTower)
        {
            Vector3 roof = ground + Vector3.Up * (mainHeight * size.Y);
            instances.Add(BoxInstance(roof, new Vector3(size.X * 0.70f, size.Y * 0.12f, size.Z * 0.75f), design));
            instances.Add(BoxInstance(roof + Vector3.Up * (size.Y * 0.12f),
                new Vector3(size.X * 0.39f, size.Y * 0.09f, size.Z * 0.51f), new Color(palette, design.G, windows, 1f)));
        }
        else if (style == BuildingStyle.Terrace)
        {
            instances.Add(BoxInstance(ground + Vector3.Up * (mainHeight * size.Y),
                new Vector3(size.X * 0.74f, size.Y * 0.21f, size.Z * 0.64f), design));
        }
        else if (style == BuildingStyle.Hotel)
        {
            instances.Add(BoxInstance(ground + Vector3.Up * Mathf.Min(2.6f, size.Y * 0.25f),
                new Vector3(size.X * 1.055f, 0.25f, size.Z * 1.055f), new Color(palette, design.G, windows, 1f)));
        }
    }

    private void PulseCrowns()
    {
        if (BeaconPulseSpeed <= 0f)
            return;
        float t = _elapsed * BeaconPulseSpeed;
        if (IsInstanceValid(_farBand) && _farCrownMat != null)
            _farCrownMat.EmissionEnergyMultiplier = _farCrownBase * (0.86f + 0.14f * Mathf.Sin(t));
        if (IsInstanceValid(_midBand) && _midCrownMat != null)
            _midCrownMat.EmissionEnergyMultiplier = _midCrownBase * (0.86f + 0.14f * Mathf.Sin(t * 1.13f + 2.1f));
        if (IsInstanceValid(_nearBand) && _nearCrownMat != null)
            _nearCrownMat.EmissionEnergyMultiplier = _nearCrownBase * (0.86f + 0.14f * Mathf.Sin(t * 0.87f + 4.2f));
    }

    private void BuildHoverTraffic()
    {
        int count = Mathf.Max(0, HoverTrafficCount);
        _trafficAngle = new float[count];
        _trafficRadius = new float[count];
        _trafficHeight = new float[count];
        _trafficSpeed = new float[count];
        _trafficTransforms = new float[count * 12];
        if (count == 0)
        {
            _trafficMesh = null;
            return;
        }
        var random = new RandomNumberGenerator { Seed = (ulong)(SkylineSeed + 99) };
        for (int i = 0; i < count; i++)
        {
            _trafficAngle[i] = random.RandfRange(0f, Mathf.Tau);
            _trafficRadius[i] = random.RandfRange(112f, 168f);
            _trafficHeight[i] = random.RandfRange(24f, 54f);
            float dir = i % 2 == 0 ? 1f : -1f;
            _trafficSpeed[i] = dir * random.RandfRange(0.014f, 0.042f);
            // Static scale on the diagonal, animated position in the last column.
            int offset = i * 12;
            float s = random.RandfRange(0.9f, 2.2f);
            _trafficTransforms[offset] = s * 2.2f;
            _trafficTransforms[offset + 5] = s * 0.5f;
            _trafficTransforms[offset + 10] = s * 0.8f;
        }
        var trafficMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.62f, 0.96f, 1f),
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            EmissionEnabled = true,
            Emission = new Color(0.1f, 0.8f, 1f),
            EmissionEnergyMultiplier = 2.2f
        };
        _trafficMesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = count,
            Mesh = new BoxMesh { Size = Vector3.One },
            CustomAabb = new Aabb(new Vector3(-190f, 0f, -190f), new Vector3(380f, 80f, 380f))
        };
        DriftTraffic(0f);
        _trafficBand.AddChild(new MultiMeshInstance3D
        {
            Name = "SkylineHoverTraffic",
            Multimesh = _trafficMesh,
            MaterialOverride = trafficMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off
        });
    }

    private void DriftTraffic(float dt)
    {
        if (_trafficMesh == null || _trafficAngle.Length == 0)
            return;
        for (int i = 0; i < _trafficAngle.Length; i++)
        {
            _trafficAngle[i] += _trafficSpeed[i] * dt;
            if (_trafficAngle[i] > Mathf.Tau)
                _trafficAngle[i] -= Mathf.Tau;
            else if (_trafficAngle[i] < 0f)
                _trafficAngle[i] += Mathf.Tau;
            float bob = dt == 0f ? 0f : Mathf.Sin(_elapsed * 0.7f + i * 1.7f) * 1.5f;
            int offset = i * 12;
            _trafficTransforms[offset + 3] = Mathf.Cos(_trafficAngle[i]) * _trafficRadius[i];
            _trafficTransforms[offset + 7] = _trafficHeight[i] + bob;
            _trafficTransforms[offset + 11] = Mathf.Sin(_trafficAngle[i]) * _trafficRadius[i];
        }
        _trafficMesh.Buffer = _trafficTransforms;
    }

    private static void AddInstancedBand(Node3D band, string name, List<FacadeInstance> instances, Material material, Aabb bounds)
    {
        if (instances.Count == 0)
            return;

        bool useDesign = material is ShaderMaterial;
        var multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = useDesign,
            InstanceCount = instances.Count,
            Mesh = new BoxMesh { Size = Vector3.One },
            CustomAabb = bounds
        };

        for (int index = 0; index < instances.Count; index++)
        {
            multimesh.SetInstanceTransform(index, instances[index].Transform);
            if (useDesign)
                multimesh.SetInstanceCustomData(index, instances[index].Design);
        }

        band.AddChild(new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = multimesh,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private void BuildCityPalms()
    {
        var palms = new List<Transform3D>(48);
        var palmRng = new RandomNumberGenerator { Seed = (ulong)(SkylineSeed + 419) };
        for (int i = 0; i < 44; i++)
        {
            float angle = Mathf.Tau * i / 44f + palmRng.RandfRange(-0.04f, 0.04f);
            float radius = palmRng.RandfRange(128f, 152f);
            float x = Mathf.Sin(angle) * radius;
            float z = Mathf.Cos(angle) * radius;
            float heightScale = palmRng.RandfRange(0.95f, 1.55f);
            float widthScale = heightScale * palmRng.RandfRange(0.9f, 1.12f);
            float yaw = palmRng.RandfRange(0f, Mathf.Tau);
            float lean = palmRng.RandfRange(-0.12f, 0.12f);
            var basis = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Forward, lean) * Basis.FromScale(new Vector3(widthScale, heightScale, widthScale));
            palms.Add(new Transform3D(basis, new Vector3(x, -0.5f, z)));
        }
        AddPalmBand(_nearBand, "NearSkylinePalms", palms,
            new Aabb(new Vector3(-165f, -2f, -165f), new Vector3(330f, 24f, 330f)));
    }

    private static ArrayMesh _palmMesh;
    private static StandardMaterial3D _palmTrunkMaterial;
    private static StandardMaterial3D _palmFrondMaterial;

    private static void EnsurePalmAssets()
    {
        if (_palmMesh != null)
            return;

        _palmTrunkMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.055f, 0.024f, 0.075f),
            Roughness = 0.85f,
            EmissionEnabled = true,
            Emission = new Color(0.16f, 0.045f, 0.14f),
            EmissionEnergyMultiplier = 0.25f
        };

        _palmFrondMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.025f, 0.022f, 0.065f),
            Roughness = 0.72f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            EmissionEnabled = true,
            Emission = new Color(0.05f, 0.12f, 0.18f),
            EmissionEnergyMultiplier = 0.2f
        };

        var mesh = new ArrayMesh();

        // Surface 0: curved, segmented palm trunk
        var trunkSt = new SurfaceTool();
        trunkSt.Begin(Mesh.PrimitiveType.Triangles);
        const int trunkSegments = 7;
        const int trunkSides = 5;
        const float trunkHeight = 7.4f;
        for (int seg = 0; seg < trunkSegments; seg++)
        {
            float t0 = (float)seg / trunkSegments;
            float t1 = (float)(seg + 1) / trunkSegments;
            Vector3 c0 = new Vector3(Mathf.Sin(t0 * 1.15f) * 0.42f, t0 * trunkHeight, t0 * 0.22f);
            Vector3 c1 = new Vector3(Mathf.Sin(t1 * 1.15f) * 0.42f, t1 * trunkHeight, t1 * 0.22f);
            float r0 = Mathf.Lerp(0.28f, 0.12f, t0);
            float r1 = Mathf.Lerp(0.28f, 0.12f, t1);
            for (int side = 0; side < trunkSides; side++)
            {
                float a0 = Mathf.Tau * side / trunkSides;
                float a1 = Mathf.Tau * (side + 1) / trunkSides;
                Vector3 p00 = c0 + new Vector3(Mathf.Cos(a0) * r0, 0f, Mathf.Sin(a0) * r0);
                Vector3 p01 = c0 + new Vector3(Mathf.Cos(a1) * r0, 0f, Mathf.Sin(a1) * r0);
                Vector3 p10 = c1 + new Vector3(Mathf.Cos(a0) * r1, 0f, Mathf.Sin(a0) * r1);
                Vector3 p11 = c1 + new Vector3(Mathf.Cos(a1) * r1, 0f, Mathf.Sin(a1) * r1);
                Vector3 n0 = new Vector3(Mathf.Cos(a0), 0.1f, Mathf.Sin(a0)).Normalized();
                Vector3 n1 = new Vector3(Mathf.Cos(a1), 0.1f, Mathf.Sin(a1)).Normalized();
                trunkSt.SetNormal(n0); trunkSt.AddVertex(p00);
                trunkSt.SetNormal(n1); trunkSt.AddVertex(p01);
                trunkSt.SetNormal(n1); trunkSt.AddVertex(p11);
                trunkSt.SetNormal(n0); trunkSt.AddVertex(p00);
                trunkSt.SetNormal(n1); trunkSt.AddVertex(p11);
                trunkSt.SetNormal(n0); trunkSt.AddVertex(p10);
            }
        }
        trunkSt.Commit(mesh);
        mesh.SurfaceSetMaterial(0, _palmTrunkMaterial);

        // Surface 1: arching crown of palm fronds
        var frondSt = new SurfaceTool();
        frondSt.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 crownTop = new Vector3(Mathf.Sin(1.15f) * 0.42f, trunkHeight, 0.22f);
        const int frondCount = 9;
        const int frondSteps = 4;
        for (int f = 0; f < frondCount; f++)
        {
            float yaw = Mathf.Tau * f / frondCount + (f % 2 == 0 ? 0.12f : -0.1f);
            float pitchLift = f % 3 == 0 ? 1.15f : 0.72f;
            float length = f % 2 == 0 ? 3.4f : 2.9f;
            Vector3 dir = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw));
            Vector3 side = new Vector3(-dir.Z, 0f, dir.X);

            for (int s = 0; s < frondSteps; s++)
            {
                float u0 = (float)s / frondSteps;
                float u1 = (float)(s + 1) / frondSteps;
                float y0 = pitchLift * u0 - 1.55f * u0 * u0;
                float y1 = pitchLift * u1 - 1.55f * u1 * u1;
                float w0 = Mathf.Sin(Mathf.Clamp(u0, 0.08f, 1f) * Mathf.Pi) * 0.58f + (1f - u0) * 0.12f;
                float w1 = Mathf.Sin(Mathf.Clamp(u1, 0.08f, 1f) * Mathf.Pi) * 0.58f + (1f - u1) * 0.12f;
                float droop0 = 0.18f * w0;
                float droop1 = 0.18f * w1;

                Vector3 c0 = crownTop + dir * (u0 * length) + Vector3.Up * y0;
                Vector3 c1 = crownTop + dir * (u1 * length) + Vector3.Up * y1;

                Vector3 l0 = c0 - side * w0 - Vector3.Up * droop0;
                Vector3 r0 = c0 + side * w0 - Vector3.Up * droop0;
                Vector3 l1 = c1 - side * w1 - Vector3.Up * droop1;
                Vector3 r1 = c1 + side * w1 - Vector3.Up * droop1;

                // Two angled leaflets meeting along the midrib for clean 3D silhouette from any angle
                frondSt.SetNormal((Vector3.Up + side * 0.45f).Normalized());
                frondSt.AddVertex(c0); frondSt.AddVertex(r0); frondSt.AddVertex(r1);
                frondSt.AddVertex(c0); frondSt.AddVertex(r1); frondSt.AddVertex(c1);

                frondSt.SetNormal((Vector3.Up - side * 0.45f).Normalized());
                frondSt.AddVertex(c0); frondSt.AddVertex(l1); frondSt.AddVertex(l0);
                frondSt.AddVertex(c0); frondSt.AddVertex(c1); frondSt.AddVertex(l1);
            }
        }
        frondSt.Commit(mesh);
        mesh.SurfaceSetMaterial(1, _palmFrondMaterial);

        _palmMesh = mesh;
    }

    internal static void AddPalmBand(Node3D band, string name, List<Transform3D> transforms, Aabb bounds)
    {
        if (transforms.Count == 0)
            return;

        EnsurePalmAssets();
        var multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = transforms.Count,
            Mesh = _palmMesh,
            CustomAabb = bounds
        };

        for (int index = 0; index < transforms.Count; index++)
            multimesh.SetInstanceTransform(index, transforms[index]);

        band.AddChild(new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = multimesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off
        });
    }
}
