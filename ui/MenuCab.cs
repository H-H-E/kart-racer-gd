using Godot;
using System.Collections.Generic;

/// <summary>One rendered frame of the selected car for the main menu.</summary>
internal partial class MenuCab : TextureRect
{
    private static readonly Vector2I PreviewSize = new(1100, 550);
    private static readonly Vector3 ViewDirection = new Vector3(.84f, .16f, .65f).Normalized();
    private SubViewport _viewport;
    private Camera3D _camera;
    private Node3D _car;
    private MeshInstance3D _road;
    private ulong _sourceId;
    private int _paint = -1;
    private bool _sign;

    public override void _Ready()
    {
        ExpandMode = ExpandModeEnum.IgnoreSize;
        StretchMode = StretchModeEnum.KeepAspectCentered;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    // The MSAA render target is useful only while choosing a car.
    public void ReleasePreview()
    {
        if (_viewport == null) return;
        Texture = null;
        _viewport.QueueFree();
        _viewport = null;
        _camera = null;
        _car = null;
        _road = null;
        _sourceId = 0;
    }

    public void ShowCar(Kart kart)
    {
        if (!IsInsideTree() || !IsInstanceValid(kart) || !kart.IsInsideTree())
            return;

        Node3D visuals = kart.GetNodeOrNull<Node3D>("VisualContainer");
        if (visuals == null) return;
        Node3D source = visuals.GetNodeOrNull<Node3D>("VehicleOptionVisual") ??
            visuals.GetNodeOrNull<Node3D>("NeonCabVisual");
        if (source == null) return;
        ulong sourceId = source.GetInstanceId();
        if (_sourceId == sourceId && _paint == kart.CrownPaintIndex && _sign == kart.CrownRoofSignVisible)
            return;

        if (_viewport == null) BuildStage();
        foreach (Node child in _car.GetChildren())
        {
            _car.RemoveChild(child);
            child.QueueFree();
        }

        var bounds = new List<Vector3>();
        CopyVisuals(source, source.Transform, bounds);
        if (bounds.Count == 0)
        {
            Texture = null;
            return;
        }

        _sourceId = sourceId;
        _paint = kart.CrownPaintIndex;
        _sign = kart.CrownRoofSignVisible;
        FrameVehicle(bounds);
        Texture = _viewport.GetTexture();
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    private void BuildStage()
    {
        _viewport = new SubViewport
        {
            Name = "MenuCabViewport",
            Size = PreviewSize,
            OwnWorld3D = true,
            TransparentBg = true,
            Msaa3D = Viewport.Msaa.Msaa4X,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled
        };
        AddChild(_viewport);
        _viewport.AddChild(new WorldEnvironment
        {
            Environment = new Environment
            {
                AmbientLightSource = Environment.AmbientSource.Color,
                AmbientLightColor = new Color(.62f, .72f, 1f),
                AmbientLightEnergy = .46f,
                TonemapMode = Environment.ToneMapper.Filmic
            }
        });
        _car = new Node3D { Name = "VehiclePresentation" };
        _viewport.AddChild(_car);

        AddLight("GoldKey", new Vector3(-.15f, .65f, 1f), new Color(1f, .78f, .49f), 1.42f);
        AddLight("CyanFill", new Vector3(1f, .24f, .09f), new Color(.28f, .84f, 1f), .64f);
        AddLight("PinkRim", new Vector3(-.38f, .54f, -1f), new Color(1f, .28f, .55f), 1.42f);

        _camera = new Camera3D { Name = "MenuCabCamera", Fov = 28f, Near = .045f, Far = 80f, Current = true };
        _viewport.AddChild(_camera);

        _road = new MeshInstance3D
        {
            Name = "WetRoadContact",
            Mesh = new PlaneMesh { Size = Vector2.One },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new ShaderMaterial
            {
                RenderPriority = -10,
                Shader = new Shader { Code = @"
shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, fog_disabled;
void fragment() {
    vec2 p = (UV - 0.5) * 2.0;
    vec2 contact_space = p / vec2(0.36, 0.63);
    float contact = 0.81 * exp(-pow(length(contact_space), 4.0));
    float soft = 0.36 * exp(-5.8 * dot(p, p));
    float rain = 0.76 + 0.16 * sin(p.x * 187.0 + p.y * 15.0)
        + 0.08 * sin(p.x * 491.0 - p.y * 35.0);
    vec2 amber = (p - vec2(0.035, -0.34)) * vec2(4.8, 2.3);
    vec2 cyan = (p - vec2(0.40, 0.09)) * vec2(5.6, 2.8);
    vec2 rose = (p - vec2(-0.29, 0.39)) * vec2(5.5, 3.3);
    vec3 bounce = vec3(0.31, 0.12, 0.023) * exp(-dot(amber, amber))
        + vec3(0.026, 0.15, 0.23) * exp(-dot(cyan, cyan))
        + vec3(0.19, 0.026, 0.098) * exp(-dot(rose, rose));
    float feather = 1.0 - smoothstep(0.67, 1.0, max(abs(p.x), abs(p.y)));
    ALBEDO = mix(vec3(0.012, 0.016, 0.04), rain * bounce, 1.0 - contact);
    ALPHA = feather * max(max(contact, soft), 0.26 * length(bounce) * rain);
}" }
            }
        };
        _viewport.AddChild(_road);
    }

    private void AddLight(string name, Vector3 from, Color color, float energy)
    {
        var light = new DirectionalLight3D { Name = name, LightColor = color, LightEnergy = energy };
        _viewport.AddChild(light);
        light.LookAtFromPosition(from, Vector3.Zero);
    }

    private void CopyVisuals(Node source, Transform3D transform, List<Vector3> bounds)
    {
        if (source is Node3D spatial && !spatial.Visible) return;
        if (source is MeshInstance3D mesh && mesh.Mesh != null &&
            mesh.CastShadow != GeometryInstance3D.ShadowCastingSetting.ShadowsOnly)
        {
            var clone = new MeshInstance3D
            {
                Name = mesh.Name,
                Transform = transform,
                Mesh = mesh.Mesh,
                LodBias = 4f,
                MaterialOverride = mesh.MaterialOverride,
                MaterialOverlay = mesh.MaterialOverlay,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
            {
                Material material = mesh.GetSurfaceOverrideMaterial(i);
                if (material != null) clone.SetSurfaceOverrideMaterial(i, material);
            }
            _car.AddChild(clone, true);
            Aabb box = mesh.GetAabb();
            for (int corner = 0; corner < 8; corner++) bounds.Add(transform * box.GetEndpoint(corner));
        }
        else if (source is Label3D label)
        {
            _car.AddChild(new Label3D
            {
                Name = label.Name,
                Transform = transform,
                Text = label.Text,
                Font = label.Font,
                FontSize = label.FontSize,
                PixelSize = label.PixelSize,
                Modulate = label.Modulate,
                OutlineSize = label.OutlineSize,
                OutlineModulate = label.OutlineModulate,
                DoubleSided = label.DoubleSided
            }, true);
        }
        foreach (Node child in source.GetChildren())
        {
            Transform3D relative = child is Node3D child3D ? transform * child3D.Transform : transform;
            CopyVisuals(child, relative, bounds);
        }
    }

    private void FrameVehicle(List<Vector3> points)
    {
        Aabb bounds = new(points[0], Vector3.Zero);
        foreach (Vector3 point in points) bounds = bounds.Expand(point);

        Vector3 center = bounds.GetCenter();
        Vector3 forward = ViewDirection;
        Vector3 right = Vector3.Up.Cross(forward).Normalized();
        Vector3 up = forward.Cross(right);
        _camera.Fov = 28;
        float vertical = Mathf.Tan(Mathf.DegToRad(14f));
        float horizontal = vertical * PreviewSize.X / PreviewSize.Y;
        float distance = 0f;
        foreach (Vector3 point in points)
        {
            Vector3 relative = point - center;
            float depth = forward.Dot(relative);
            distance = Mathf.Max(distance, depth + Mathf.Abs(right.Dot(relative)) / (horizontal * .91f));
            distance = Mathf.Max(distance, depth + Mathf.Abs(up.Dot(relative)) / (vertical * .83f));
        }

        _camera.HOffset = _camera.VOffset = 0;
        _camera.LookAtFromPosition(center + forward * distance, center);
        // Correct the extra perspective weight of the near bumper and reserve pavement below.
        var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        foreach (Vector3 point in points)
        {
            Vector2 projected = _camera.UnprojectPosition(point);
            min = new Vector2(Mathf.Min(min.X, projected.X), Mathf.Min(min.Y, projected.Y));
            max = new Vector2(Mathf.Max(max.X, projected.X), Mathf.Max(max.Y, projected.Y));
        }
        // Fit the projected silhouette after allowing for perspective.
        Vector2 extent = (max - min) / (Vector2)PreviewSize;
        float fit = Mathf.Max(extent.X / 0.87f, extent.Y / 0.754f);
        _camera.Fov = Mathf.RadToDeg(2f * Mathf.Atan(vertical * fit));
        Vector2 projectedCenter = (min + max) * .5f;
        float unitsPerPixel = 2f * vertical * distance / PreviewSize.Y;
        _camera.HOffset = (projectedCenter.X - PreviewSize.X * .5f) * unitsPerPixel;
        _camera.VOffset = (PreviewSize.Y * (.50f - .038f * fit) - projectedCenter.Y) * unitsPerPixel;

        _road.Position = new Vector3(center.X, bounds.Position.Y - .012f, center.Z);
        _road.Scale = new Vector3(bounds.Size.X * 2.35f, 1f, bounds.Size.Z * 1.65f);
    }
}
