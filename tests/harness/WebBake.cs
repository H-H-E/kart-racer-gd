using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using File = System.IO.File;

// Runs only in the headless content build. Capture transforms before handing
// them to the renderer, since the dummy display driver cannot read them back.
public partial class WebBake : Node
{
    private const string Folder = "res://web/public/game/";
    private readonly List<object> _groups = new();
    private readonly List<object> _blocks = new();
    private readonly Node3D _library = new();
    private readonly Dictionary<(ulong,ulong),string> _ids = new();

    private static float[] Matrix(Transform3D t) => new[] {
        t.Basis.X.X,t.Basis.X.Y,t.Basis.X.Z, t.Basis.Y.X,t.Basis.Y.Y,t.Basis.Y.Z,
        t.Basis.Z.X,t.Basis.Z.Y,t.Basis.Z.Z,t.Origin.X,t.Origin.Y,t.Origin.Z };

    private void Batch(string name, Mesh mesh, Material mat, IEnumerable<Transform3D> transforms)
    {
        var key = (mesh.GetInstanceId(), mat?.GetInstanceId() ?? 0);
        if (!_ids.TryGetValue(key, out var id))
        {
            id = $"part{_ids.Count}";
            _ids.Add(key,id);
            _library.AddChild(new MeshInstance3D { Name=id, Mesh=mesh,
                MaterialOverride = mat is ShaderMaterial ? null : mat });
        }
        _groups.Add(new { id, name, matrices=transforms.Select(Matrix).ToArray() });
    }

    private void Collect(Node root)
    {
        if (root is CollisionShape3D { Shape:BoxShape3D box, Disabled:false } c && c.GetParent() is StaticBody3D)
        {
            var bounds = c.GlobalTransform * new Aabb(-box.Size / 2, box.Size);
            var p = bounds.GetCenter();
            if(bounds.End.Y > 0.35f)
                _blocks.Add(new {x=p.X,z=p.Z,w=bounds.Size.X,d=bounds.Size.Z});
        }
        if (root is MeshInstance3D m && m.Mesh != null && m.IsVisibleInTree())
            Batch(m.Name,m.Mesh,m.MaterialOverride,new[]{m.GlobalTransform});
        foreach(var child in root.GetChildren()) Collect(child);
    }

    private static object Settings(object item) => item.GetType().GetFields()
        .Where(f=>f.GetCustomAttribute<ExportAttribute>() != null && f.FieldType.IsPrimitive)
        .ToDictionary(f=>f.Name,f=>f.GetValue(item));

    public int Bake()
    {
        try
        {
            System.IO.Directory.CreateDirectory(ProjectSettings.GlobalizePath(Folder));
            var game = GD.Load<PackedScene>("res://default_3d.tscn").Instantiate();
            var track = game.GetNode<TrackBuilder>("TrackBuilder");
            track.BatchObserver = Batch;
            track.Owner = null;
            game.RemoveChild(track);
            AddChild(track);
            Collect(track);
            foreach (string kind in new[]{"fastback","estate","courier","pursuit","wreck","barricade","cargo"})
                Batch("fleet-"+kind, GD.Load<ArrayMesh>($"res://assets/highway/{kind}.res"),null,new[]{Transform3D.Identity});
            var intersections = track.IntersectionPositions;
            float maxHalfX = intersections.Count > 0 ? intersections.Max(v => Math.Abs(v.X)) : 120.0f;
            float maxHalfZ = intersections.Count > 0 ? intersections.Max(v => Math.Abs(v.Z)) : 80.0f;
            var config = new {
                road=Settings(new EndlessRoadSettings()), taxi=Settings(game.GetNode<TaxiMode>("Modes/TaxiMode")),
                kart=Settings(game.GetNode<Kart>("Kart")), track=Settings(track),
                progression=new {
                    ProgressionRules.BountyCashReward,
                    ProgressionRules.BountyScrapReward,
                    ProgressionRules.BountyXpReward,
                    ProgressionRules.BountyNitrousBoost,
                    ProgressionRules.ThrillBrawlTipPerEvent,
                    ProgressionRules.ThrillBrawlMaxEvents,
                    ProgressionRules.EmpShuntDamage,
                    ProgressionRules.EmpShuntRadius,
                    ProgressionRules.EmpShuntStunSeconds,
                    ProgressionRules.RescuedFareMultiplier
                },
                skills=SkillCatalog.All,
                cabPerks=CabPerkRules.Perks,
                permits=PermitCatalog.All,
                districts=new { names=DistrictRules.DistrictNames, sectorNames=DistrictRules.HighwaySectorNames, maxHalfX, maxHalfZ },
                rivalArchetypes=RivalArchetypeRules.All,
                weapons=new { ammoReloadCost=WeaponCatalog.AmmoReloadCost, craftables=WeaponCatalog.Craftables },
                achievements=new { all=AchievementCatalog.All, dailyTemplates=AchievementCatalog.DailyTemplates },
                cosmetics=new { all=CosmeticCatalog.All, goldenFareChance=LootRollRules.GoldenFareChance, aceRivalChance=LootRollRules.AceRivalChance, pityThreshold=LootRollRules.PityThreshold },
                bossEvents=RaidRules.BossEvents,
                raid=new { waves=RaidRules.RaidWaveCount, waveSeconds=RaidRules.RaidWaveSeconds, pitSeconds=RaidRules.RaidPitSeconds, escortRadius=RaidRules.EscortRadiusMeters },
                mutators=MutatorRules.All,
                cars=Kart.VehicleArchetypes.Select((v,i)=>new {v.Name,v.Subtitle,v.MaxSpeed,v.Acceleration,v.SteeringSpeed,
                    v.DriftChargeMultiplier,v.PanicDampener, unlock=VehicleUnlocks.Get(i)}),
                roads=new { xs=intersections.Select(v=>v.X).Distinct().Order(), zs=intersections.Select(v=>v.Z).Distinct().Order() },
                shops=track.RepairShops.Select(s=>new {x=s.GlobalPosition.X,z=s.GlobalPosition.Z}),
                blocks=_blocks, groups=_groups
            };
            if(intersections.Count<4 || _blocks.Count < 5 || _groups.Count < 10) throw new Exception("Incomplete track export");
            File.WriteAllText(ProjectSettings.GlobalizePath(Folder+"config.json"),JsonSerializer.Serialize(config));
            var document=new GltfDocument();
            var state=new GltfState();
            var err=document.AppendFromScene(_library,state);
            if(err!=Error.Ok) throw new Exception(err.ToString());
            err=document.WriteToFilesystem(state,ProjectSettings.GlobalizePath(Folder+"world.glb"));
            if(err!=Error.Ok) throw new Exception(err.ToString());
            GD.Print($"Web bake: {_ids.Count} meshes, {_groups.Count} groups, {_blocks.Count} colliders.");
            game.Free();
            track.Free();
            return 0;
        }
        catch(Exception e) { GD.PrintErr(e); return 1; }
        finally { _library.Free(); }
    }
}
