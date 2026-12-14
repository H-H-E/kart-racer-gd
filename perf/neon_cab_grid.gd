extends SceneTree

## Isolate vehicle submission cost from AI and camera movement. Run with
## --disable-vsync --resolution 1280x720 --script res://perf/neon_cab_grid.gd
const SOURCE := preload("res://assets/neon-cab/neon_cab.glb")
const GAME := preload("res://assets/neon-cab/neon_cab_game.tscn")


func _initialize() -> void:
	call_deferred("_run")


func _run() -> void:
	if DisplayServer.get_name() == "headless":
		push_error("The grid comparison requires a real renderer.")
		quit(1)
		return
	var camera := Camera3D.new()
	root.add_child(camera)
	camera.position = Vector3(0, 4, -7)
	camera.look_at(Vector3(0, 0.5, 4))
	var sun := DirectionalLight3D.new()
	sun.rotation = Vector3(-0.82, -0.55, 0)
	sun.shadow_enabled = true
	root.add_child(sun)
	RenderingServer.viewport_set_measure_render_time(root.get_viewport_rid(), true)
	# Reverse the run order to expose shader warmup or machine load effects.
	for batched in [false, true, true, false]:
		var grid := Node3D.new()
		for i in 7:
			var cab := GAME.instantiate() as Node3D
			if not batched:
				var model := cab.get_node("NeonCabSource") as Node3D
				var original := SOURCE.instantiate() as Node3D
				original.transform = model.transform
				model.free()
				cab.add_child(original)
			cab.position = Vector3((i % 3 - 1) * 3, 0, floori(i / 3.0) * 4)
			grid.add_child(cab)
		root.add_child(grid)
		await _measure("batched" if batched else "source")
		grid.free()

	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	root.add_child(probe)
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").free()
	var deadline := Time.get_ticks_msec() + 250
	for i in 20:
		await process_frame
	while Time.get_ticks_msec() < deadline:
		OS.delay_msec(8)
		await process_frame
	probe.call("CollectManagedResources")
	probe.free()
	quit()


func _measure(label: String) -> void:
	for i in 45:
		await RenderingServer.frame_post_draw
	var viewport := root.get_viewport_rid()
	var cpu := 0.0
	var gpu := 0.0
	var draws := 0.0
	var primitives := 0.0
	const FRAMES := 180
	var start := Time.get_ticks_usec()
	for i in FRAMES:
		await RenderingServer.frame_post_draw
		cpu += RenderingServer.viewport_get_measured_render_time_cpu(viewport) + RenderingServer.get_frame_setup_time_cpu()
		gpu += RenderingServer.viewport_get_measured_render_time_gpu(viewport)
		draws += Performance.get_monitor(Performance.RENDER_TOTAL_DRAW_CALLS_IN_FRAME)
		primitives += Performance.get_monitor(Performance.RENDER_TOTAL_PRIMITIVES_IN_FRAME)
	var elapsed_ms := (Time.get_ticks_usec() - start) / 1000.0
	print("GRID %s draws=%.0f primitives=%.0f render_cpu_ms=%.3f gpu_ms=%.3f frame_ms=%.3f" %
			[label, draws / FRAMES, primitives / FRAMES, cpu / FRAMES, gpu / FRAMES, elapsed_ms / FRAMES])
