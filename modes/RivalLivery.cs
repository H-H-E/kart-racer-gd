using Godot;

/// Two shared sets of surface overrides per downtown session. The player's
/// mesh, garage preview and networked karts retain their original materials.
internal sealed class RivalLivery
{
    private readonly Color _paint, _spoiler, _sign;
    private StandardMaterial3D _bodyMaterial, _trimMaterial;
    private ShaderMaterial _signMaterial;

    public RivalLivery(string paint, string spoiler, string sign)
    {
        _paint = new Color(paint);
        _spoiler = new Color(spoiler);
        _sign = new Color(sign);
    }

    public void Apply(Kart kart)
    {
        var body = kart.GetNode<MeshInstance3D>("VisualContainer/NeonCabVisual/NeonCabSource");
        if (body.Mesh is not ArrayMesh mesh) return;
        int paint = mesh.SurfaceFindByName("NCAB_MAT_Paint_Solar");
        int trim = mesh.SurfaceFindByName("NCAB_MAT_Paint_Cyan");
        int lamps = mesh.SurfaceFindByName("NCAB_MAT_Headlamp");
        if (paint < 0 || trim < 0 || lamps < 0 ||
            mesh.SurfaceGetMaterial(paint) is not StandardMaterial3D paintSource ||
            mesh.SurfaceGetMaterial(trim) is not StandardMaterial3D trimSource ||
            body.GetActiveMaterial(lamps) is not ShaderMaterial sign)
        {
            GD.PushWarning("Neon Cab material slots have changed. Check the cab bake.");
            return;
        }
        if (_bodyMaterial == null)
        {
            _bodyMaterial = (StandardMaterial3D)paintSource.Duplicate();
            _trimMaterial = (StandardMaterial3D)trimSource.Duplicate();
            _bodyMaterial.AlbedoColor = _paint;
            _trimMaterial.AlbedoColor = _spoiler;
            _signMaterial = (ShaderMaterial)sign.Duplicate();
            _signMaterial.SetShaderParameter("rival", true);
            _signMaterial.SetShaderParameter("sign_color", _sign);
        }
        body.SetSurfaceOverrideMaterial(paint, _bodyMaterial);
        body.SetSurfaceOverrideMaterial(trim, _trimMaterial);
        body.SetSurfaceOverrideMaterial(lamps, _signMaterial);
    }
}
