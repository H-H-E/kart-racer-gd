extends SceneTree

## Run with --fixed-fps 60 --resolution 1280x720. Hold the same real driving
## pose across the four renders, then stage the models separately for review.
const DEFAULT_OUT := "res://artifacts/performance/efficiency/gallery/"
const LOOKS := ["classic","neon","arcade","clear"]
const CARS := ["fastback","estate","courier","pursuit"]
var shell: Node
var game: Node
var output := DEFAULT_OUT

func _initialize() -> void:
	call_deferred("_show")

func _show() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--output="):
			output = arg.trim_prefix("--output=")
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(output))
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	game = load("res://default_3d.tscn").instantiate()
	probe.call("ConfigureScene", game, 1337, output.path_join("profile"))
	root.add_child(game)
	current_scene = game
	shell = game.get_node("RetroNeonCabShell")
	await process_frame
	await process_frame
	shell.call("StartEndlessRoadWithSeed", 1337)
	var kart := game.get_node("Kart") as RigidBody3D
	for tick in 1100:
		if kart.global_position.z > 222.0: break
		await physics_frame
	paused = true
	print("Snapshot z=", kart.global_position.z)
	for i in 4:
		shell.call("SetVisualPreset", i)
		await _save(LOOKS[i])
	shell.call("SetVisualPreset", 1)
	shell.call("TogglePause")
	shell.call("OpenSettings", "pause")
	await _save("settings")
	shell.call("SetVisualPreset", 3)
	shell.visible = false
	kart.visible = false
	var cam := game.get_node("Camera3D") as Camera3D
	cam.set_process(false)
	cam.get_node("CameraRainVfx").visible = false
	var z := kart.global_position.z
	var lineup := Node3D.new()
	game.add_child(lineup)
	for i in 4:
		var car := MeshInstance3D.new()
		car.mesh = load("res://assets/highway/" + CARS[i] + ".res")
		var mat := ShaderMaterial.new()
		mat.shader = load("res://assets/shader/traffic.gdshader")
		mat.set_shader_parameter("paint", Color(["ff9840","1ac9c6","8b84fa","e01836"][i]))
		car.material_override = mat
		lineup.add_child(car)
		car.position = Vector3((1.5 - i)*3.15,.46,z)
		car.rotation.y = [-.6,2.55,-.6,2.55][i]
		var fill := OmniLight3D.new()
		fill.position = car.position + Vector3(.5,2,-2.7)
		fill.light_color = Color("c4ddff")
		fill.light_energy = 2.8
		fill.omni_range = 6
		lineup.add_child(fill)
	cam.fov = 48
	cam.global_position = Vector3(0,2.15,z-9.1)
	cam.look_at(Vector3(0,1.12,z))
	await _save("fleet")
	var original_yaw := [-.6, 2.55, -.6, 2.55]
	for i in 4:
		lineup.get_child(i * 2).rotation.y = -.30
	await _save("tail_lights")
	for i in 4:
		lineup.get_child(i * 2).rotation.y = original_yaw[i]
	for i in 4:
		var car := lineup.get_child(i*2) as MeshInstance3D
		for j in 4: lineup.get_child(j*2).visible = j == i
		cam.global_position = car.global_position + Vector3(0,1.23,-4.35)
		cam.look_at(car.global_position + Vector3.UP*.23)
		await _save(CARS[i])
	shell.call("ExitToMainMenu")
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	current_scene = null
	game.queue_free()
	for i in 30:
		OS.delay_msec(8)
		await process_frame
	probe.call("CollectManagedResources")
	probe.free()
	quit()

func _save(label: String) -> void:
	for i in 5: await RenderingServer.frame_post_draw
	var result := root.get_texture().get_image().save_png(output.path_join(label + ".png"))
	if result != OK:
		push_error("Capture failed " + label)
		quit(1)
	print("Saved ", label)
