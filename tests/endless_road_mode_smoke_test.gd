extends SceneTree

var failed := false

func _initialize() -> void:
	call_deferred("_run")

func _check(ok: bool, message: String) -> void:
	if not ok:
		failed = true
		push_error("FAIL: " + message)

func _run() -> void:
	var scene := preload("res://default_3d.tscn").instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	var profile := "res://artifacts/harness/motion-%d" % Time.get_ticks_usec()
	probe.call("ConfigureScene", scene, 1337, profile)
	var path := profile + "/pain_taxi_records.json"
	var file := FileAccess.open(path, FileAccess.WRITE)
	file.store_string('{"BestEndlessDistance":5000,"BestEndlessDistanceBySeed":{"1337":5000}}')
	file.close()
	root.add_child(scene)
	current_scene = scene
	await process_frame
	await process_frame
	var shell := scene.get_node("RetroNeonCabShell")
	var kart := scene.get_node("Kart") as RigidBody3D
	var mode := root.get_node("EndlessRoadMode")
	var normal := 0.0
	for boost in [false, true]:
		shell.call("StartEndlessRoadWithSeed", 1337)
		_check(int(mode.get("State")) == 1 and mode.get("DistanceMeters") == 0.0, "fresh countdown")
		var start := kart.global_position.z
		for tick in 300:
			await physics_frame
			if int(mode.get("State")) == 2:
				break
		_check(int(mode.get("State")) == 2, "countdown finishes")
		if boost:
			Input.action_press("boost")
		for tick in 60:
			await physics_frame
			if tick == 30:
				var jets := kart.get_node("VisualContainer/DrivingVfx/ExhaustGlow") as MeshInstance3D
				_check(jets.visible == boost, "twin jets signal boost and stay off at cruise")
		Input.action_release("boost")
		await process_frame # Sample after the mode has processed the final physics tick.
		var travel := kart.global_position.z - start
		var speed := kart.linear_velocity.length()
		print("boost=%s actual=%.3fm reported=%.3fm speed=%.3fm/s reported=%.3fm/s charge=%.3f" % [
			boost, travel, mode.get("DistanceMeters"), speed, mode.get("CurrentSpeedMps"), mode.get("Boost")])
		_check(absf(mode.get("DistanceMeters") - travel) < 0.01, "metres follow road position")
		_check(absf(mode.get("CurrentSpeedMps") - speed) < 0.01, "speed follows cab")
		if boost:
			_check(mode.get("Boost") < 0.8 and travel > normal * 1.1, "boost buys real ground")
		else:
			normal = travel
			_check(normal > 1.0, "unassisted launch moves")
			kart.freeze = true
			kart.linear_velocity = Vector3.ZERO
			# Jolt completes the already submitted step before freezing.
			await physics_frame
			await physics_frame
			var stopped := kart.global_position.z - start
			for tick in 60:
				await physics_frame
			print("stationary actual=%.3fm reported=%.3fm" % [kart.global_position.z - start, mode.get("DistanceMeters")])
			_check(is_equal_approx(stopped, kart.global_position.z - start) and absf(mode.get("DistanceMeters") - stopped) < 0.01, "stopped cab earns no distance")
			kart.freeze = false
		var health: float = mode.get("Health")
		mode.call("ApplyImpact", 2)
		_check(int(mode.get("State")) == 3 and mode.get("Health") < health, "crash costs health")
		for tick in 90:
			await physics_frame
		_check(int(mode.get("State")) == 2, "recovery returns control")
		if boost:
			for tick in 75:
				await physics_frame
			var at_crash := kart.global_position.z - start
			mode.set("Health", 1.0)
			mode.call("ApplyImpact", 2)
			for tick in 90:
				await physics_frame
			var result: Dictionary = shell.call("ObserveHarnessState")
			_check(result.screen == "results" and result.mode == "endless", "wreck keeps the correct mode")
			print("fatal impact at %.3fm, results %.3fm" % [at_crash, result.distance_meters])
			_check(absf(result.distance_meters - at_crash) < 0.01, "wreck animation earns no distance")
			var saved: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(path))
			var bests: Dictionary = saved.BestEndlessDistanceBySeed
			_check(saved.BestEndlessDistance == 5000 and bests["1337"] == 5000, "legacy records and unlocks survive")
			_check(bests.size() == 2 and bests.values().has(float(roundi(result.distance_meters))), "new road best matches results")
		shell.call("ExitToMainMenu")
		await process_frame
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	current_scene = null
	scene.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	probe.call("CollectManagedResources")
	probe.free()
	if not failed:
		print("OK EndlessRoad smoke passed")
	quit(1 if failed else 0)
