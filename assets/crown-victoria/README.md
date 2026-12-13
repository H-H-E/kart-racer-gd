# Crown Victoria game asset

This Godot wrapper instances `taxi_lod0_imported.scn`, a compressed Godot PackedScene generated directly from the supplied LOD0 GLB, at `0.52` uniform scale and rotates it 180 degrees around Y so the GLB's -Z front points along the kart's +Z driving direction. The original GLB remains alongside it as the editable/import source. At the source scale (5.38 m long), this gives an approximately 2.8 m vehicle. The scaled wheel radius is about 0.17 m. The tires meet the road at the visual model's Y=0. On the drivable kart, the model sits 0.21 m below the kart origin to align that plane with the bottom of the chassis collider.

`TaxiLOD0` retains the imported GLB node hierarchy. The root has `BodyCore` and 26 attached mesh-part nodes; individual parts keep their `LOD0_...` names, mesh resources, and shape-key channels. The source also embeds per-node `extras.part_id`, `parent_part_id`, breakability, estimated mass, and damage-key metadata for runtime damage mapping. The five dent channels are `Dent_Front`, `Dent_Rear`, `Dent_Left`, `Dent_Right`, and `Dent_Roof`.

Because the 180-degree yaw also swaps left/right in vehicle space, resolve side-specific runtime impacts against the opposite source suffix: physical kart left maps to source `_R`, and physical kart right maps to source `_L`. The GLB hierarchy itself is left unchanged.

## Paint atlases

The imported material uses the embedded base-color atlas. These standalone atlases are for per-instance material customization by the vehicle controller:

- `taxi_basecolor.png` — original yellow-orange taxi paint atlas.
- `taxi_basecolor_midnight.png` and `taxi_basecolor_ivory.png` — repaint atlases.
- `taxi_basecolor_midnight.res` and `taxi_basecolor_ivory.res` — Godot `Texture2D` resources for runtime loading before PNG import metadata is generated.

The repaint atlases replace only exact source background paint pixels (`#e79800`). The remaining 2048×2048 atlas pixels, including black, white, chrome, glass, and decals, are preserved. Use the `.res` texture resources when loading from code in this checkout; each is a compressed, 2048×2048 Godot texture generated from its matching PNG. Apply the selected texture to a duplicated body material per kart instance; keep the glass material unchanged.

## Included source assets

- `taxi_lod0.glb` — original full 27-part player model with morph damage channels.
- `taxi_lod0_imported.scn` — Godot-native compressed scene used by the wrapper at runtime.
- `taxi_lod1.glb`, `taxi_lod2.glb` — lower-detail versions with matching source part IDs and damage channels.
- `taxi_collision.glb` — independent chassis and breakaway collision hulls.
- `taxi_glass_debris.glb` — reusable window fragments.
- `vehicle_physics.json` — source runtime contract, part IDs, attachment points, masses, and thresholds.
- `SOURCE_LICENSE.html`, `SOURCE_README.md` — attribution and upstream documentation.

Original vehicle by MAC2001, “Crown Victoria Taxi 2.0” (BlendSwap #91765), CC BY 3.0. Keep attribution when distributing the asset or a derivative game.

## In the game

Select **Crown Victoria** in the garage and open **Customize Crown**. Choose taxi yellow, midnight blue or ivory and toggle the roof sign. The front, side and rear views show the same model and finish as the playable car. Paint and roof sign changes save immediately in the existing garage settings. A replacement local kart restores them, and the appearance is sent to other multiplayer peers.

The arcade kart rigid body remains the driving chassis. `CrownVictoriaMotion.cs` rolls and steers the wheels and tilts the body under acceleration, braking and cornering. The tires stay in the resting chassis plane. `CrownVictoriaLighting.cs` fits breakable lenses to the body and updates the brake and reverse lights.

`CrownVictoriaDamage.cs` uses impact location and speed to accumulate dents, break glass and detach panels. The game uses LOD0 and generates convex hulls for detached panels. Glass is visual debris with a 24-fragment limit per car and a 1.35-second lifetime. Run `godot --headless --path . --script res://tools/prepare_crown_glass.gd` after replacing the glass GLB to rebuild `taxi_glass_debris.scn`. A new run, respawn or successful repair restores the body and clears debris.

## Visual review

From the repository root, build the game and run the following with Godot .NET and a display. Replace `review01` with a fresh name to preserve earlier captures.

```powershell
dotnet build
godot --path . --audio-driver Dummy --resolution 1440x810 --fixed-fps 60 --quit-after 210 --script res://tools/capture_crown_garage.gd -- review01
```

The capture uses an isolated settings profile and saves PNGs in `timelapse/Crown_Victoria/review01/`. Compare `rear.png` with `reloaded.png` to check that ivory paint and the hidden sign survive recreating the menu and kart. The `impact` and `restored` pair shows two scripted hits. The `contact` and `repaired` pair shows a physics collision against an invisible barrier followed by a run reset.
