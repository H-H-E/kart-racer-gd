using Godot;

// Shared for a highway run. Warm every mesh before the countdown finishes.
internal sealed class HighwayFleet
{
    private static readonly string[] Paint =
        { "d94868", "f69339", "1ac9c6", "f7cb53", "836ee8", "6ba6ff", "d5e4ee", "f260a9" };
    private readonly ArrayMesh[] _cars =
    {
        GD.Load<ArrayMesh>("res://assets/highway/fastback.res"),
        GD.Load<ArrayMesh>("res://assets/highway/estate.res"),
        GD.Load<ArrayMesh>("res://assets/highway/courier.res"),
        GD.Load<ArrayMesh>("res://assets/highway/pursuit.res")
    };
    private readonly ShaderMaterial[] _finishes = new ShaderMaterial[Paint.Length + 1];
    private readonly ArrayMesh _wreck = GD.Load<ArrayMesh>("res://assets/highway/wreck.res");
    private readonly ArrayMesh _barricade = GD.Load<ArrayMesh>("res://assets/highway/barricade.res");
    private readonly ArrayMesh _cargo = GD.Load<ArrayMesh>("res://assets/highway/cargo.res");

    public void EquipObstacle(MeshInstance3D body, EndlessRoadTraffic.TrafficKind kind)
    {
        body.Mesh = kind switch
        {
            EndlessRoadTraffic.TrafficKind.Wreck => _wreck,
            EndlessRoadTraffic.TrafficKind.Barricade => _barricade,
            EndlessRoadTraffic.TrafficKind.Debris => _cargo,
            _ => throw new System.ArgumentOutOfRangeException(nameof(kind))
        };
        // These meshes have no paint mask. Reuse an existing fleet material.
        body.MaterialOverride = _finishes[0];
    }

    public HighwayFleet()
    {
        var shader = GD.Load<Shader>("res://assets/shader/traffic.gdshader");
        for (int i = 0; i < _finishes.Length; i++)
        {
            var mat = new ShaderMaterial { Shader = shader };
            mat.SetShaderParameter("paint", new Color(i == Paint.Length ? "e01836" : Paint[i]));
            _finishes[i] = mat;
        }
    }

    public void Equip(MeshInstance3D car, Color seed, bool rival = false)
    {
        // Use the traffic colour already chosen by the deterministic layout.
        // No additional random draws or changes to lanes, speeds, or hitboxes.
        int model = rival ? 3 : (int)(seed.R * 257) % 3;
        int finish = rival ? Paint.Length : (int)(seed.B * 251) % Paint.Length;
        car.Mesh = _cars[model];
        car.MaterialOverride = _finishes[finish];
    }
}
