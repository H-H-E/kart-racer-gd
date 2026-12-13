extends SceneTree

# Run with Godot .NET --headless --path . --script res://tools/prepare_crown_glass.gd
const ASSET_DIR = "res://assets/crown-victoria/"

func _initialize():
    var document = GLTFDocument.new()
    var state = GLTFState.new()
    var err = document.append_from_file(ASSET_DIR + "taxi_glass_debris.glb", state)
    if err != OK:
        quit(err)
        return
    var model = document.generate_scene(state)
    if not model:
        quit(FAILED)
        return
    var packed = PackedScene.new()
    err = packed.pack(model)
    if err == OK:
        err = ResourceSaver.save(packed, ASSET_DIR + "taxi_glass_debris.scn", ResourceSaver.FLAG_COMPRESS)
    model.free()
    quit(err)
