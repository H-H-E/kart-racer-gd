using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Represents one fixed-length segment of the endless forward road.
/// </summary>
public partial class EndlessRoadChunk : Node3D
{
    public int ChunkIndex { get; set; }
    public float RoadWidth { get; private set; }
    public Vector3 EntryPoint => new(0.0f, 0.0f, ChunkIndex * ChunkLength);
    public Vector3 ExitPoint => new(0.0f, 0.0f, (ChunkIndex + 1) * ChunkLength);
    public float CenterZ => ChunkIndex * ChunkLength + ChunkLength * 0.5f;

    private EndlessRoadSettings _settings;
    private RandomNumberGenerator _rng;
    private StaticBody3D _roadBody;
    private bool _generated;
    private int _roadChildCount;
    private ChunkGeometry _builtGeometry;
    private int _reflectorPhase;
    private readonly List<EndlessRoadTraffic> _recycledTraffic = new();
    private readonly List<EndlessRoadPickup> _pickups = new(2);
    private int _trafficPlaced;

    private float ChunkLength => _settings?.ChunkLength ?? 80.0f;

    public override void _Ready()
    {
        if (_settings == null)
            _settings = EndlessRoadMode.Instance?.Settings ?? new EndlessRoadSettings();
    }

    public void Initialize(EndlessRoadSettings settings, int runSeed)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        RoadWidth = _settings.LaneCount * _settings.LaneWidth;
        int phase = Mathf.PosMod(ChunkIndex, 2);
        // The normal eight-chunk ring always recycles onto the same parity.
        // Keep the road, collision shapes and instance buffers in that case.
        bool reuse = _generated && _builtGeometry == SharedGeometry && phase == _reflectorPhase;
        if (_generated)
            ClearGeneratedNodes(reuse ? _roadChildCount : 0);

        // Derive a per-chunk RNG so layout is deterministic for a given (runSeed, ChunkIndex)
        // no matter when the chunk is streamed in. The cast keeps negative seeds usable.
        var chunkRng = new RandomNumberGenerator();
        chunkRng.Seed = (ulong)(uint)runSeed * 2654435761UL + (ulong)(uint)ChunkIndex * 7919UL;
        _rng = chunkRng;
        if (!reuse)
        {
            _builtGeometry = SharedGeometry;
            _reflectorPhase = phase;
            GenerateRoadMesh();
            _roadChildCount = GetChildCount();
        }
        _trafficPlaced = 0;
        PopulateChunk();
        SetProcess(_pickups.Count > 0);
        // Retain no detached bodies between stream boundaries.
        foreach (var unused in _recycledTraffic)
            unused.Free();
        _recycledTraffic.Clear();
        _generated = true;
    }

    /// <summary>
    /// Clears only generated children so the streamer can reuse a detached chunk without
    /// allocating a new road tree at every stream boundary.
    /// </summary>
    private void ClearGeneratedNodes(int keep = 0)
    {
        _pickups.Clear();
        for (int i = GetChildCount() - 1; i >= keep; --i)
        {
            Node child = GetChild(i);
            if (keep > 0 && !IsInsideTree() && child is EndlessRoadTraffic car && !car.IsQueuedForDeletion())
            {
                RemoveChild(car);
                _recycledTraffic.Add(car);
            }
            else
                child.Free();
        }
        if (keep == 0)
        {
            _roadBody = null;
            _builtGeometry = null;
        }
    }

    public void ReleaseGeneratedContent()
    {
        if (!_generated)
            return;

        ClearGeneratedNodes();
        SetProcess(false);
        _generated = false;
    }

    public static void ReleaseSharedGeometry()
    {
        _sharedGeometry = null;
        _fleet = null;
    }

    private static HighwayFleet _fleet;
    internal static HighwayFleet Fleet => _fleet ??= new HighwayFleet();

    /// <summary>
    /// Chunk meshes, shapes, and materials are identical for a given road size, so they are
    /// built once and shared. A chunk used to allocate nine meshes, three shapes, and a
    /// material per lane, and that churn fired on every stream boundary.
    /// </summary>
    private sealed class ChunkGeometry
    {
        public float RoadWidth;
        public float ChunkLength;
        public int LaneCount;
        public float LaneWidth;
        public BoxShape3D RoadShape;
        public BoxMesh RoadMesh;
        public BoxMesh ShoulderMesh;
        public BoxMesh BarrierMesh;
        public BoxShape3D BarrierShape;
        public ShaderMaterial RoadMaterial;
        public StandardMaterial3D LaneMarkerMaterial;
        public StandardMaterial3D ShoulderMaterial;
        public ShaderMaterial BarrierMaterial;
        public StandardMaterial3D RoadsidePostMaterial;
        public StandardMaterial3D RoadsideReflectorMaterial;
        public PackedScene PickupScene;
        public StandardMaterial3D[] PickupMaterials;
    }

    private static ChunkGeometry _sharedGeometry;

    private ChunkGeometry SharedGeometry
    {
        get
        {
            ChunkGeometry cached = _sharedGeometry;
            if (cached != null &&
                Mathf.IsEqualApprox(cached.RoadWidth, RoadWidth) &&
                Mathf.IsEqualApprox(cached.ChunkLength, _settings.ChunkLength) &&
                cached.LaneCount == _settings.LaneCount &&
                Mathf.IsEqualApprox(cached.LaneWidth, _settings.LaneWidth))
            {
                return cached;
            }

            const float shoulderWidth = 1.25f;
            const float barrierHeight = 0.9f;
            const float barrierWidth = 0.35f;
            float roadWidth = RoadWidth;
            float chunkLength = _settings.ChunkLength;

            var geometry = new ChunkGeometry
            {
                RoadWidth = roadWidth,
                ChunkLength = chunkLength,
                LaneCount = _settings.LaneCount,
                LaneWidth = _settings.LaneWidth,
                RoadShape = new BoxShape3D { Size = new Vector3(roadWidth, 0.5f, chunkLength) },
                RoadMesh = new BoxMesh { Size = new Vector3(roadWidth, 0.05f, chunkLength) },
                ShoulderMesh = new BoxMesh { Size = new Vector3(shoulderWidth, 0.05f, chunkLength) },
                BarrierMesh = new BoxMesh { Size = new Vector3(barrierWidth, barrierHeight, chunkLength) },
                BarrierShape = new BoxShape3D { Size = new Vector3(barrierWidth, barrierHeight, chunkLength) },
                PickupScene = GD.Load<PackedScene>("res://world/endless_road_pickup.tscn"),
                PickupMaterials = new[]
                {
                    EndlessRoadPickup.CreateMaterial(EndlessRoadPickup.PickupKind.Boost),
                    EndlessRoadPickup.CreateMaterial(EndlessRoadPickup.PickupKind.Repair),
                    EndlessRoadPickup.CreateMaterial(EndlessRoadPickup.PickupKind.Score)
                },
                RoadMaterial = new ShaderMaterial
                {
                    Shader = GD.Load<Shader>("res://assets/shader/expressway.gdshader")
                },
                LaneMarkerMaterial = new StandardMaterial3D
                {
                    AlbedoColor = new Color(1.0f, 0.92f, 0.2f),
                    EmissionEnabled = true,
                    Emission = new Color(1.0f, 0.85f, 0.15f) * 0.45f,
                    Roughness = 0.7f
                },
                ShoulderMaterial = new StandardMaterial3D
                {
                    AlbedoColor = new Color(0.08f, 0.09f, 0.14f),
                    Roughness = 0.9f,
                    Metallic = 0.05f
                },
                BarrierMaterial = new ShaderMaterial
                {
                    Shader = GD.Load<Shader>("res://assets/shader/highway_rail.gdshader")
                },
                RoadsidePostMaterial = new StandardMaterial3D
                {
                    AlbedoColor = new Color(0.04f, 0.34f, 0.48f),
                    EmissionEnabled = true,
                    Emission = new Color(0.02f, 0.28f, 0.55f) * 0.75f,
                    Roughness = 0.62f,
                    Metallic = 0.2f
                },
                RoadsideReflectorMaterial = new StandardMaterial3D
                {
                    AlbedoColor = new Color(1.0f, 0.62f, 0.08f),
                    EmissionEnabled = true,
                    Emission = new Color(1.0f, 0.34f, 0.03f) * 0.8f,
                    Roughness = 0.5f,
                    Metallic = 0.1f
                }
            };

            geometry.RoadMaterial.SetShaderParameter("half_width", roadWidth * 0.5f);
            _sharedGeometry = geometry;
            return geometry;
        }
    }
    private void GenerateRoadMesh()
    {
        ChunkGeometry geometry = SharedGeometry;
        _roadBody = new StaticBody3D { Name = "RoadBody" };
        _roadBody.AddChild(new CollisionShape3D
        {
            Shape = geometry.RoadShape,
            Position = new Vector3(0.0f, -0.25f, _settings.ChunkLength * 0.5f)
        });
        AddChild(_roadBody);

        var roadMesh = new MeshInstance3D { Name = "RoadMesh", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        roadMesh.Mesh = geometry.RoadMesh;
        roadMesh.Position = new Vector3(0.0f, -0.025f, _settings.ChunkLength * 0.5f);
        roadMesh.MaterialOverride = geometry.RoadMaterial;
        AddChild(roadMesh);

        GenerateLaneMarkers(geometry);
        GenerateShoulders(geometry);
        GenerateBarriers(geometry);
        GenerateRoadFurniture(geometry);
    }

    private void GenerateLaneMarkers(ChunkGeometry geometry)
    {
        var transforms = new List<Transform3D>();
        const float dashLength = 3.4f;
        const float dashGap = 4.6f;

        for (int lane = 1; lane < _settings.LaneCount; lane++)
        {
            float x = -RoadWidth * 0.5f + lane * _settings.LaneWidth;
            for (float z = dashLength * 0.5f; z < _settings.ChunkLength; z += dashLength + dashGap)
            {
                transforms.Add(new Transform3D(
                    Basis.FromScale(new Vector3(0.18f, 0.02f, dashLength)),
                    new Vector3(x, 0.02f, z)));
            }
        }

        AddInstancedBatch("LaneMarkerBatch", transforms, geometry.LaneMarkerMaterial, geometry.RoadWidth);
    }

    private void GenerateShoulders(ChunkGeometry geometry)
    {
        float shoulderWidth = 1.25f;
        float shoulderY = 0.01f;

        var leftShoulder = new MeshInstance3D { Name = "LeftShoulder", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        leftShoulder.Mesh = geometry.ShoulderMesh;
        leftShoulder.Position = new Vector3(-RoadWidth * 0.5f - shoulderWidth * 0.5f, shoulderY, _settings.ChunkLength * 0.5f);
        leftShoulder.MaterialOverride = geometry.ShoulderMaterial;
        AddChild(leftShoulder);

        var rightShoulder = new MeshInstance3D { Name = "RightShoulder", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        rightShoulder.Mesh = geometry.ShoulderMesh;
        rightShoulder.Position = new Vector3(RoadWidth * 0.5f + shoulderWidth * 0.5f, shoulderY, _settings.ChunkLength * 0.5f);
        rightShoulder.MaterialOverride = geometry.ShoulderMaterial;
        AddChild(rightShoulder);
    }

    private void GenerateBarriers(ChunkGeometry geometry)
    {
        float barrierH = 0.9f;
        float barrierW = 0.35f;
        float leftX = -RoadWidth * 0.5f - 1.25f - barrierW * 0.5f;
        float rightX = RoadWidth * 0.5f + 1.25f + barrierW * 0.5f;
        var left = new MeshInstance3D { Name = "LeftBarrier" };
        left.Mesh = geometry.BarrierMesh;
        left.Position = new Vector3(leftX, barrierH * 0.5f, _settings.ChunkLength * 0.5f);
        left.MaterialOverride = geometry.BarrierMaterial;
        AddChild(left);
        var right = new MeshInstance3D { Name = "RightBarrier" };
        right.Mesh = geometry.BarrierMesh;
        right.Position = new Vector3(rightX, barrierH * 0.5f, _settings.ChunkLength * 0.5f);
        right.MaterialOverride = geometry.BarrierMaterial;
        AddChild(right);
        var lbBody = new StaticBody3D { Name = "LeftBarrierBody", Position = left.Position };
        lbBody.AddChild(new CollisionShape3D { Shape = geometry.BarrierShape });
        AddChild(lbBody);
        var rbBody = new StaticBody3D { Name = "RightBarrierBody", Position = right.Position };
        rbBody.AddChild(new CollisionShape3D { Shape = geometry.BarrierShape });
        AddChild(rbBody);
    }

    /// <summary>
    /// Small, repeated roadside references make forward motion legible in peripheral vision.
    /// They are submitted as two MultiMeshes per chunk, so the visual density does not create
    /// one node or draw call per post.
    /// </summary>
    private void GenerateRoadFurniture(ChunkGeometry geometry)
    {
        var postTransforms = new List<Transform3D>();
        var reflectorTransforms = new List<Transform3D>();
        float halfRoad = RoadWidth * 0.5f;
        const float shoulderWidth = 1.25f;
        const float postSpacing = 12.0f;

        for (float z = 6.0f; z < _settings.ChunkLength; z += postSpacing)
        {
            float phase = Mathf.PosMod(ChunkIndex, 2) == 0 ? 1.0f : -1.0f;
            float postHeight = Mathf.IsEqualApprox(Mathf.PosMod(z, postSpacing * 2.0f), 6.0f) ? 1.55f : 1.2f;
            float leftX = -halfRoad - shoulderWidth * 0.55f;
            float rightX = halfRoad + shoulderWidth * 0.55f;

            postTransforms.Add(new Transform3D(
                Basis.FromScale(new Vector3(0.12f, postHeight, 0.12f)),
                new Vector3(leftX, postHeight * 0.5f, z)));
            postTransforms.Add(new Transform3D(
                Basis.FromScale(new Vector3(0.12f, postHeight, 0.12f)),
                new Vector3(rightX, postHeight * 0.5f, z)));

            float reflectorY = postHeight * 0.72f;
            reflectorTransforms.Add(new Transform3D(
                Basis.FromScale(new Vector3(0.5f, 0.12f, 0.08f)),
                new Vector3(leftX + phase * 0.02f, reflectorY, z)));
            reflectorTransforms.Add(new Transform3D(
                Basis.FromScale(new Vector3(0.5f, 0.12f, 0.08f)),
                new Vector3(rightX - phase * 0.02f, reflectorY, z)));
        }

        AddInstancedBatch("RoadsidePostBatch", postTransforms, geometry.RoadsidePostMaterial, RoadWidth + 4.0f);
        AddInstancedBatch("RoadsideReflectorBatch", reflectorTransforms, geometry.RoadsideReflectorMaterial, RoadWidth + 4.0f);
    }

    private void AddInstancedBatch(string name, List<Transform3D> transforms, Material material, float width)
    {
        if (transforms.Count == 0)
            return;

        var multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = transforms.Count,
            Mesh = new BoxMesh { Size = Vector3.One },
            CustomAabb = new Aabb(
                new Vector3(-width * 0.5f - 2.0f, -0.1f, -1.0f),
                new Vector3(width + 4.0f, 2.2f, _settings.ChunkLength + 2.0f))
        };

        for (int index = 0; index < transforms.Count; index++)
            multimesh.SetInstanceTransform(index, transforms[index]);

        AddChild(new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = multimesh,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }


    private void PopulateChunk()
    {
        using var perf = PerfProbe.Measure(PerfHotspot.EndlessChunkPopulate);
        // First chunk is always clean (safe start).
        if (ChunkIndex == 0) return;

        // Template-based placement: never block every lane, keep reaction distance.
        float chunkStartZ = ChunkIndex * _settings.ChunkLength;
        int laneCount = _settings.LaneCount;

        // Hazards stay out of the opening stretch. Chunks stream in before the player reaches
        // them, so the authored delay becomes a distance at the opening speed; that keeps a
        // chunk's layout identical for a given (runSeed, ChunkIndex).
        float hazardGate = Mathf.Max(
            _settings.FirstHazardMinimumDistance,
            _settings.OpeningSpeed * _settings.FirstHazardDelay);
        bool hazardsAllowed = chunkStartZ >= hazardGate;

        int sector = DistrictRules.SelectHighwaySector(chunkStartZ);

        // Pick a template.
        int template = _rng.RandiRange(0, 5);
        if (template == 5 && !hazardsAllowed)
            template = _rng.RandiRange(0, 4);
        // 0: single block, 1: two-lane gate, 2: staggered traffic, 3: opening + reward, 4: wreck chicane, 5: hazard strip
        var occupied = new HashSet<int>();
        var hazardLanes = new HashSet<int>();

        if (template == 0)
        {
            int lane = _rng.RandiRange(1, laneCount - 2);
            SpawnTraffic(lane, 0.35f, sector == 2 && _rng.Randf() < 0.45f ? EndlessRoadTraffic.TrafficKind.Debris : EndlessRoadTraffic.TrafficKind.Civilian);
            occupied.Add(lane);
        }
        else if (template == 1)
        {
            int a = _rng.RandiRange(0, laneCount - 2);
            SpawnTraffic(a, 0.30f, EndlessRoadTraffic.TrafficKind.Civilian);
            SpawnTraffic(a + 1, 0.38f, EndlessRoadTraffic.TrafficKind.Wreck);
            occupied.Add(a); occupied.Add(a + 1);
        }
        else if (template == 2)
        {
            int a = _rng.RandiRange(0, laneCount - 2);
            SpawnTraffic(a, 0.22f, EndlessRoadTraffic.TrafficKind.Civilian);
            SpawnTraffic(a + 1, 0.62f, EndlessRoadTraffic.TrafficKind.Civilian);
            occupied.Add(a);
        }
        else if (template == 3)
        {
            int blocked = _rng.RandiRange(0, laneCount - 2);
            SpawnTraffic(blocked, 0.40f, EndlessRoadTraffic.TrafficKind.Barricade);
            int freeLane = (blocked + 2) % laneCount;
            SpawnPickup(freeLane, 0.42f, EndlessRoadPickup.PickupKind.Boost);
            occupied.Add(blocked);
        }
        else if (template == 4)
        {
            int lane = _rng.RandiRange(1, laneCount - 2);
            SpawnTraffic(lane, 0.28f, EndlessRoadTraffic.TrafficKind.Wreck);
            SpawnTraffic(lane, 0.62f, EndlessRoadTraffic.TrafficKind.Debris);
            occupied.Add(lane);
        }
        else
        {
            int lane = _rng.RandiRange(0, laneCount - 1);
            var hKind = sector == 2
                ? (_rng.RandiRange(0, 1) == 0 ? EndlessRoadHazard.HazardKind.FireStrip : EndlessRoadHazard.HazardKind.Ramp)
                : (_rng.RandiRange(0, 1) == 0 ? EndlessRoadHazard.HazardKind.OilSlick : EndlessRoadHazard.HazardKind.Ramp);
            SpawnHazard(lane, 0.50f, hKind);
            occupied.Add(lane);
            hazardLanes.Add(lane);
        }

        // Traffic density escalates with distance travelled and Highway Sector (Sector 3 is denser Lockdown Tunnel).
        var freeLanes = new System.Collections.Generic.List<int>();
        for (int l = 0; l < laneCount; l++)
            if (!occupied.Contains(l)) freeLanes.Add(l);

        int targetTraffic = Mathf.RoundToInt(Mathf.Lerp(
            _settings.StartingTrafficPerChunk,
            _settings.MaxTrafficPerChunk,
            Difficulty)) + (sector == 3 ? 1 : 0);

        var trafficLanes = new System.Collections.Generic.List<int>();
        for (int l = 0; l < freeLanes.Count; l++)
        {
            if (!IsAdjacentToHazard(freeLanes[l], hazardLanes))
                trafficLanes.Add(freeLanes[l]);
        }

        while (_trafficPlaced < targetTraffic && trafficLanes.Count >= 2)
        {
            int pick = _rng.RandiRange(0, trafficLanes.Count - 1);
            int extra = trafficLanes[pick];
            trafficLanes.RemoveAt(pick);
            occupied.Add(extra);
            SpawnTraffic(extra, (float)_rng.RandfRange(0.18f, 0.75f), EndlessRoadTraffic.TrafficKind.Civilian);
        }

        // Waterfront Causeway spawns denser Boost pickups alongside regular Score/Repair pickups.
        float pickupChance = sector == 1 ? 0.52f : 0.32f;
        if (_rng.Randf() < pickupChance && freeLanes.Count > 0)
        {
            int lane = freeLanes[_rng.RandiRange(0, freeLanes.Count - 1)];
            var kind = sector == 1 && _rng.Randf() < 0.6f
                ? EndlessRoadPickup.PickupKind.Boost
                : (_rng.Randf() < 0.5f ? EndlessRoadPickup.PickupKind.Score : EndlessRoadPickup.PickupKind.Repair);
            SpawnPickup(lane, (float)_rng.RandfRange(0.25f, 0.78f), kind);
        }
    }

    public static void ApplySectorPalette(int sector)
    {
        if (_sharedGeometry == null)
            return;

        Color lane = sector switch
        {
            1 => new Color(0.20f, 0.96f, 0.88f),
            2 => new Color(1.0f, 0.55f, 0.12f),
            3 => new Color(1.0f, 0.14f, 0.34f),
            _ => new Color(1.0f, 0.92f, 0.20f)
        };
        Color post = sector switch
        {
            1 => new Color(0.02f, 0.55f, 0.68f),
            2 => new Color(0.62f, 0.28f, 0.06f),
            3 => new Color(0.62f, 0.08f, 0.26f),
            _ => new Color(0.04f, 0.34f, 0.48f)
        };
        Color refl = sector switch
        {
            1 => new Color(0.15f, 0.95f, 0.95f),
            2 => new Color(1.0f, 0.38f, 0.06f),
            3 => new Color(1.0f, 0.12f, 0.32f),
            _ => new Color(1.0f, 0.62f, 0.08f)
        };

        _sharedGeometry.LaneMarkerMaterial.AlbedoColor = lane;
        _sharedGeometry.LaneMarkerMaterial.Emission = lane * 0.48f;
        _sharedGeometry.RoadsidePostMaterial.AlbedoColor = post;
        _sharedGeometry.RoadsidePostMaterial.Emission = post * 0.8f;
        _sharedGeometry.RoadsideReflectorMaterial.AlbedoColor = refl;
        _sharedGeometry.RoadsideReflectorMaterial.Emission = refl * 0.85f;
    }

    /// <summary>
    /// Escalation is driven by chunk index rather than elapsed time, so a chunk's contents
    /// stay identical however late it streams in.
    /// </summary>
    private float Difficulty => Mathf.Clamp(ChunkIndex / (float)Mathf.Max(1, _settings.EscalationChunks), 0.0f, 1.0f);

    private static bool IsAdjacentToHazard(int lane, HashSet<int> hazardLanes)
    {
        return hazardLanes.Contains(lane) || hazardLanes.Contains(lane - 1) || hazardLanes.Contains(lane + 1);
    }

    private EndlessRoadTraffic TakeTraffic(EndlessRoadTraffic.TrafficKind kind)
    {
        for (int i = _recycledTraffic.Count - 1; i >= 0; i--)
        {
            var car = _recycledTraffic[i];
            if (car.Kind != kind) continue;
            _recycledTraffic.RemoveAt(i);
            return car;
        }
        return new EndlessRoadTraffic();
    }

    private float LaneToX(int lane) => -RoadWidth * 0.5f + lane * _settings.LaneWidth + _settings.LaneWidth * 0.5f;

    private void SpawnTraffic(int lane, float tAlong, EndlessRoadTraffic.TrafficKind kind)
    {
        float z = tAlong * _settings.ChunkLength;
        var node = TakeTraffic(kind);
        _trafficPlaced++;
        float speed = kind == EndlessRoadTraffic.TrafficKind.Civilian ? (float)_rng.RandfRange(9.0f, 16.0f) : 0.0f;
        Color color = kind switch
        {
            EndlessRoadTraffic.TrafficKind.Wreck => new Color(0.35f, 0.35f, 0.38f),
            EndlessRoadTraffic.TrafficKind.Barricade => new Color(0.92f, 0.78f, 0.18f),
            EndlessRoadTraffic.TrafficKind.Debris => new Color(0.45f, 0.33f, 0.22f),
            _ => new Color((float)_rng.RandfRange(0.35f, 0.85f), (float)_rng.RandfRange(0.35f, 0.85f), (float)_rng.RandfRange(0.35f, 0.85f))
        };
        Vector3 size = kind switch
        {
            EndlessRoadTraffic.TrafficKind.Barricade => new Vector3(2.4f, 1.0f, 1.1f),
            EndlessRoadTraffic.TrafficKind.Debris => new Vector3(1.4f, 0.55f, 1.6f),
            EndlessRoadTraffic.TrafficKind.Wreck => new Vector3(1.9f, 1.15f, 3.6f),
            _ => new Vector3(1.75f, 1.05f, 3.2f)
        };
        node.Configure(kind, lane, speed, color, size);
        AddChild(node);
        node.Position = new Vector3(LaneToX(lane), 0.45f, z);
    }

    public override void _Process(double delta)
    {
        for (int i = _pickups.Count - 1; i >= 0; --i)
        {
            if (!_pickups[i].Animate((float)delta))
                _pickups.RemoveAt(i);
        }
        if (_pickups.Count == 0)
            SetProcess(false);
    }

    private void SpawnPickup(int lane, float tAlong, EndlessRoadPickup.PickupKind kind)
    {
        float z = tAlong * _settings.ChunkLength;
        var pickup = new EndlessRoadPickup(_builtGeometry.PickupScene, _builtGeometry.PickupMaterials[(int)kind], kind);
        pickup.Place(this, new Vector3(LaneToX(lane), 0.35f, z));
        _pickups.Add(pickup);
    }

    private void SpawnHazard(int lane, float tAlong, EndlessRoadHazard.HazardKind kind)
    {
        using var perf = PerfProbe.Measure(PerfHotspot.EndlessHazardSpawn);
        float z = tAlong * _settings.ChunkLength;
        var node = new EndlessRoadHazard();
        node.Configure(kind);
        AddChild(node);
        node.Position = new Vector3(LaneToX(lane), 0.02f, z);
    }
}
