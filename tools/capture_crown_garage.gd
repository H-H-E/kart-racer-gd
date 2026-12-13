extends SceneTree

# Run with --script res://tools/capture_crown_garage.gd -- <iteration>.
# Use an isolated player profile so capture never changes the driver's settings.
var folder: String

func _initialize():
    call_deferred("capture")

func shot(id):
    for i in range(5):
        await process_frame
    await RenderingServer.frame_post_draw
    var path = folder.path_join(id + ".png")
    var result = root.get_texture().get_image().save_png(path)
    print("CROWN ", path, " ", error_string(result))

func capture():
    var args = OS.get_cmdline_user_args()
    var iteration = args[0].validate_filename() if args.size() else "current"
    folder = ProjectSettings.globalize_path("res://timelapse/Crown_Victoria/" + iteration)
    DirAccess.make_dir_recursive_absolute(folder)
    var profile = "res://.godot/crown_review/" + iteration
    var probe = load("res://tests/harness/HarnessProbe.cs").new()
    probe.call("ConfigureScene", null, 1, profile)
    root.add_child(probe)
    var config = ConfigFile.new()
    config.set_value("garage", "vehicle_option", 5)
    config.save(profile + "/pain_taxi_settings.cfg")
    var scene = Node3D.new()
    root.add_child(scene)
    current_scene = scene
    var kart = load("res://kart.tscn").instantiate()
    kart.freeze = true
    kart.position.y = 0.21
    scene.add_child(kart)
    var shell = load("res://ui/RetroNeonCabShell.tscn").instantiate()
    shell.set("KartPath", NodePath("../Kart"))
    scene.add_child(shell)
    await process_frame
    var entry = shell.find_child("OpenCrownGarageButton",true,false)
    entry.grab_focus()
    await shot("menu")
    entry.pressed.emit()
    await shot("front")
    shell.find_child("CrownView1",true,false).pressed.emit()
    shell.find_child("CrownPaintSwatch1",true,false).pressed.emit()
    await shot("side")
    shell.find_child("CrownView2",true,false).pressed.emit()
    shell.find_child("CrownRoofSignToggle",true,false).pressed.emit()
    shell.find_child("CrownPaintSwatch2",true,false).pressed.emit()
    await shot("rear")
    shell.free()
    kart.free()
    kart = load("res://kart.tscn").instantiate()
    kart.freeze = true
    kart.position.y = 0.21
    scene.add_child(kart)
    shell = load("res://ui/RetroNeonCabShell.tscn").instantiate()
    shell.set("KartPath", NodePath("../Kart"))
    scene.add_child(shell)
    await process_frame
    shell.call("OpenCrownGarage")
    await shot("reloaded")
    shell.free()
    paused = false
    kart.call("SetCrownPaint",0)
    kart.call("SetCrownRoofSign",true)
    var sun = DirectionalLight3D.new()
    sun.rotation_degrees = Vector3(-50,35,0)
    sun.shadow_enabled = true
    sun.light_energy = 0.72
    scene.add_child(sun)
    var camera = Camera3D.new()
    scene.add_child(camera)
    camera.position = Vector3(2.7,1.3,3.4)
    camera.look_at(Vector3(0,0.47,0.16))
    camera.fov = 29
    camera.current = true
    root.msaa_3d = Viewport.MSAA_4X
    var floor_mesh = MeshInstance3D.new()
    floor_mesh.mesh = PlaneMesh.new()
    floor_mesh.mesh.size = Vector2(40,40)
    floor_mesh.material_override = StandardMaterial3D.new()
    floor_mesh.material_override.albedo_color = Color("454859")
    scene.add_child(floor_mesh)
    var floor_body = StaticBody3D.new()
    floor_body.name = "Ground"
    var shape = CollisionShape3D.new()
    shape.shape = WorldBoundaryShape3D.new()
    floor_body.add_child(shape)
    scene.add_child(floor_body)
    await shot("intact")
    kart.call("ApplyCrownImpact",Vector3(0.33,0.38,1.27),19.0)
    kart.call("ApplyCrownImpact",Vector3(0.56,0.41,0.26),17.0)
    for i in 4:
        await process_frame
    await shot("impact")
    kart.call("ResetForRun",Transform3D(Basis.IDENTITY,Vector3(0,0.21,0)))
    await shot("restored")
    kart.freeze = false
    kart.set("IsAI",true)
    kart.set("UseLocalInput",false)
    kart.call("SetAIInput",1.0,0.8,false)
    kart.linear_velocity = Vector3(0,0,5)
    camera.reparent(kart,true)
    await shot("cornering")
    camera.position = Vector3(1.75,1.15,-3.65)
    camera.look_at(kart.to_global(Vector3(0,0.26,-0.1)))
    kart.call("SetAIInput",-1.0,0.0,false)
    await shot("braking")
    # Capture the actual contact response as the kart drives into a barrier.
    var wall = StaticBody3D.new()
    wall.name = "ConcreteBarrier"
    var barrier = CollisionShape3D.new()
    barrier.shape = BoxShape3D.new()
    barrier.shape.size = Vector3(7,1,0.25)
    wall.add_child(barrier)
    wall.position = Vector3(0,0.5,3.6)
    scene.add_child(wall)
    kart.call("ResetForRun",Transform3D(Basis.IDENTITY,Vector3(0,0.21,0)))
    kart.call("SetAIInput",1.0,0.0,false)
    await physics_frame
    kart.linear_velocity = Vector3(0,0,19)
    camera.position = Vector3(3.8,1.35,1.65)
    camera.look_at(kart.to_global(Vector3(0,0.23,0.15)))
    for i in 45:
        await physics_frame
        if kart.position.z >= 1.9:
            break
    print("Approach ", kart.position, " ",kart.linear_velocity)
    for i in 3:
        await physics_frame
    await shot("contact")
    print("Contact pose ", kart.position, " ",kart.linear_velocity)
    wall.queue_free()
    kart.freeze = true
    kart.call("ResetForRun",Transform3D(Basis.IDENTITY,Vector3(0,0.21,0)))
    await shot("repaired")
    probe.call("ReleaseAudioManagerResources")
    root.get_node("AudioManager").queue_free()
    current_scene = null
    scene.queue_free()
    for i in 20:
        await process_frame
    probe.call("CollectManagedResources")
    probe.free()
    quit()
