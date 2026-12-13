using Godot;
using System.Collections.Generic;

public partial class CrownVictoriaVisual
{
    // Sampled outer edges of the supplied lenses in wrapper space (X, absolute Z).
    // Sharing the contour keeps the reflector, surround and marker flush at the corners.
    private static readonly Vector2[] FrontEdge = {
        new(.215f,1.310f), new(.274f,1.298f), new(.341f,1.287f), new(.384f,1.260f),
        new(.417f,1.233f), new(.441f,1.188f), new(.456f,1.138f), new(.466f,1.078f)
    };
    private static readonly Vector2[] RearEdge = {
        new(.288f,1.314f), new(.326f,1.309f), new(.371f,1.295f), new(.405f,1.272f),
        new(.427f,1.250f), new(.449f,1.206f)
    };

    private readonly List<(Node3D Root, bool Front, int Side)> _fittedLamps = new();
    private StandardMaterial3D _brakeLens;
    private StandardMaterial3D _reverseLens;
    private float _brakeGlow;
    private float _reverseGlow;

    private void BuildFittedLamps()
    {
        if (_parts.TryGetValue("Trunk", out Node3D trunk))
        {
            var plate = new MeshInstance3D
            {
                Name = "FleetPlate",
                Mesh = new BoxMesh { Size = new Vector3(.316f, .155f, .012f) },
                Position = new Vector3(0, -.174f, .957f),
                MaterialOverride = Lens("ecbb54", .16f)
            };
            trunk.AddChild(plate);
            plate.AddChild(new Label3D
            {
                Name = "Registration", Text = "2B72", FontSize = 88,
                OutlineSize = 0, PixelSize = .00112f, Position = Vector3.Back * .008f,
                DoubleSided = false, Modulate = new Color("16182a")
            });
        }
        StandardMaterial3D gasket = Lens("161b23", 0);
        StandardMaterial3D trim = Lens("9fa9b3", 0.04f);
        StandardMaterial3D head = Lens("e0e4dc", 0.23f);
        StandardMaterial3D marker = Lens("f67e1b", 0.22f);
        StandardMaterial3D tail = Lens("9f1023", 0.26f);
        _brakeLens = Lens("cf0914", 0.32f);
        _reverseLens = Lens("c5d2d9", 0.03f);
        foreach (int side in new[] { -1, 1 })
        foreach (bool front in new[] { true, false })
        {
            string id = (front ? "Headlight" : "Taillight") + (side > 0 ? "_L" : "_R");
            if (!_parts.TryGetValue(id, out Node3D source)) continue;
            source.Visible = false;
            Node3D root = new() { Name = "Lens" + id };
            _model.AddChild(root);
            _fittedLamps.Add((root, front, side));

            Vector2[] edge = front ? FrontEdge : RearEdge;
            float mid = front ? .359f : .419f;
            float h = front ? .042f : .058f;
            void Strip(string name, int from, int to, float bottom, float top, float depth, Material material)
            {
                using SurfaceTool surface = new();
                surface.Begin(Mesh.PrimitiveType.Triangles);
                Vector3 Point(int i, float v)
                {
                    float taper = i == edge.Length-1 ? .77f : i == 0 ? .91f : 1f;
                    float z = edge[i].Y - v * (front ? .011f : .006f) + depth;
                    return new Vector3(side * edge[i].X, mid + h * v * taper, front ? z : -z);
                }
                for (int i = from; i < to; i++)
                {
                    Vector3 a = Point(i,bottom), b = Point(i+1,bottom);
                    Vector3 c = Point(i+1,top), d = Point(i,top);
                    if ((side > 0) == front) (b,d) = (d,b);
                    Vector3 normal = (c - a).Cross(b - a).Normalized();
                    foreach (Vector3 vertex in new[] { a,b,c,a,c,d })
                    {
                        surface.SetNormal(normal);
                        surface.AddVertex(vertex);
                    }
                }
                root.AddChild(new MeshInstance3D {
                    Name = name, Mesh = surface.Commit(), MaterialOverride = material,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                });
            }

            int end = edge.Length - 1;
            Strip("Seal", 0,end,-1,1,0,gasket);
            if (front)
            {
                Strip("Trim", 0,end,-.87f,.89f,.0015f,trim);
                Strip("Reflector", 0,4,-.67f,.73f,.003f,head);
                Strip("Indicator", 4,end,-.73f,.76f,.003f,marker);
                Strip("LensSeam", 0,4,-.40f,-.31f,.004f,trim);
                Strip("TopReflector", 0,4,.52f,.70f,.004f,trim);
                Strip("MarkerSeam", 4,end,-.35f,-.25f,.004f,gasket);
            }
            else
            {
                Strip("RedLens", 0,end,-.91f,.93f,.001f,tail);
                Strip("Stop", 0,end,.06f,.79f,.003f,_brakeLens);
                Strip("Reverse", 0,2,-.68f,-.16f,.003f,_reverseLens);
            }
        }
    }

    private static StandardMaterial3D Lens(string hex, float energy) => new()
    {
        AlbedoColor = new Color(hex), Roughness = .23f, Metallic = .12f,
        EmissionEnabled = true, Emission = new Color(hex), EmissionEnergyMultiplier = energy
    };

    private void StepLamps(float dt)
    {
        float speed = _kart.LinearVelocity.Dot(_kart.GlobalBasis.Z);
        bool reversing = speed < -.8f;
        bool braking = (_kart.BrakeInputActive && !reversing) || _kart.CurrentDriftPhase != Kart.DriftPhase.None;
        float brake = Mathf.MoveToward(_brakeGlow, braking ? 1f : 0f, dt * 12f);
        float reverse = Mathf.MoveToward(_reverseGlow, reversing ? 1f : 0f, dt * 8f);
        if (brake != _brakeGlow) _brakeLens.EmissionEnergyMultiplier = .32f + brake * 1.95f;
        if (reverse != _reverseGlow) _reverseLens.EmissionEnergyMultiplier = .03f + reverse * 2f;
        _brakeGlow = brake;
        _reverseGlow = reverse;
    }

    private void BreakFittedLamp(bool front, float side)
    {
        foreach (var lamp in _fittedLamps)
            if (lamp.Front == front && (Mathf.Abs(side) < .12f || lamp.Side * side > 0))
                lamp.Root.Visible = false;
    }

    private void ResetLamps()
    {
        _brakeGlow = _reverseGlow = 0;
        _brakeLens.EmissionEnergyMultiplier = .32f;
        _reverseLens.EmissionEnergyMultiplier = .03f;
        foreach (var lamp in _fittedLamps) lamp.Root.Visible = true;
    }
}
