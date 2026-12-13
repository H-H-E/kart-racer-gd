using Godot;
using System;
using System.Collections.Generic;

/// <summary>Per-car paint, dent morphs and detachable Crown Victoria panels.</summary>
public partial class CrownVictoriaVisual : Node3D
{
    private static readonly string[] PaintTextures =
    {
        "",
        "res://assets/crown-victoria/taxi_basecolor_midnight.res",
        "res://assets/crown-victoria/taxi_basecolor_ivory.res"
    };

    private readonly Dictionary<string, Node3D> _parts = new();
    private readonly Dictionary<string, (Node Parent, Transform3D Transform)> _rest = new();
    private readonly Dictionary<string, float> _dents = new();
    private readonly Dictionary<string, RigidBody3D> _debris = new();
    private readonly HashSet<string> _pendingDetach = new();
    private readonly HashSet<string> _brokenGlass = new();
    private Kart _kart;
    private Node3D _model;
    private int _appliedPaint = -1;

    public override void _ExitTree() => CleanupDebris();

    public override void _Process(double delta)
    {
        if (_kart == null) return;
        StepMotion((float)delta);
        StepLamps((float)delta);
    }

    public void Bind(Kart kart, Node3D model, int paint, bool roofSignVisible)
    {
        _kart = kart;
        _model = model;
        CollectParts(model);
        foreach (var (name, part) in _parts)
            _rest[name] = (part.GetParent(), part.Transform);
        BuildFittedLamps();
        if (_parts.TryGetValue("RoofSign", out Node3D sign))
            foreach (int side in new[] { -1, 1 })
                sign.AddChild(new Label3D
                {
                    Name = side > 0 ? "TaxiLeft" : "TaxiRight",
                    Text = "T A X I", FontSize = 96, OutlineSize = 0, PixelSize = .00225f,
                    Modulate = new Color(1f, .82f, .32f), DoubleSided = false,
                    Position = new Vector3(side * .104f, .031f, 0),
                    Rotation = new Vector3(-.41f, side * Mathf.Pi / 2, 0)
                });
        SetProcess(kart != null);
        if (kart != null) InitMotion();
        SetPaint(paint);
        SetRoofSignVisible(roofSignVisible);
    }

    private void CollectParts(Node node)
    {
        foreach (Node child in node.GetChildren())
        {
            string name = child.Name.ToString();
            if (child is Node3D part && name.StartsWith("LOD0_", StringComparison.Ordinal))
                _parts[name.Substring(5)] = part;
            CollectParts(child);
        }
    }

    public void SetPaint(int index)
    {
        if (_model == null) return;
        index = Mathf.PosMod(index, PaintTextures.Length);
        if (_appliedPaint == index) return;
        _appliedPaint = index;
        string path = PaintTextures[index];
        Texture2D texture = path.Length == 0 ? null : GD.Load<Texture2D>(path);
        // The entire car, including detached panels, shares one paint atlas.
        StandardMaterial3D finish = null;
        foreach (Node3D part in _parts.Values)
        {
            if (part is not MeshInstance3D mesh || mesh.Mesh == null) continue;
            for (int surface = 0; surface < mesh.Mesh.GetSurfaceCount(); surface++)
            {
                if (mesh.Mesh.SurfaceGetMaterial(surface) is not StandardMaterial3D source ||
                    source.AlbedoTexture == null) continue;
                if (finish == null)
                {
                    finish = (StandardMaterial3D)source.Duplicate();
                    if (texture != null) finish.AlbedoTexture = texture;
                    finish.TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic;
                    finish.Roughness = .86f;
                }
                mesh.SetSurfaceOverrideMaterial(surface, finish);
            }
        }
    }

    public void SetRoofSignVisible(bool visible)
    {
        if (_parts.TryGetValue("RoofSign", out Node3D sign) && !_debris.ContainsKey("RoofSign"))
            sign.Visible = visible;
    }
}
