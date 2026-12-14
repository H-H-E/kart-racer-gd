extends SceneTree

## Staged rear visibility check using the real downtown rivals and Neon preset.
## Run with --fixed-fps 60 --resolution 1280x720 --script res://tools/cab_lookbook.gd
## and optionally -- --output=<absolute directory> --park
## --park measures draw calls from one fixed camera with 7, 3 and 0 cars.
var output := ProjectSettings.globalize_path("res://artifacts/visual/captures/cabs")
var status := 0

func _initialize() -> void:
	call_deferred("_capture")

func _capture() -> void:
	if DisplayServer.get_name() == "headless":
		push_error("A rendered viewport is required for the cab lookbook.")
		quit(1)
		return
	var park := OS.get_cmdline_user_args().has("--park")
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--output="):
			output = arg.trim_prefix("--output=")
	DirAccess.make_dir_recursive_absolute(output)
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	var game := preload("res://default_3d.tscn").instantiate()
	probe.call("ConfigureScene", game, 1337, output.path_join("profile"))
	seed(1337)
	root.add_child(game)
	current_scene = game
	var shell := game.get_node("RetroNeonCabShell")
	await process_frame
	shell.call("SetVisualPreset", 1)
	if park:
		game.get_node("GameManager").set("SoloAiCount", 6)
	shell.call("StartRun")
	for tick in 300:
		if game.get_node("Modes/TaxiMode").call("GetPhaseValue") == 2:
			break
		await physics_frame
	await process_frame
	paused = true
	shell.visible = false
	var camera := game.get_node("Camera3D") as Camera3D
	camera.set_process(false)
	camera.set_physics_process(false)
	camera.fov = 64.0
	var depot: Vector3 = game.get_node("TrackBuilder").call("GetDepotPosition")
	var ready: bool = game.get_node("Modes/TaxiMode").call("GetPhaseValue") == 2
	for i in range(6 if park else 2):
		ready = ready and game.has_node(str(100 + i))
	if not ready:
		push_error("Taxi run or rival cars unavailable after 300 physics ticks.")
		status = 1
	elif park:
		await _measure_depot(game, camera, depot)
	else:
		await _rear_views(game, camera, depot)
	paused = false
	shell.call("ExitToMainMenu")
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	current_scene = null
	game.queue_free()
	for frame in 20:
		OS.delay_msec(8)
		await process_frame
	probe.call("CollectManagedResources")
	probe.free()
	quit(status)

func _save(filename: String) -> void:
	var path := output.path_join(filename)
	if root.get_texture().get_image().save_png(path) != OK:
		push_error("Cannot write " + path)
		status = 1

func _rear_views(game: Node, camera: Camera3D, depot: Vector3) -> void:
	var cars := [game.get_node("100"), game.get_node("Kart"), game.get_node("101")]
	for distance in [8, 30, 60]:
		camera.global_position = depot + Vector3(0, 2.3, 8)
		camera.look_at(camera.global_position + Vector3(0, -0.09, 1))
		var anchor := depot + Vector3(0, 0.2, 8 + distance)
		for i in cars.size():
			var position := anchor + Vector3.RIGHT * ((1 - i) * 3.0)
			cars[i].call("ResetForRun", Transform3D(Basis.IDENTITY, position))
		for frame in 5:
			await RenderingServer.frame_post_draw
		_save("rear_%dm.png" % distance)
		print("Staged rear view ", distance, "m at ", anchor)

func _measure_depot(game: Node, camera: Camera3D, depot: Vector3) -> void:
	var cars := [game.get_node("Kart")]
	for i in 6:
		cars.append(game.get_node(str(100 + i)))
	for i in cars.size():
		var lane: int = [0, -1, 1, 0, -1, 1, 0][i]
		var offset := Vector3(lane * 3.15, 0.2, [7, 12, 12, 18, 24, 24, 32][i])
		cars[i].call("ResetForRun", Transform3D(Basis.IDENTITY, depot + offset))
	camera.global_position = depot + Vector3.UP * 2.4 + Vector3.BACK
	camera.look_at(camera.global_position + Vector3.BACK + Vector3.DOWN * 0.09)
	for count in [7, 3, 0]:
		for i in cars.size():
			cars[i].visible = i < count
		for frame in 60:
			await RenderingServer.frame_post_draw
		var draws := PackedInt32Array()
		for frame in 240:
			await RenderingServer.frame_post_draw
			draws.append(int(Performance.get_monitor(Performance.RENDER_TOTAL_DRAW_CALLS_IN_FRAME)))
		draws.sort()
		print("STATIC ", count, " draws=", draws[119])
		_save("park%d.png" % count)
