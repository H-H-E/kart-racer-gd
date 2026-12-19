using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class TrackBuilder : Node3D
{
    public static TrackBuilder Instance { get; private set; }

    [Export] public int CityColumns = 5;
    [Export] public int CityRows = 4;
    [Export] public float CityBlockSize = 30.0f;
    [Export] public float CityBlockSizeJitter = 5.0f;
    [Export] public float MainAvenueWidthMultiplier = 1.35f;
    [Export] public float SideStreetMinWidthMultiplier = 0.82f;
    [Export] public float SideStreetMaxWidthMultiplier = 1.05f;
    [Export] public int BuildingCount = 72;
    [Export] public int BuildingsPerBlockMax = 4;
    [Export] public float TrackWidth = 14.0f;
    [Export] public int DecorationCount = 22;
    [Export] public int TrackLightCount = 16;
    [Export] public float BuildingSetback = 7.0f;
    [Export] public float BuildingJitter = 4.0f;
    [Export] public float BuildingFootprintMin = 8.5f;
    [Export] public float BuildingFootprintMax = 13.5f;
    [Export] public float DecorationFootprintMin = 3.0f;
    [Export] public float DecorationFootprintMax = 5.5f;
    [Export] public float TrackLightEnergy = 0.95f;
    [Export] public float TrackLightRange = 16.0f;
    [Export] public int Seed = -1;

    private PackedScene[] _buildingScenes = Array.Empty<PackedScene>();
    private PackedScene[] _decorationScenes = Array.Empty<PackedScene>();
    private RandomNumberGenerator _rng = new();
    private StandardMaterial3D _roadMaterial;
    private StandardMaterial3D _laneMarkerMaterial;
    private StandardMaterial3D _curbRedMaterial;
    private StandardMaterial3D _curbWhiteMaterial;
    private StandardMaterial3D _lightPoleMaterial;
    private StandardMaterial3D _lightHeadMaterial;
    private StandardMaterial3D _lightHeadAltMaterial;
    private StandardMaterial3D _intersectionMaterial;
    private StandardMaterial3D _crosswalkMaterial;
    // Repeated decorative meshes accumulate here and are submitted as MultiMeshes.
    private readonly List<Transform3D> _laneMarkerBatch = new();
    private readonly List<Transform3D> _curbWhiteBatch = new();
    private readonly List<Transform3D> _curbRedBatch = new();
    private readonly List<Transform3D> _crosswalkBatch = new();
    private readonly List<Transform3D> _lightPoleBatch = new();
    private readonly List<Transform3D> _lightHeadBatch = new();
    private readonly List<Transform3D> _lightHeadAltBatch = new();
    private readonly List<Transform3D> _roadBatch = new();
    private readonly List<Transform3D> _intersectionBatch = new();
    private readonly Dictionary<(ulong meshId, ulong materialId), SceneMeshBatch> _sceneMeshBatches = new();
    private readonly List<MultiMeshInstance3D> _instancedBatchNodes = new();
    private readonly List<MeshInstance3D> _layoutProbeMeshes = new();
    private float[] _verticalStreetCenters = Array.Empty<float>();
    private float[] _horizontalStreetCenters = Array.Empty<float>();
    private float[] _verticalStreetWidths = Array.Empty<float>();
    private float[] _horizontalStreetWidths = Array.Empty<float>();
    private float[] _blockWidths = Array.Empty<float>();
    private float[] _blockDepths = Array.Empty<float>();
    private readonly List<Vector3> _intersectionPositions = new();
    private readonly List<RepairShop> _repairShops = new();
    // Retained for decoration placement. Buildings use per-shop footprints so
    // the rest of a repair-shop block remains available.
    private readonly HashSet<(int col, int row)> _repairShopSlots = new();
    private readonly List<Footprint> _repairShopFootprints = new();
    private bool _buildingCapacityWarningEmitted;

    private readonly struct SceneMeshTransform
    {
        public readonly Mesh Mesh;
        public readonly Material Material;
        public readonly Transform3D Transform;

        public SceneMeshTransform(Mesh mesh, Material material, Transform3D transform)
        {
            Mesh = mesh;
            Material = material;
            Transform = transform;
        }
    }

    private sealed class SceneMeshBatch
    {
        public readonly Mesh Mesh;
        public readonly Material Material;
        public readonly List<Transform3D> Transforms = new();

        public SceneMeshBatch(Mesh mesh, Material material)
        {
            Mesh = mesh;
            Material = material;
        }
    }

    /// <summary>
    /// A horizontal, axis-aligned footprint in TrackBuilder-local space. Road
    /// blocks are axis-aligned and repair-shop rotations are orthogonal, so a
    /// conservative AABB keeps placement deterministic without a physics query.
    /// </summary>
    private readonly struct Footprint
    {
        public readonly Vector2 Min;
        public readonly Vector2 Max;

        public Footprint(Vector2 min, Vector2 max)
        {
            Min = min;
            Max = max;
        }

        public bool Intersects(Footprint other) =>
            Min.X < other.Max.X && Max.X > other.Min.X &&
            Min.Y < other.Max.Y && Max.Y > other.Min.Y;

        public bool Contains(Footprint other) =>
            other.Min.X >= Min.X && other.Max.X <= Max.X &&
            other.Min.Y >= Min.Y && other.Max.Y <= Max.Y;

        public static Footprint FromBounds(Aabb bounds) => new(
            new Vector2(bounds.Position.X, bounds.Position.Z),
            new Vector2(bounds.End.X, bounds.End.Z));
    }

    private readonly struct BuildingLot
    {
        public readonly int Column;
        public readonly int Row;
        public readonly int Slot;
        public readonly Vector3 Position;

        public BuildingLot(int column, int row, int slot, Vector3 position)
        {
            Column = column;
            Row = row;
            Slot = slot;
            Position = position;
        }
    }

    public int BuildingCapacityWarningCount { get; private set; }

    public IReadOnlyList<Vector3> IntersectionPositions => _intersectionPositions;
    public IReadOnlyList<RepairShop> RepairShops => _repairShops;
    public float MaxHalfX { get; private set; } = 120.0f;
    public float MaxHalfZ { get; private set; } = 80.0f;

    /// <summary>
    /// Endless Road starts at the same origin as the taxi depot. Keep the depot's large neon
    /// pad and gateway out of that presentation so it does not read as a broken foreground
    /// road slab or a giant pillar clipping into the chase camera.
    /// </summary>
    public void SetEndlessPresentation(bool active)
    {
        // The highway has its own road and barriers. Hiding only the depot
        // left the city's south collision wall across the highway at ~94 m.
        Visible = !active;
        ProcessMode = active ? ProcessModeEnum.Disabled : ProcessModeEnum.Inherit;
        if (GetNodeOrNull<CsgBox3D>("../Ground") is { } ground)
        {
            ground.Visible = !active;
            ground.UseCollision = !active;
        }
        GetNodeOrNull<DistantSkyline>("../DistantSkyline")?.SetHighway(active);
    }


    public override void _ExitTree()
    {
        foreach (MultiMeshInstance3D batchNode in _instancedBatchNodes)
        {
            if (!GodotObject.IsInstanceValid(batchNode))
                continue;

            batchNode.Multimesh = null;
            batchNode.MaterialOverride = null;
        }
        _instancedBatchNodes.Clear();

        foreach (MeshInstance3D probeMesh in _layoutProbeMeshes)
        {
            if (!GodotObject.IsInstanceValid(probeMesh))
                continue;

            probeMesh.Mesh = null;
            probeMesh.MaterialOverride = null;
        }
        _layoutProbeMeshes.Clear();
        _sceneMeshBatches.Clear();

        if (Instance == this)
            Instance = null;
    }

    public override void _Ready()
    {
        Instance = this;
        bool isNetworked = Multiplayer.HasMultiplayerPeer() && Multiplayer.MultiplayerPeer is not OfflineMultiplayerPeer;
        if (isNetworked && MultiplayerManager.Instance != null)
        {
            _rng.Seed = (ulong)MultiplayerManager.Instance.SyncedSeed;
            GD.Print($"TrackBuilder: Seeding generation with synced seed: {MultiplayerManager.Instance.SyncedSeed}");
        }
        else if (Seed >= 0)
        {
            _rng.Seed = (ulong)Seed;
            GD.Print($"TrackBuilder: Seeding generation with inspector seed: {Seed}");
        }
        else
        {
            _rng.Randomize();
            GD.Print($"TrackBuilder: Seeding generation with random seed: {_rng.Seed}");
        }

        CreateMaterials();
        BuildCityLayout();
        GenerateRoadSurface();
        GenerateIntersections();
        GenerateDepot();
        GenerateWorldBounds();
        GenerateLaneMarkers();
        GenerateCurbs();
        GenerateCrosswalks();
        GenerateTrackLights();

        LoadBuildingScenes();
        GenerateRepairShops();
        PlaceBuildings();
        PlaceDecorations();
        GenerateStreetPalms();
        FlushInstancedBatches();
        FlushSceneMeshBatches();
        GenerateNeonLandmarks();
    }

    private void LoadBuildingScenes()
    {
        var dir = DirAccess.Open("res://assets/kenney_industrial");
        if (dir == null) return;

        var buildingFiles = new List<string>();
        var decorationFiles = new List<string>();

        dir.ListDirBegin();
        string fileName = dir.GetNext();
        while (fileName != "")
        {
            if (!dir.CurrentIsDir() && fileName.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
            {
                if (fileName.StartsWith("building-", StringComparison.OrdinalIgnoreCase))
                    buildingFiles.Add(fileName);
                else
                    decorationFiles.Add(fileName);
            }
            fileName = dir.GetNext();
        }
        dir.ListDirEnd();

        buildingFiles.Sort(StringComparer.OrdinalIgnoreCase);
        decorationFiles.Sort(StringComparer.OrdinalIgnoreCase);

        _buildingScenes = LoadScenes(buildingFiles).ToArray();
        _decorationScenes = decorationFiles.Count > 0 ? LoadScenes(decorationFiles).ToArray() : _buildingScenes;
    }

    private static IEnumerable<PackedScene> LoadScenes(IEnumerable<string> fileNames)
    {
        foreach (string fileName in fileNames)
        {
            var scene = GD.Load<PackedScene>($"res://assets/kenney_industrial/{fileName}");
            if (scene != null)
                yield return scene;
        }
    }

    private void CreateMaterials()
    {
        _roadMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.038f, 0.043f, 0.088f),
            Roughness = 0.9f,
            Metallic = 0.06f
        };

        _laneMarkerMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.72f, 0.12f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.48f, 0.04f) * 0.55f,
            Roughness = 0.8f
        };

        _curbRedMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.02f, 0.46f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.0f, 0.38f) * 0.42f,
            Roughness = 0.82f
        };

        _curbWhiteMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.58f, 0.96f, 1.0f),
            EmissionEnabled = true,
            Emission = new Color(0.0f, 0.78f, 1.0f) * 0.36f,
            Roughness = 0.82f
        };

        _lightPoleMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.12f, 0.13f, 0.14f),
            Roughness = 0.65f
        };

        _lightHeadMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.68f, 0.18f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.38f, 0.05f),
            Roughness = 0.35f
        };

        _lightHeadAltMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.1f, 0.9f, 1.0f),
            EmissionEnabled = true,
            Emission = new Color(0.0f, 0.72f, 1.0f),
            Roughness = 0.3f
        };

        _intersectionMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.04f, 0.038f, 0.09f),
            Roughness = 0.86f,
            Metallic = 0.08f
        };

        _crosswalkMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.7f, 0.95f, 1.0f),
            EmissionEnabled = true,
            Emission = new Color(0.15f, 0.65f, 0.85f) * 0.26f,
            Roughness = 0.82f
        };
    }

    private void GenerateRoadSurface()
    {
        int columns = CityColumnCount();
        int rows = CityRowCount();

        for (int row = 0; row <= rows; row++)
        {
            Vector3 size = new(CityWidth(), 0.04f, HorizontalStreetWidth(row));
            Vector3 position = new(CityCenterX(), 0.025f, HorizontalStreetCoordinate(row));
            _roadBatch.Add(CreateScaledUnitBoxTransform(size, position));

            var road = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = size },
                MaterialOverride = _roadMaterial,
                Position = position,
                Visible = false,
                Name = $"RoadSegmentHorizontal{row:000}"
            };
            AddChild(road);
            _layoutProbeMeshes.Add(road);
        }

        for (int column = 0; column <= columns; column++)
        {
            Vector3 size = new(VerticalStreetWidth(column), 0.045f, CityDepth());
            Vector3 position = new(VerticalStreetCoordinate(column), 0.03f, CityCenterZ());
            _roadBatch.Add(CreateScaledUnitBoxTransform(size, position));

            var road = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = size },
                MaterialOverride = _roadMaterial,
                Position = position,
                Visible = false,
                Name = $"RoadSegmentVertical{column:000}"
            };
            AddChild(road);
            _layoutProbeMeshes.Add(road);
        }
    }

    private void GenerateIntersections()
    {
        int columns = CityColumnCount();
        int rows = CityRowCount();
        _intersectionPositions.Clear();

        for (int column = 0; column <= columns; column++)
        {
            for (int row = 0; row <= rows; row++)
            {
                Vector3 pos = new Vector3(VerticalStreetCoordinate(column), 0.06f, HorizontalStreetCoordinate(row));
                Vector3 size = new(VerticalStreetWidth(column) * 1.08f, 0.055f, HorizontalStreetWidth(row) * 1.08f);
                _intersectionBatch.Add(CreateScaledUnitBoxTransform(size, pos));

                var intersection = new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = size },
                    MaterialOverride = _intersectionMaterial,
                    Position = pos,
                    Visible = false,
                    Name = $"Intersection{column:00}_{row:00}"
                };
                AddChild(intersection);
                _layoutProbeMeshes.Add(intersection);
                _intersectionPositions.Add(pos);
            }
        }

        float maxX = 40.0f;
        float maxZ = 40.0f;
        foreach (Vector3 pos in _intersectionPositions)
        {
            maxX = Math.Max(maxX, Math.Abs(pos.X));
            maxZ = Math.Max(maxZ, Math.Abs(pos.Z));
        }
        MaxHalfX = maxX;
        MaxHalfZ = maxZ;
    }

    public Transform3D GetSpawnTransform(int slot)
    {
        Vector3 depot = GetDepotPosition();
        float lateralOffset = (slot - 1) * 3.4f;
        Vector3 position = depot + Vector3.Back * 6.0f + Vector3.Right * lateralOffset + Vector3.Up * 0.65f;
        return new Transform3D(Basis.Identity, position);
    }

    public Vector3 GetDepotPosition()
    {
        if (_intersectionPositions.Count == 0)
            return new Vector3(0.0f, 0.1f, 0.0f);

        Vector3 nearest = _intersectionPositions[0];
        float nearestDistance = nearest.LengthSquared();
        foreach (Vector3 position in _intersectionPositions)
        {
            float distance = position.LengthSquared();
            if (distance < nearestDistance)
            {
                nearest = position;
                nearestDistance = distance;
            }
        }

        return nearest;
    }

    public Vector3 GetNearestIntersection(Vector3 position)
    {
        if (_intersectionPositions.Count == 0)
            return position;

        Vector3 nearest = _intersectionPositions[0];
        float nearestDistance = position.DistanceSquaredTo(nearest);
        foreach (Vector3 intersection in _intersectionPositions)
        {
            float distance = position.DistanceSquaredTo(intersection);
            if (distance < nearestDistance)
            {
                nearest = intersection;
                nearestDistance = distance;
            }
        }

        return nearest;
    }

    public List<Vector3> BuildStreetRoute(Vector3 from, Vector3 to)
    {
        var route = new List<Vector3>();
        FillStreetRoute(from, to, route);
        return route;
    }

    internal void FillStreetRoute(Vector3 from, Vector3 to, List<Vector3> route)
    {
        route.Clear();
        if (_intersectionPositions.Count == 0)
        {
            route.Add(to);
            return;
        }

        (int startColumn, int startRow) = GetNearestIntersectionCoordinates(from);
        (int targetColumn, int targetRow) = GetNearestIntersectionCoordinates(to);
        int column = startColumn;
        int row = startRow;

        bool travelRowsFirst = Mathf.Abs(from.Z - HorizontalStreetCoordinate(startRow)) <=
            Mathf.Abs(from.X - VerticalStreetCoordinate(startColumn));

        if (travelRowsFirst)
        {
            AppendRowRoute(route, column, ref row, targetRow);
            AppendColumnRoute(route, row, ref column, targetColumn);
        }
        else
        {
            AppendColumnRoute(route, row, ref column, targetColumn);
            AppendRowRoute(route, column, ref row, targetRow);
        }

        if (route.Count == 0 || route[^1].DistanceSquaredTo(to) > 0.25f)
            route.Add(new Vector3(to.X, 0.1f, to.Z));
    }

    private (int Column, int Row) GetNearestIntersectionCoordinates(Vector3 position)
    {
        int nearestColumn = 0;
        int nearestRow = 0;
        float nearestDistance = float.MaxValue;

        for (int column = 0; column < _verticalStreetCenters.Length; column++)
        {
            for (int row = 0; row < _horizontalStreetCenters.Length; row++)
            {
                Vector3 intersection = new(VerticalStreetCoordinate(column), 0.1f, HorizontalStreetCoordinate(row));
                float distance = position.DistanceSquaredTo(intersection);
                if (distance < nearestDistance)
                {
                    nearestColumn = column;
                    nearestRow = row;
                    nearestDistance = distance;
                }
            }
        }

        return (nearestColumn, nearestRow);
    }

    private void AppendRowRoute(List<Vector3> route, int column, ref int row, int targetRow)
    {
        int direction = Math.Sign(targetRow - row);
        while (row != targetRow)
        {
            row += direction;
            route.Add(new Vector3(VerticalStreetCoordinate(column), 0.1f, HorizontalStreetCoordinate(row)));
        }
    }

    private void AppendColumnRoute(List<Vector3> route, int row, ref int column, int targetColumn)
    {
        int direction = Math.Sign(targetColumn - column);
        while (column != targetColumn)
        {
            column += direction;
            route.Add(new Vector3(VerticalStreetCoordinate(column), 0.1f, HorizontalStreetCoordinate(row)));
        }
    }

    private void GenerateDepot()
    {
        Vector3 depotPosition = GetDepotPosition();
        var depot = new Node3D { Name = "TaxiDepot", Position = depotPosition };
        AddChild(depot);

        var padMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.02f, 0.08f, 0.11f),
            EmissionEnabled = true,
            Emission = new Color(0.0f, 0.38f, 0.5f),
            Roughness = 0.75f
        };
        var accentMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.0f, 0.5f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.0f, 0.5f) * 0.75f
        };
        var headerMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.72f, 0.08f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.38f, 0.03f) * 0.65f
        };

        depot.AddChild(new MeshInstance3D
        {
            Name = "DepotPad",
            Mesh = new TorusMesh { InnerRadius = 7.0f, OuterRadius = 8.3f, Rings = 8, RingSegments = 32 },
            MaterialOverride = padMaterial,
            Position = Vector3.Up * 0.12f
        });

        for (int side = -1; side <= 1; side += 2)
        {
            depot.AddChild(new MeshInstance3D
            {
                Name = side < 0 ? "DepotPostLeft" : "DepotPostRight",
                Mesh = new BoxMesh { Size = new Vector3(0.28f, 4.8f, 0.28f) },
                MaterialOverride = accentMaterial,
                Position = new Vector3(side * 8.2f, 2.4f, 8.0f)
            });
        }

        depot.AddChild(new MeshInstance3D
        {
            Name = "DepotHeader",
            Mesh = new BoxMesh { Size = new Vector3(16.7f, 0.38f, 0.38f) },
            MaterialOverride = headerMaterial,
            Position = new Vector3(0.0f, 4.8f, 8.0f)
        });

    }

    /// <summary>
    /// Drives the GDD's economy-based repair shop system. Spawns a small number
    /// of single-bay drive-through repair shops across the city grid. Each shop
    /// sits on a city block (between two parallel streets) and connects them
    /// with a one-lane driveway. Orientation per block is chosen so the shop
    /// bridges the pair of streets whose uninterrupted segment between the
    /// flanking intersections is longest.
    /// </summary>
    [Export] public int RepairShopCount = 5;

    private struct RepairShopCandidate
    {
        public int Column;
        public int Row;
        public float LaneLength;       // Driveway direction, shrunk to fit block interior minus margin
        public float LaneWidth;        // Perpendicular, ~2/3 of the bridged street pair's width
        public bool DrivewayAlongX;
        public Vector3 Position;       // Interior center, NOT block center (so the box doesn't sit on the road)
        public float YawRadians;
    }

    private void GenerateRepairShops()
    {
        int columns = CityColumnCount();
        int rows = CityRowCount();
        if (columns <= 0 || rows <= 0) return;

        // Inset from the curb so the shop's collision box lives entirely inside
        // the block interior and never spills onto the bounding streets.
        const float CurbInset = 1.5f;

        // Build candidates for every block. Each block yields two orientations;
        // we keep the best one (longer uninterrupted segment between the two
        // bounding intersections along the driveway axis).
        var candidates = new List<RepairShopCandidate>(columns * rows);
        for (int c = 0; c < columns; c++)
        {
            for (int r = 0; r < rows; r++)
            {
                float gapX = Mathf.Abs(VerticalStreetCoordinate(c + 1) - VerticalStreetCoordinate(c));
                float gapZ = Mathf.Abs(HorizontalStreetCoordinate(r + 1) - HorizontalStreetCoordinate(r));

                // Block interior spans — distance between the inner edges of the
                // bounding street pairs. Box must fit inside these.
                Vector2 interior = BlockInteriorSize(c, r);
                float interiorWidth = interior.X;
                float interiorDepth = interior.Y;

                // Pick orientation by which parallel-street pair has the longer
                // uninterrupted front/back segment.
                bool alongX = gapZ >= gapX;

                // Driveway length: the gap between the two bridged streets, but
                // shrunk so the box doesn't sit on the road surface.
                float laneLength = (alongX ? interiorWidth : interiorDepth) - 2.0f * CurbInset;
                if (laneLength < 4.0f) continue;   // block too narrow to host a shop

                // Lane width: ~2/3 of the bridged street pair's width, clamped
                // to the perpendicular interior span minus margin.
                float bridgedStreetWidth = alongX
                    ? (VerticalStreetWidth(c) + VerticalStreetWidth(c + 1)) * 0.5f
                    : (HorizontalStreetWidth(r) + HorizontalStreetWidth(r + 1)) * 0.5f;
                float laneWidth = Mathf.Min(
                    bridgedStreetWidth * (2.0f / 3.0f),
                    (alongX ? interiorDepth : interiorWidth) - 2.0f * CurbInset);

                // Interior center, NOT block center — shifts away from the road
                // if the bounding street widths are asymmetric.
                float cx = VerticalStreetCoordinate(c) + VerticalStreetWidth(c) * 0.5f + interiorWidth * 0.5f;
                float cz = HorizontalStreetCoordinate(r) + HorizontalStreetWidth(r) * 0.5f + interiorDepth * 0.5f;
                Vector3 interiorCenter = new Vector3(cx, 0.0f, cz);

                candidates.Add(new RepairShopCandidate
                {
                    Column = c,
                    Row = r,
                    LaneLength = laneLength,
                    LaneWidth = laneWidth,
                    DrivewayAlongX = alongX,
                    Position = interiorCenter,
                    YawRadians = alongX ? Mathf.Pi * 0.5f : 0.0f,
                });
            }
        }

        // Greedy: pick the highest-laneLength candidates, but spread them out so
        // they don't cluster in one corner. Use deterministic seeded RNG so the
        // layout is reproducible per seed.
        int target = Mathf.Min(RepairShopCount, candidates.Count);
        var chosen = new List<RepairShopCandidate>();
        var remaining = new List<RepairShopCandidate>(candidates);

        // Sort by lane length descending to consider the longest first.
        remaining.Sort((a, b) => b.LaneLength.CompareTo(a.LaneLength));

        for (int i = 0; i < target && remaining.Count > 0; i++)
        {
            // Among the top tier (within 10% of the current max length), pick the
            // one whose Manhattan distance to existing picks is greatest — spreads
            // shops out across the grid.
            float topLen = remaining[0].LaneLength;
            float tierCutoff = topLen * 0.90f;
            int tierEnd = 0;
            while (tierEnd < remaining.Count && remaining[tierEnd].LaneLength >= tierCutoff)
                tierEnd++;

            int bestIdx = 0;
            float bestMinDist = -1.0f;
            for (int j = 0; j < tierEnd; j++)
            {
                var cand = remaining[j];
                float minDist = float.MaxValue;
                foreach (var existing in chosen)
                {
                    float d = Mathf.Abs(cand.Column - existing.Column) + Mathf.Abs(cand.Row - existing.Row);
                    if (d < minDist) minDist = d;
                }
                if (chosen.Count == 0) minDist = 0.0f;
                if (minDist > bestMinDist)
                {
                    bestMinDist = minDist;
                    bestIdx = j;
                }
            }

            chosen.Add(remaining[bestIdx]);
            remaining.RemoveAt(bestIdx);
        }

        foreach (var cand in chosen)
        {
            _repairShopSlots.Add((cand.Column, cand.Row));
            var shop = new RepairShop
            {
                Name = $"RepairShop_{cand.Column:00}_{cand.Row:00}",
                Position = cand.Position,
                Rotation = new Vector3(0.0f, cand.YawRadians, 0.0f),
                LaneWidth = cand.LaneWidth,
                DrivewayLength = cand.LaneLength
            };
            _repairShops.Add(shop);
            _repairShopFootprints.Add(BuildRepairShopFootprint(cand));
            AddChild(shop);
        }

        GD.Print($"TrackBuilder: spawned {_repairShops.Count} repair shop(s) across the grid.");
    }

    public bool IsRepairShopSlot(int column, int row) => _repairShopSlots.Contains((column, row));

    private static Footprint BuildRepairShopFootprint(RepairShopCandidate candidate)
    {
        // The lane occupies the full driveway length. The canopy posts protrude
        // 0.39 m beyond each side of the lane; add the requested 1 m clearance
        // so a generated building and its coarse collider cannot meet the shop.
        const float safetyMargin = 1.0f;
        const float canopyOverhang = 0.39f;
        float crossAxis = candidate.LaneWidth + 2.0f * (canopyOverhang + safetyMargin);
        float drivewayAxis = candidate.LaneLength + 2.0f * safetyMargin;
        Vector2 halfSize = candidate.DrivewayAlongX
            ? new Vector2(drivewayAxis, crossAxis) * 0.5f
            : new Vector2(crossAxis, drivewayAxis) * 0.5f;
        Vector2 center = new(candidate.Position.X, candidate.Position.Z);
        return new Footprint(center - halfSize, center + halfSize);
    }

    public RepairShop GetNearestRepairShop(Vector3 position)
    {
        RepairShop best = null;
        float bestDistSq = float.MaxValue;
        foreach (var shop in _repairShops)
        {
            if (shop == null || !GodotObject.IsInstanceValid(shop)) continue;
            float d = position.DistanceSquaredTo(shop.GlobalPosition);
            if (d < bestDistSq)
            {
                bestDistSq = d;
                best = shop;
            }
        }
        return best;
    }

    /// <summary>
    /// Returns true if any repair shop in the city currently has an active
    /// repair for the given peer. Used by <see cref="GameManager.ApplyVehicleDamage"/>
    /// to suppress collision damage while a kart is being repaired.
    /// </summary>
    public bool IsPeerBeingRepaired(int peerId)
    {
        foreach (var shop in _repairShops)
        {
            if (shop != null && GodotObject.IsInstanceValid(shop) && shop.IsRepairingPeer(peerId))
                return true;
        }
        return false;
    }

    private void GenerateWorldBounds()
    {
        const float wallThickness = 2.0f;
        const float wallHeight = 5.0f;
        float width = CityWidth() + 10.0f;
        float depth = CityDepth() + 10.0f;
        float centerX = CityCenterX();
        float centerZ = CityCenterZ();

        AddWorldCollider(
            "WorldBoundaryNorth",
            new Vector3(width, wallHeight, wallThickness),
            new Vector3(centerX, wallHeight * 0.5f, CityMinZ() - 5.0f));
        AddWorldCollider(
            "WorldBoundarySouth",
            new Vector3(width, wallHeight, wallThickness),
            new Vector3(centerX, wallHeight * 0.5f, CityMaxZ() + 5.0f));
        AddWorldCollider(
            "WorldBoundaryWest",
            new Vector3(wallThickness, wallHeight, depth),
            new Vector3(CityMinX() - 5.0f, wallHeight * 0.5f, centerZ));
        AddWorldCollider(
            "WorldBoundaryEast",
            new Vector3(wallThickness, wallHeight, depth),
            new Vector3(CityMaxX() + 5.0f, wallHeight * 0.5f, centerZ));
    }

    private void AddWorldCollider(string name, Vector3 size, Vector3 position)
    {
        var body = new StaticBody3D { Name = name, Position = position, CollisionLayer = 1, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        AddChild(body);
    }

    private void GenerateLaneMarkers()
    {
        foreach (float z in _horizontalStreetCenters)
            AddLaneDashes(true, z, CityMinX(), CityMaxX(), _verticalStreetCenters, _verticalStreetWidths);

        foreach (float x in _verticalStreetCenters)
            AddLaneDashes(false, x, CityMinZ(), CityMaxZ(), _horizontalStreetCenters, _horizontalStreetWidths);
    }

    private void GenerateCurbs()
    {
        int columns = CityColumnCount();
        int rows = CityRowCount();
        int curbIndex = 0;

        for (int row = 0; row <= rows; row++)
        {
            float z = HorizontalStreetCoordinate(row);
            float streetHalfWidth = HorizontalStreetWidth(row) * 0.5f;
            for (int column = 0; column < columns; column++)
            {
                float x0 = VerticalStreetCoordinate(column) + VerticalStreetWidth(column) * 0.5f + 0.25f;
                float x1 = VerticalStreetCoordinate(column + 1) - VerticalStreetWidth(column + 1) * 0.5f - 0.25f;
                float length = Mathf.Max(0.1f, x1 - x0);
                float centerX = (x0 + x1) * 0.5f;

                AddCurbSegment(new Vector3(length, 0.22f, 0.6f), new Vector3(centerX, 0.105f, z - streetHalfWidth - 0.35f), $"CurbMarkerHorizontal{curbIndex++:000}");
                AddCurbSegment(new Vector3(length, 0.22f, 0.6f), new Vector3(centerX, 0.105f, z + streetHalfWidth + 0.35f), $"CurbMarkerHorizontal{curbIndex++:000}");
            }
        }

        for (int column = 0; column <= columns; column++)
        {
            float x = VerticalStreetCoordinate(column);
            float streetHalfWidth = VerticalStreetWidth(column) * 0.5f;
            for (int row = 0; row < rows; row++)
            {
                float z0 = HorizontalStreetCoordinate(row) + HorizontalStreetWidth(row) * 0.5f + 0.25f;
                float z1 = HorizontalStreetCoordinate(row + 1) - HorizontalStreetWidth(row + 1) * 0.5f - 0.25f;
                float length = Mathf.Max(0.1f, z1 - z0);
                float centerZ = (z0 + z1) * 0.5f;

                AddCurbSegment(new Vector3(0.6f, 0.22f, length), new Vector3(x - streetHalfWidth - 0.35f, 0.105f, centerZ), $"CurbMarkerVertical{curbIndex++:000}");
                AddCurbSegment(new Vector3(0.6f, 0.22f, length), new Vector3(x + streetHalfWidth + 0.35f, 0.105f, centerZ), $"CurbMarkerVertical{curbIndex++:000}");
            }
        }
    }

    private void GenerateCrosswalks()
    {
        int columns = CityColumnCount();
        int rows = CityRowCount();
        int crosswalkIndex = 0;

        for (int column = 0; column <= columns; column++)
        {
            float x = VerticalStreetCoordinate(column);
            float verticalHalfWidth = VerticalStreetWidth(column) * 0.5f;
            for (int row = 0; row <= rows; row++)
            {
                float z = HorizontalStreetCoordinate(row);
                float horizontalHalfWidth = HorizontalStreetWidth(row) * 0.5f;
                AddCrosswalk(new Vector3(0.18f, 0.03f, HorizontalStreetWidth(row) * 0.75f), new Vector3(x - verticalHalfWidth * 0.72f, 0.09f, z), $"Crosswalk{crosswalkIndex++:000}");
                AddCrosswalk(new Vector3(0.18f, 0.03f, HorizontalStreetWidth(row) * 0.75f), new Vector3(x + verticalHalfWidth * 0.72f, 0.09f, z), $"Crosswalk{crosswalkIndex++:000}");
                AddCrosswalk(new Vector3(VerticalStreetWidth(column) * 0.75f, 0.03f, 0.18f), new Vector3(x, 0.09f, z - horizontalHalfWidth * 0.72f), $"Crosswalk{crosswalkIndex++:000}");
                AddCrosswalk(new Vector3(VerticalStreetWidth(column) * 0.75f, 0.03f, 0.18f), new Vector3(x, 0.09f, z + horizontalHalfWidth * 0.72f), $"Crosswalk{crosswalkIndex++:000}");
            }
        }
    }

    /// <summary>
    /// Submits the accumulated decorative meshes as MultiMeshes. Each group shares one
    /// material and holds no gameplay state, so one draw call per group replaces several
    /// hundred nodes in the colour pass and again in the shadow pass.
    /// </summary>
    internal Action<string, Mesh, Material, IEnumerable<Transform3D>> BatchObserver;
    private void FlushInstancedBatches()
    {
        AddInstancedBatch("RoadSurfaceBatch", _roadBatch, _roadMaterial);
        AddInstancedBatch("CityIntersectionBatch", _intersectionBatch, _intersectionMaterial);
        AddInstancedBatch("LaneMarkerBatch", _laneMarkerBatch, _laneMarkerMaterial);
        AddInstancedBatch("CurbMarkerWhiteBatch", _curbWhiteBatch, _curbWhiteMaterial);
        AddInstancedBatch("CurbMarkerRedBatch", _curbRedBatch, _curbRedMaterial);
        AddInstancedBatch("CrosswalkBatch", _crosswalkBatch, _crosswalkMaterial);
        AddInstancedBatch("TrackLightPoleBatch", _lightPoleBatch, _lightPoleMaterial);
        AddInstancedBatch("TrackLightHeadBatch", _lightHeadBatch, _lightHeadMaterial);
        AddInstancedBatch("TrackLightHeadAltBatch", _lightHeadAltBatch, _lightHeadAltMaterial);
    }

    private void AddInstancedBatch(string name, List<Transform3D> transforms, Material material, Mesh mesh = null)
    {
        if (transforms.Count == 0)
            return;

        var multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = transforms.Count,
            Mesh = mesh ?? new BoxMesh { Size = Vector3.One },
            CustomAabb = ComputeInstanceBounds(transforms)
        };

        for (int index = 0; index < transforms.Count; index++)
            multimesh.SetInstanceTransform(index, transforms[index]);

        BatchObserver?.Invoke(name, multimesh.Mesh, material, transforms);
        var batchNode = new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = multimesh,
            MaterialOverride = material,
            // Flat paint and asphalt still receive shadows. Only the raised
            // street furniture needs to enter the sun's shadow maps.
            CastShadow = transforms == _roadBatch || transforms == _intersectionBatch ||
                         transforms == _laneMarkerBatch || transforms == _crosswalkBatch
                ? GeometryInstance3D.ShadowCastingSetting.Off
                : GeometryInstance3D.ShadowCastingSetting.On
        };
        AddChild(batchNode);
        _instancedBatchNodes.Add(batchNode);
    }

    private void FlushSceneMeshBatches()
    {
        int batchIndex = 0;
        foreach (SceneMeshBatch batch in _sceneMeshBatches.Values)
        {
            AddSceneMeshBatch($"CityMeshBatch{batchIndex++:000}", batch);
        }

        _sceneMeshBatches.Clear();
    }

    private void AddSceneMeshBatch(string name, SceneMeshBatch batch)
    {
        if (batch.Transforms.Count == 0)
            return;

        var multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            InstanceCount = batch.Transforms.Count,
            Mesh = batch.Mesh,
            CustomAabb = ComputeMeshInstanceBounds(batch.Mesh, batch.Transforms)
        };

        BatchObserver?.Invoke(name, batch.Mesh, batch.Material, batch.Transforms);
        for (int index = 0; index < batch.Transforms.Count; index++)
            multimesh.SetInstanceTransform(index, batch.Transforms[index]);

        var batchNode = new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = multimesh,
            MaterialOverride = batch.Material
        };
        AddChild(batchNode);
        _instancedBatchNodes.Add(batchNode);
    }

    private static Transform3D CreateScaledUnitBoxTransform(Vector3 size, Vector3 position) =>
        new(new Basis(Vector3.Right * size.X, Vector3.Up * size.Y, Vector3.Back * size.Z), position);

    private static Aabb ComputeMeshInstanceBounds(Mesh mesh, List<Transform3D> transforms)
    {
        Aabb meshBounds = mesh.GetAabb();
        bool started = false;
        Aabb bounds = default;

        foreach (Transform3D transform in transforms)
        {
            Aabb transformedBounds = TransformAabb(transform, meshBounds);
            if (started)
                bounds = bounds.Merge(transformedBounds);
            else
            {
                bounds = transformedBounds;
                started = true;
            }
        }

        return started ? bounds : new Aabb(Vector3.Zero, Vector3.One);
    }

    /// <summary>
    /// Exact bounds for the unit-box instances, so nothing is culled while the city is
    /// off camera or streamed out of the shadow pass.
    /// </summary>
    private static Aabb ComputeInstanceBounds(List<Transform3D> transforms)
    {
        bool started = false;
        Aabb bounds = default;

        foreach (Transform3D transform in transforms)
        {
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 offset = new Vector3(
                    (corner & 1) == 0 ? -0.5f : 0.5f,
                    (corner & 2) == 0 ? -0.5f : 0.5f,
                    (corner & 4) == 0 ? -0.5f : 0.5f);
                Vector3 point = transform * offset;

                if (started)
                {
                    bounds = bounds.Expand(point);
                }
                else
                {
                    bounds = new Aabb(point, Vector3.Zero);
                    started = true;
                }
            }
        }

        return started ? bounds.Grow(1.0f) : new Aabb(Vector3.Zero, Vector3.One);
    }

    private void GenerateTrackLights()
    {
        int lightCount = Math.Max(0, TrackLightCount);
        if (lightCount == 0) return;

        int columns = CityColumnCount();
        int rows = CityRowCount();
        Vector3 poleSize = new Vector3(0.22f, 5.2f, 0.22f);
        Vector3 headSize = new Vector3(1.1f, 0.3f, 0.55f);
        var candidates = new List<LightCandidate>();

        for (int column = 0; column <= columns; column++)
        {
            float x = VerticalStreetCoordinate(column);
            float xOffset = VerticalStreetWidth(column) * 0.5f + 1.5f;
            for (int row = 0; row <= rows; row++)
            {
                float z = HorizontalStreetCoordinate(row);
                float zOffset = HorizontalStreetWidth(row) * 0.5f + 1.5f;
                AddLightCandidate(candidates, new Vector3(x - xOffset, 0.0f, z - zOffset), new Vector3(1.0f, 0.0f, 1.0f));
                AddLightCandidate(candidates, new Vector3(x + xOffset, 0.0f, z - zOffset), new Vector3(-1.0f, 0.0f, 1.0f));
                AddLightCandidate(candidates, new Vector3(x - xOffset, 0.0f, z + zOffset), new Vector3(1.0f, 0.0f, -1.0f));
                AddLightCandidate(candidates, new Vector3(x + xOffset, 0.0f, z + zOffset), new Vector3(-1.0f, 0.0f, -1.0f));
            }
        }

        for (int i = 0; i < lightCount; i++)
        {
            LightCandidate candidate = candidates[Mathf.Clamp(i * candidates.Count / lightCount, 0, candidates.Count - 1)];
            Vector3 position = candidate.Position;
            Vector3 forward = candidate.Forward.Normalized();
            Vector3 right = Vector3.Up.Cross(forward).Normalized();
            Basis basis = new Basis(right, Vector3.Up, forward).Orthonormalized();
            
            Basis poleBasis = new Basis(basis.X * poleSize.X, basis.Y * poleSize.Y, basis.Z * poleSize.Z);
            _lightPoleBatch.Add(new Transform3D(poleBasis, position + Vector3.Up * 2.6f));

            Basis headBasis = new Basis(basis.X * headSize.X, basis.Y * headSize.Y, basis.Z * headSize.Z);
            Transform3D headTransform = new(headBasis, position + Vector3.Up * 5.35f + forward * 0.85f);
            if (i % 3 == 0)
                _lightHeadAltBatch.Add(headTransform);
            else
                _lightHeadBatch.Add(headTransform);
            
            DistrictRules.DistrictId district = DistrictRules.Classify(position.X, position.Z, MaxHalfX, MaxHalfZ);
            Color lampColor = district switch
            {
                DistrictRules.DistrictId.Harbor => i % 3 == 0 ? new Color(0.22f, 0.98f, 0.84f) : new Color(0.0f, 0.94f, 1.0f),
                DistrictRules.DistrictId.Docks => i % 3 == 0 ? new Color(1.0f, 0.27f, 0.0f) : new Color(1.0f, 0.54f, 0.12f),
                DistrictRules.DistrictId.Ringway => i % 3 == 0 ? new Color(0.66f, 0.33f, 0.97f) : new Color(1.0f, 0.12f, 0.34f),
                _ => i % 3 == 0 ? new Color(0.96f, 0.77f, 0.32f) : new Color(1.0f, 0.18f, 0.48f),
            };
            var light = new OmniLight3D
            {
                LightColor = lampColor,
                LightEnergy = TrackLightEnergy * (i % 3 == 0 ? 0.82f : 1.0f),
                OmniRange = TrackLightRange,
                ShadowEnabled = false,
                Position = position + Vector3.Up * 4.9f + forward * 1.6f
            };
            AddChild(light);
            light.Name = $"TrackLightGlow{i:000}";
        }
    }

    private void GenerateNeonLandmarks()
    {
        string[] messages = { "PAIN", "24H CAB", "NO BRAKES", "FARE//FASTER", "RUSH", "DOWNTOWN" };
        Color[] colors =
        {
            new Color(1.0f, 0.02f, 0.48f),
            new Color(0.0f, 0.88f, 1.0f),
            new Color(1.0f, 0.72f, 0.1f)
        };

        int columns = CityColumnCount();
        int rows = CityRowCount();
        var font = GD.Load<Font>("res://assets/fonts/VT323-Regular.ttf");
        for (int i = 0; i < messages.Length; i++)
        {
            int column = i * 2 % columns;
            int row = (i * 3 + 1) % rows;
            Vector3 center = BlockCenter(column, row);
            var sign = new Label3D
            {
                Name = $"NeonLandmark{i:00}",
                Text = messages[i],
                Font = font,
                FontSize = 72,
                PixelSize = 0.018f,
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                NoDepthTest = false,
                Modulate = colors[i % colors.Length],
                OutlineModulate = new Color(0.025f, 0.01f, 0.06f),
                OutlineSize = 16,
                Position = center + Vector3.Up * (7.5f + i % 2 * 2.0f)
            };
            AddChild(sign);
        }
    }

    private void PlaceBuildings()
    {
        if (_buildingScenes.Length == 0) return;

        int columns = CityColumnCount();
        int rows = CityRowCount();
        int slotsPerBlock = Math.Max(1, BuildingsPerBlockMax);
        int targetBuildingCount = Math.Max(0, BuildingCount);
        int buildingIndex = 0;

        foreach (BuildingLot lot in BuildBuildingLots(columns, rows, slotsPerBlock))
        {
            if (buildingIndex >= targetBuildingCount) break;
            if (TryPlaceBuildingInLot(lot, buildingIndex))
                buildingIndex++;
        }

        if (buildingIndex < targetBuildingCount)
            WarnBuildingCapacity(targetBuildingCount, buildingIndex, columns * rows * slotsPerBlock);
    }

    private IEnumerable<BuildingLot> BuildBuildingLots(int columns, int rows, int slotsPerBlock)
    {
        // Four corners retain the familiar industrial-block composition. The
        // fifth slot is central, allowing non-shop blocks to absorb capacity
        // that a repair bay removes without changing city dimensions or art.
        Vector2[] normalizedSlots =
        {
            // Keep the lots inside the usable core of even the narrowest
            // procedural block.  The imported buildings can have asymmetric
            // local bounds, so the old 0.27 placement pushed valid candidates
            // across an edge after rotation.
            new Vector2(-0.10f, -0.10f),
            new Vector2(0.10f, -0.10f),
            new Vector2(-0.10f, 0.10f),
            new Vector2(0.10f, 0.10f),
            Vector2.Zero
        };

        var blocks = new List<(int Column, int Row)>(columns * rows);
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
                blocks.Add((column, row));
        }

        // A seeded start offset gives every seed a stable layout while each pass
        // still touches every city block before returning for another lot.
        int start = blocks.Count > 0 ? _rng.RandiRange(0, blocks.Count - 1) : 0;
        for (int slot = 0; slot < slotsPerBlock; slot++)
        {
            Vector2 normalized = normalizedSlots[Mathf.Min(slot, normalizedSlots.Length - 1)];
            for (int offset = 0; offset < blocks.Count; offset++)
            {
                (int column, int row) = blocks[(start + offset) % blocks.Count];
                Vector2 interior = BlockInteriorSize(column, row);
                Vector3 position = BlockCenter(column, row) + new Vector3(
                    normalized.X * interior.X,
                    0.0f,
                    normalized.Y * interior.Y);
                yield return new BuildingLot(column, row, slot, position);
            }
        }
    }

    private bool TryPlaceBuildingInLot(BuildingLot lot, int buildingIndex)
    {
        var scene = _buildingScenes[_rng.RandiRange(0, _buildingScenes.Length - 1)];
        var building = scene.Instantiate<Node3D>();
        float jitterLimit = Mathf.Min(BuildingJitter * 0.02f, Mathf.Min(BlockInteriorSize(lot.Column, lot.Row).X, BlockInteriorSize(lot.Column, lot.Row).Y) * 0.01f);

        building.Position = lot.Position + new Vector3(
            _rng.RandfRange(-jitterLimit, jitterLimit),
            0.0f,
            _rng.RandfRange(-jitterLimit, jitterLimit));
        building.Rotation = new Vector3(0.0f, OrthogonalRotation() + _rng.RandfRange(-0.06f, 0.06f), 0.0f);
        ScaleAndGroundNode(building, RandomRangeOrdered(BuildingFootprintMin, BuildingFootprintMax));

        if (!TryGetLocalVisualBounds(building, out Aabb bounds))
        {
            building.Free();
            return false;
        }

        Footprint footprint = Footprint.FromBounds(bounds);
        bool outsideBlock = !BlockFootprint(lot.Column, lot.Row).Contains(footprint);
        bool overlapsShop = _repairShopFootprints.Any(shop => shop.Intersects(footprint));
        if (outsideBlock || overlapsShop)
        {
            building.Free();
            return false;
        }

        if (TryCollectSceneMeshTransforms(building, out List<SceneMeshTransform> visualMeshes))
        {
            AddSceneMeshTransforms(visualMeshes);
            StripBatchedSceneMeshes(building);
            AddChild(building);
            building.Name = $"BuildingBlock{lot.Column:00}_{lot.Row:00}_{lot.Slot:00}_{buildingIndex:000}";
        }
        else
        {
            AddChild(building);
            building.Name = $"BuildingBlock{lot.Column:00}_{lot.Row:00}_{lot.Slot:00}_{buildingIndex:000}";
        }

        AddStreetCanopy(lot, bounds);
        AddBuildingCollision(bounds, buildingIndex);
        return true;
    }

    private void AddStreetCanopy(BuildingLot lot, Aabb bounds)
    {
        // Each corner faces a different street. Reuse the trim and lamp
        // batches so the marquees need no extra nodes, lights or draws.
        if (lot.Slot >= 4 || bounds.Size.Y < 3.4f) return;
        Vector3 outwards = lot.Slot switch
        {
            0 => Vector3.Forward,
            1 => Vector3.Right,
            2 => Vector3.Left,
            _ => Vector3.Back
        };
        Vector3 across = Vector3.Up.Cross(outwards);
        float width = Mathf.Min(6.2f, across.Abs().Dot(bounds.Size) * 0.78f);
        float depth = outwards.Abs().Dot(bounds.Size);
        if (width < 3.1f || depth < 3.0f) return;
        float height = Mathf.Min(3.7f, bounds.Size.Y * 0.85f);
        Vector3 face = bounds.GetCenter() + outwards * (depth * 0.5f);
        face.Y = height;
        Vector3 span = across.Abs() * width;
        Vector3 canopy = span + outwards.Abs() * 2.0f + Vector3.Up * 0.20f;
        Vector3 center = face - outwards * 0.32f;
        Vector3 trimSize = span + outwards.Abs() * 0.13f + Vector3.Up * 0.16f;
        Vector3 trimCenter = face + outwards * 0.71f;
        var roofBounds = new Aabb(center - canopy * 0.5f, canopy);
        var trimBounds = new Aabb(trimCenter - trimSize * 0.5f, trimSize);
        var area = Footprint.FromBounds(roofBounds.Merge(trimBounds));
        if (!BlockFootprint(lot.Column, lot.Row).Contains(area) || _repairShopFootprints.Any(shop => shop.Intersects(area)))
            return;

        var fascia = (lot.Column + lot.Row + lot.Slot) % 2 == 0 ? _lightHeadBatch : _lightHeadAltBatch;
        _lightPoleBatch.Add(CreateScaledUnitBoxTransform(canopy, center));
        fascia.Add(CreateScaledUnitBoxTransform(trimSize, trimCenter));
        // Anchor both ends even on the recessed fronts of the warehouse kit.
        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 post = face + across * (side * (width * 0.5f - 0.22f)) - outwards * 0.12f;
            post.Y = height * 0.5f;
            _lightPoleBatch.Add(CreateScaledUnitBoxTransform(new Vector3(0.18f, height, 0.18f), post));
        }
    }

    private void GenerateStreetPalms()
    {
        // The skyline follows the camera. Street trees belong to the static
        // blocks, so they stay anchored at corners and hide with the city.
        using var rng = new RandomNumberGenerator { Seed = _rng.Seed + 317 };
        var palms = new List<Transform3D>();
        for (int row = 0; row < CityRowCount(); row++)
        for (int column = 0; column < CityColumnCount(); column++)
        {
            var block = BlockFootprint(column, row);
            if (block.Max.X - block.Min.X < 9f || block.Max.Y - block.Min.Y < 9f) continue;
            for (int corner = 0; corner < 2; corner++)
            {
                bool east = (row + column + corner) % 2 == 0;
                float x = east ? block.Max.X - 0.86f : block.Min.X + 0.86f;
                float z = corner == 0 ? block.Min.Y + 4f : block.Max.Y - 4f;
                var center = new Vector2(x, z);
                var trunk = new Footprint(center - Vector2.One, center + Vector2.One);
                if (_repairShopFootprints.Any(shop => shop.Intersects(trunk))) continue;
                float scale = rng.RandfRange(0.84f, 1.26f);
                var basis = new Basis(Vector3.Up, rng.RandfRange(0f, Mathf.Tau)) * Basis.FromScale(Vector3.One * scale);
                palms.Add(new Transform3D(basis, new Vector3(x, -0.10f, z)));
            }
        }
        DistantSkyline.AddPalmBand(this, "StreetPalms", palms,
            new Aabb(new Vector3(CityMinX() - 6f, -1f, CityMinZ() - 6f),
                new Vector3(CityWidth() + 12f, 16f, CityDepth() + 12f)));
    }

    private void WarnBuildingCapacity(int requested, int generated, int candidateCapacity)
    {
        if (_buildingCapacityWarningEmitted) return;

        _buildingCapacityWarningEmitted = true;
        BuildingCapacityWarningCount++;
        GD.PushWarning($"TrackBuilder: building capacity reached; requested {requested}, generated {generated}, candidate capacity {candidateCapacity}.");
    }

    private Footprint BlockFootprint(int column, int row)
    {
        float x0 = VerticalStreetCoordinate(column) + VerticalStreetWidth(column) * 0.5f;
        float x1 = VerticalStreetCoordinate(column + 1) - VerticalStreetWidth(column + 1) * 0.5f;
        float z0 = HorizontalStreetCoordinate(row) + HorizontalStreetWidth(row) * 0.5f;
        float z1 = HorizontalStreetCoordinate(row + 1) - HorizontalStreetWidth(row + 1) * 0.5f;
        return new Footprint(new Vector2(x0, z0), new Vector2(x1, z1));
    }

    private void AddBuildingCollision(Aabb bounds, int buildingIndex)
    {
        Vector3 size = bounds.Size;
        size.X = Mathf.Max(1.0f, size.X * 0.86f);
        size.Y = Mathf.Max(1.5f, size.Y);
        size.Z = Mathf.Max(1.0f, size.Z * 0.86f);

        var body = new StaticBody3D
        {
            Name = $"WorldCollider{buildingIndex:000}",
            Position = bounds.GetCenter(),
            CollisionLayer = 1,
            CollisionMask = 0
        };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        AddChild(body);
    }

    private void PlaceDecorations()
    {
        if (_decorationScenes.Length == 0) return;
        int columns = CityColumnCount();
        int rows = CityRowCount();

        for (int i = 0; i < DecorationCount; i++)
        {
            int column = _rng.RandiRange(0, columns - 1);
            int row = _rng.RandiRange(0, rows - 1);
            if (IsRepairShopSlot(column, row)) { i--; continue; }
            Vector3 blockCenter = BlockCenter(column, row);
            Vector2 blockSize = BlockInteriorSize(column, row);

            var scene = _decorationScenes[_rng.RandiRange(0, _decorationScenes.Length - 1)];
            var deco = scene.Instantiate<Node3D>();
            deco.Position = blockCenter + new Vector3(
                _rng.RandfRange(-blockSize.X * 0.34f, blockSize.X * 0.34f),
                0.0f,
                _rng.RandfRange(-blockSize.Y * 0.34f, blockSize.Y * 0.34f)
            );
            deco.Rotation = new Vector3(0.0f, OrthogonalRotation() + _rng.RandfRange(-0.12f, 0.12f), 0.0f);
            ScaleAndGroundNode(deco, RandomRangeOrdered(DecorationFootprintMin, DecorationFootprintMax));
            if (TryCollectSceneMeshTransforms(deco, out List<SceneMeshTransform> visualMeshes))
            {
                AddSceneMeshTransforms(visualMeshes);
                StripBatchedSceneMeshes(deco);
                AddChild(deco);
                deco.Name = $"Decoration{i:000}";
            }
            else
            {
                AddChild(deco);
                deco.Name = $"Decoration{i:000}";
            }
        }
    }

    private static void StripBatchedSceneMeshes(Node node)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is MeshInstance3D)
                child.Free();
            else
                StripBatchedSceneMeshes(child);
        }
    }

    private void AddSceneMeshTransforms(List<SceneMeshTransform> visualMeshes)
    {
        foreach (SceneMeshTransform visualMesh in visualMeshes)
        {
            ulong meshId = visualMesh.Mesh.GetInstanceId();
            ulong materialId = visualMesh.Material?.GetInstanceId() ?? 0UL;
            var key = (meshId, materialId);

            if (!_sceneMeshBatches.TryGetValue(key, out SceneMeshBatch batch))
            {
                batch = new SceneMeshBatch(visualMesh.Mesh, visualMesh.Material);
                _sceneMeshBatches.Add(key, batch);
            }

            batch.Transforms.Add(visualMesh.Transform);
        }
    }

    private static bool TryCollectSceneMeshTransforms(Node3D root, out List<SceneMeshTransform> visualMeshes)
    {
        visualMeshes = new List<SceneMeshTransform>();
        bool hasMesh = false;
        bool canBatch = CollectSceneMeshTransforms(root, Transform3D.Identity, true, visualMeshes, ref hasMesh);
        return canBatch && hasMesh;
    }

    private static bool CollectSceneMeshTransforms(
        Node node,
        Transform3D parentTransform,
        bool parentVisible,
        List<SceneMeshTransform> visualMeshes,
        ref bool hasMesh)
    {
        Transform3D localTransform = parentTransform;
        bool visible = parentVisible;
        if (node is Node3D node3D)
        {
            localTransform = parentTransform * node3D.Transform;
            visible &= node3D.Visible;
        }

        if (node is MeshInstance3D meshInstance)
        {
            if (!visible)
                return true;

            hasMesh = true;
            if (meshInstance.Mesh == null || meshInstance.MaterialOverlay != null)
                return false;

            for (int surface = 0; surface < meshInstance.Mesh.GetSurfaceCount(); surface++)
            {
                if (meshInstance.GetSurfaceOverrideMaterial(surface) != null)
                    return false;
            }

            visualMeshes.Add(new SceneMeshTransform(meshInstance.Mesh, meshInstance.MaterialOverride, localTransform));
        }
        else if (node is GeometryInstance3D)
        {
            return false;
        }

        foreach (Node child in node.GetChildren())
        {
            if (!CollectSceneMeshTransforms(child, localTransform, visible, visualMeshes, ref hasMesh))
                return false;
        }

        return true;
    }

    private void BuildCityLayout()
    {
        int columns = CityColumnCount();
        int rows = CityRowCount();

        _blockWidths = BuildBlockSizes(columns);
        _blockDepths = BuildBlockSizes(rows);
        _verticalStreetWidths = BuildStreetWidths(columns + 1, columns);
        _horizontalStreetWidths = BuildStreetWidths(rows + 1, rows);
        _verticalStreetCenters = BuildStreetCenters(_blockWidths, _verticalStreetWidths);
        _horizontalStreetCenters = BuildStreetCenters(_blockDepths, _horizontalStreetWidths);
    }

    private float[] BuildBlockSizes(int blockCount)
    {
        var sizes = new float[blockCount];
        float jitter = Mathf.Max(0.0f, CityBlockSizeJitter);

        for (int i = 0; i < blockCount; i++)
        {
            float centerBias = 1.0f - 0.08f * DowntownWeight(i, blockCount);
            sizes[i] = Mathf.Max(16.0f, CityBlockSize * centerBias + _rng.RandfRange(-jitter, jitter));
        }

        return sizes;
    }

    private float[] BuildStreetWidths(int streetCount, int blockCount)
    {
        var widths = new float[streetCount];
        float sideMin = Mathf.Min(SideStreetMinWidthMultiplier, SideStreetMaxWidthMultiplier);
        float sideMax = Mathf.Max(SideStreetMinWidthMultiplier, SideStreetMaxWidthMultiplier);

        for (int i = 0; i < streetCount; i++)
        {
            bool isPerimeter = i == 0 || i == streetCount - 1;
            bool isMainAvenue = IsPrimaryAvenue(i, blockCount);
            float multiplier = isMainAvenue
                ? MainAvenueWidthMultiplier
                : _rng.RandfRange(sideMin, sideMax);

            if (isPerimeter)
                multiplier = Mathf.Max(multiplier, 1.05f);

            widths[i] = Mathf.Max(8.0f, TrackWidth * multiplier);
        }

        return widths;
    }

    private static float[] BuildStreetCenters(float[] blockSizes, float[] streetWidths)
    {
        var centers = new float[streetWidths.Length];

        for (int i = 1; i < streetWidths.Length; i++)
        {
            centers[i] = centers[i - 1]
                + streetWidths[i - 1] * 0.5f
                + blockSizes[i - 1]
                + streetWidths[i] * 0.5f;
        }

        float minEdge = centers[0] - streetWidths[0] * 0.5f;
        float maxEdge = centers[^1] + streetWidths[^1] * 0.5f;
        float centerOffset = (minEdge + maxEdge) * 0.5f;

        for (int i = 0; i < centers.Length; i++)
            centers[i] -= centerOffset;

        return centers;
    }

    private bool IsPrimaryAvenue(int streetIndex, int blockCount)
    {
        float cityMid = blockCount * 0.5f;
        return Mathf.Abs(streetIndex - cityMid) < 0.75f;
    }

    private float DowntownWeight(int index, int count)
    {
        if (count <= 1) return 1.0f;

        float center = (count - 1) * 0.5f;
        float distance = Mathf.Abs(index - center) / Mathf.Max(1.0f, center);
        return 1.0f - Mathf.Clamp(distance, 0.0f, 1.0f);
    }

    private void AddLaneDashes(bool horizontal, float fixedCoordinate, float start, float end, float[] crossingCenters, float[] crossingWidths)
    {
        float dashSpacing = 8.0f;
        float dashLength = horizontal ? 3.2f : 3.0f;

        for (float position = start + dashSpacing * 0.5f; position < end; position += dashSpacing)
        {
            if (IsNearIntersection(position, crossingCenters, crossingWidths))
                continue;

            Vector3 size = horizontal ? new Vector3(dashLength, 0.035f, 0.24f) : new Vector3(0.24f, 0.035f, dashLength);
            Vector3 dashPosition = horizontal
                ? new Vector3(position, 0.085f, fixedCoordinate)
                : new Vector3(fixedCoordinate, 0.085f, position);

            _laneMarkerBatch.Add(new Transform3D(Basis.FromScale(size), dashPosition));
        }
    }

    private static bool IsNearIntersection(float position, float[] crossingCenters, float[] crossingWidths)
    {
        for (int i = 0; i < crossingCenters.Length; i++)
        {
            if (Mathf.Abs(position - crossingCenters[i]) < crossingWidths[i] * 0.62f)
                return true;
        }

        return false;
    }

    private void AddCurbSegment(Vector3 size, Vector3 position, string name)
    {
        var transform = new Transform3D(Basis.FromScale(size), position);
        if (StableNameIndex(name) % 2 == 0)
            _curbWhiteBatch.Add(transform);
        else
            _curbRedBatch.Add(transform);
    }

    private void AddCrosswalk(Vector3 size, Vector3 position, string name)
    {
        _crosswalkBatch.Add(new Transform3D(Basis.FromScale(size), position));
    }

    private static void AddLightCandidate(List<LightCandidate> candidates, Vector3 position, Vector3 forward)
    {
        candidates.Add(new LightCandidate(position, forward.Normalized()));
    }

    private Vector3 BlockCenter(int column, int row)
    {
        float x0 = VerticalStreetCoordinate(column) + VerticalStreetWidth(column) * 0.5f;
        float x1 = VerticalStreetCoordinate(column + 1) - VerticalStreetWidth(column + 1) * 0.5f;
        float z0 = HorizontalStreetCoordinate(row) + HorizontalStreetWidth(row) * 0.5f;
        float z1 = HorizontalStreetCoordinate(row + 1) - HorizontalStreetWidth(row + 1) * 0.5f;
        return new Vector3((x0 + x1) * 0.5f, 0.0f, (z0 + z1) * 0.5f);
    }

    private Vector2 BlockInteriorSize(int column, int row)
    {
        float x0 = VerticalStreetCoordinate(column) + VerticalStreetWidth(column) * 0.5f;
        float x1 = VerticalStreetCoordinate(column + 1) - VerticalStreetWidth(column + 1) * 0.5f;
        float z0 = HorizontalStreetCoordinate(row) + HorizontalStreetWidth(row) * 0.5f;
        float z1 = HorizontalStreetCoordinate(row + 1) - HorizontalStreetWidth(row + 1) * 0.5f;
        return new Vector2(Mathf.Max(2.0f, x1 - x0), Mathf.Max(2.0f, z1 - z0));
    }

    private Vector3 BuildingSlotOffset(int column, int row, int slot)
    {
        Vector2 blockSize = BlockInteriorSize(column, row);
        float xSign = slot % 2 == 0 ? -1.0f : 1.0f;
        float zSign = slot / 2 % 2 == 0 ? -1.0f : 1.0f;
        float marginX = Mathf.Max(2.0f, Mathf.Min(BuildingSetback, blockSize.X * 0.2f));
        float marginZ = Mathf.Max(2.0f, Mathf.Min(BuildingSetback, blockSize.Y * 0.2f));

        return new Vector3(
            xSign * Mathf.Max(0.0f, blockSize.X * 0.25f - marginX * 0.25f) + _rng.RandfRange(-BuildingJitter, BuildingJitter) * 0.35f,
            0.0f,
            zSign * Mathf.Max(0.0f, blockSize.Y * 0.25f - marginZ * 0.25f) + _rng.RandfRange(-BuildingJitter, BuildingJitter) * 0.35f
        );
    }

    private float OrthogonalRotation()
    {
        return _rng.RandiRange(0, 3) * Mathf.Pi * 0.5f;
    }

    private static int StableNameIndex(string name)
    {
        int result = 0;
        for (int i = 0; i < name.Length; i++)
        {
            if (char.IsDigit(name[i]))
                result = result * 10 + name[i] - '0';
        }

        return result;
    }

    private int CityColumnCount()
    {
        return Math.Max(1, CityColumns);
    }

    private int CityRowCount()
    {
        return Math.Max(1, CityRows);
    }

    private float VerticalStreetCoordinate(int column)
    {
        return _verticalStreetCenters[Mathf.Clamp(column, 0, _verticalStreetCenters.Length - 1)];
    }

    private float HorizontalStreetCoordinate(int row)
    {
        return _horizontalStreetCenters[Mathf.Clamp(row, 0, _horizontalStreetCenters.Length - 1)];
    }

    private float VerticalStreetWidth(int column)
    {
        return _verticalStreetWidths[Mathf.Clamp(column, 0, _verticalStreetWidths.Length - 1)];
    }

    private float HorizontalStreetWidth(int row)
    {
        return _horizontalStreetWidths[Mathf.Clamp(row, 0, _horizontalStreetWidths.Length - 1)];
    }

    private float CityMinX()
    {
        return _verticalStreetCenters[0] - _verticalStreetWidths[0] * 0.5f;
    }

    private float CityMaxX()
    {
        return _verticalStreetCenters[^1] + _verticalStreetWidths[^1] * 0.5f;
    }

    private float CityMinZ()
    {
        return _horizontalStreetCenters[0] - _horizontalStreetWidths[0] * 0.5f;
    }

    private float CityMaxZ()
    {
        return _horizontalStreetCenters[^1] + _horizontalStreetWidths[^1] * 0.5f;
    }

    private float CityCenterX()
    {
        return (CityMinX() + CityMaxX()) * 0.5f;
    }

    private float CityCenterZ()
    {
        return (CityMinZ() + CityMaxZ()) * 0.5f;
    }

    private float CityWidth()
    {
        return CityMaxX() - CityMinX();
    }

    private float CityDepth()
    {
        return CityMaxZ() - CityMinZ();
    }

    private float RandomRangeOrdered(float min, float max)
    {
        float orderedMin = Mathf.Min(min, max);
        float orderedMax = Mathf.Max(min, max);
        return _rng.RandfRange(orderedMin, orderedMax);
    }

    private static void ScaleAndGroundNode(Node3D node, float targetFootprint)
    {
        if (targetFootprint <= 0.0f) return;

        if (TryGetLocalVisualBounds(node, out Aabb bounds) == false) return;

        float footprint = Mathf.Max(bounds.Size.X, bounds.Size.Z);
        if (footprint <= 0.001f) return;

        float scale = targetFootprint / footprint;
        node.Scale *= scale;
        node.Position += Vector3.Up * -bounds.Position.Y * scale;
    }

    private static bool TryGetLocalVisualBounds(Node root, out Aabb bounds)
    {
        bool hasBounds = false;
        bounds = new Aabb();
        AccumulateVisualBounds(root, Transform3D.Identity, ref bounds, ref hasBounds);
        return hasBounds;
    }

    private static void AccumulateVisualBounds(Node node, Transform3D parentTransform, ref Aabb bounds, ref bool hasBounds)
    {
        Transform3D localTransform = parentTransform;
        if (node is Node3D node3D)
            localTransform = parentTransform * node3D.Transform;

        if (node is MeshInstance3D meshInstance && meshInstance.Mesh != null)
        {
            Aabb transformedBounds = TransformAabb(localTransform, meshInstance.GetAabb());
            if (hasBounds)
                bounds = bounds.Merge(transformedBounds);
            else
            {
                bounds = transformedBounds;
                hasBounds = true;
            }
        }

        foreach (Node child in node.GetChildren())
            AccumulateVisualBounds(child, localTransform, ref bounds, ref hasBounds);
    }

    private static Aabb TransformAabb(Transform3D transform, Aabb aabb)
    {
        Vector3 start = aabb.Position;
        Vector3 end = aabb.Position + aabb.Size;
        Vector3 min = new(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
        Vector3 max = new(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);

        for (int x = 0; x <= 1; x++)
        {
            for (int y = 0; y <= 1; y++)
            {
                for (int z = 0; z <= 1; z++)
                {
                    Vector3 point = transform * new Vector3(
                        x == 0 ? start.X : end.X,
                        y == 0 ? start.Y : end.Y,
                        z == 0 ? start.Z : end.Z
                    );

                    min = new Vector3(
                        Mathf.Min(min.X, point.X),
                        Mathf.Min(min.Y, point.Y),
                        Mathf.Min(min.Z, point.Z)
                    );
                    max = new Vector3(
                        Mathf.Max(max.X, point.X),
                        Mathf.Max(max.Y, point.Y),
                        Mathf.Max(max.Z, point.Z)
                    );
                }
            }
        }

        return new Aabb(min, max - min);
    }

    private readonly record struct LightCandidate(Vector3 Position, Vector3 Forward);
}
