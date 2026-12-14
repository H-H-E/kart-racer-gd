extends SceneTree

func _initialize() -> void:
	call_deferred("_run")

func _run() -> void:
	var packed := load("res://default_3d.tscn") as PackedScene
	if packed == null:
		_fail("Unable to load default_3d.tscn")
		return
	var scene_root: Node = packed.instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	probe.call("ConfigureScene", scene_root, 1337, "res://artifacts/harness/highway-%d" % OS.get_process_id())
	get_root().add_child(scene_root)
	current_scene = scene_root
	await process_frame
	await process_frame

	var shell := scene_root.get_node_or_null("RetroNeonCabShell")
	var kart := scene_root.get_node_or_null("Kart")
	var mode := get_root().get_node_or_null("EndlessRoadMode")
	if shell == null or kart == null:
		_fail("Missing shell or kart")
		return
	if mode == null:
		_fail("Missing EndlessRoadMode")
		return

	print("PLAYPATH before start z=%.1f freeze=%s sleeping=%s paused=%s" % [
		kart.global_position.z, str(kart.freeze), str(kart.sleeping), str(paused)])
	shell.call("StartEndlessRoadWithSeed", 1337)
	await process_frame
	await process_frame
	var chunk_length := float(mode.get("Settings").get("ChunkLength"))
	if kart.global_position.z < 0.0 or kart.global_position.z >= chunk_length:
		_fail("Endless spawn is outside chunk 0: z=%.1f chunk=0..%.1f" % [kart.global_position.z, chunk_length])
		return

	# A moving speedometer did not catch the old invisible wall at Z=94.
	# Exercise two chunk recycles with ordinary input and a fixed layout.
	var first_deck := scene_root.find_child("RoadMesh", true, false)
	var director := get_root().find_child("EndlessRoadDirector", true, false)
	var streamer = director.get_child(0) if director != null and director.get_child_count() > 0 else null
	if streamer == null or int(streamer.get("ActiveChunkCount")) < 5:
		_fail("Endless road streamer did not activate enough chunks")
		return
	var first_traffic: Node = streamer.call("GetChunkByIndex", 1)
	var cars := first_traffic.find_children("TrafficMesh", "MeshInstance3D", true, false)
	if not _check_traffic_reuse(): return
	for model in ["fastback", "estate", "courier", "pursuit"]:
		var mesh := load("res://assets/highway/" + model + ".res") as ArrayMesh
		if mesh == null or mesh.get_surface_count() != 1 or mesh.surface_get_array_index_len(0) not in range(300, 2401):
			_fail("Missing or out-of-budget highway model " + model)
			return
		var bounds := mesh.get_aabb().size
		if bounds.x < 1.5 or bounds.x > 2.1 or bounds.z < 3.0 or bounds.z > 3.7:
			_fail("Highway model no longer fits traffic lanes " + model)
			return
	for tick in 1300:
		if kart.global_position.z > 4 * chunk_length + 3.0:
			break
		await physics_frame

	print("PLAYPATH after start state=%s z=%.1f x=%.1f velocity=%s freeze=%s sleeping=%s paused=%s chunks=%s" % [
		str(mode.get("State") if mode != null else -1),
		kart.global_position.z,
		kart.global_position.x,
		str(kart.linear_velocity),
		str(kart.freeze),
		str(kart.sleeping),
		str(paused),
		str(streamer.get("ActiveChunkCount") if streamer != null else -1)])
	if int(mode.get("State")) != 2:
		_fail("Endless run did not reach Running")
		return
	if kart.global_position.z <= 4 * chunk_length or kart.linear_velocity.z <= 0.5:
		_fail("Kart did not drive down the endless road: z=%.1f velocity=%s" % [kart.global_position.z, str(kart.linear_velocity)])
		return
	var reused := false
	for car in cars:
		if is_instance_valid(car) and car.global_position.z >= 9 * chunk_length and car.get_parent().is_physics_processing():
			if not car.mesh is ArrayMesh or not car.material_override is ShaderMaterial:
				_fail("Recycled moving traffic lost its fleet mesh or paint")
				return
			reused = true
	if not reused:
		_fail("No moving traffic survived the second chunk recycle")
		return
	if not is_instance_valid(first_deck) or first_deck.global_position.z < 7 * chunk_length:
		_fail("The streamer did not reuse the first road mesh ahead of the player")
		return

	# Seed 1337's first pickup arrives in chunk 10. Check the actual area
	# signal and award after driving through the stream boundary.
	for tick in 360:
		if streamer.call("GetChunkByIndex", 10) != null: break
		await physics_frame
	var pickup_chunk := streamer.call("GetChunkByIndex", 10) as Node3D
	var pickup: Area3D
	if pickup_chunk != null:
		pickup = pickup_chunk.find_child("RoadPickup", false, false) as Area3D
	if pickup == null:
		_fail("The seeded pickup did not appear in the streamed road")
		return
	var label := pickup.get_node("Visual/PickupLabel") as Label3D
	var award := int({"BOOST": 75, "REPAIR": 40, "SCORE": 300}.get(label.text, 0))
	var score_before := int(mode.get("Score"))
	pickup.global_position = kart.global_position
	for tick in 10:
		await physics_frame
	if award == 0 or is_instance_valid(pickup) or int(mode.get("Score")) < score_before + award:
		_fail("The streamed pickup did not award its labeled bonus and disappear")
		return

	var city := scene_root.get_node("TrackBuilder") as Node3D
	var district := scene_root.get_node("DistantSkyline/ExpresswayDistrict") as Node3D
	if city.visible or city.process_mode != Node.PROCESS_MODE_DISABLED or not district.visible:
		_fail("City simulation and expressway scenery overlapped")
		return
	shell.call("ExitToMainMenu")
	await process_frame
	if not city.visible or city.process_mode == Node.PROCESS_MODE_DISABLED or district.visible:
		_fail("City did not return after leaving the expressway")
		return

	await _cleanup(scene_root, probe, mode)
	print("PASS: Highway driving, road reuse, pickup collection and city restoration")
	quit(0)

func _check_traffic_reuse() -> bool:
	# Exercise the same body across every parked kind and back to moving.
	# Do this off-tree so the probe cannot collide or affect the drive.
	var body := preload("res://world/EndlessRoadTraffic.cs").new()
	var sizes := [Vector3(1.75,1.05,3.2), Vector3(1.9,1.15,3.6), Vector3(2.4,1,1.1), Vector3(1.4,.55,1.6)]
	var names := ["fastback", "wreck", "barricade", "cargo"]
	for kind in [0, 1, 2, 3, 0]:
		body.call("Configure", kind, 2, 12.0, Color.BLACK, sizes[kind])
		var car := body.get_node("TrafficMesh") as MeshInstance3D
		var box := body.get_node("TrafficCol").shape as BoxShape3D
		var expected := load("res://assets/highway/%s.res" % names[kind]) as ArrayMesh
		if car.mesh != expected or not car.material_override is ShaderMaterial or \
				expected.get_surface_count() != 1 or expected.surface_get_array_index_len(0) > 2400 or \
				body.get_child_count() != 2 or box.size != sizes[kind] or body.is_physics_processing() != (kind == 0):
			body.free()
			_fail("Pooled traffic visual, collision or motion mismatch for %s" % names[kind])
			return false
	body.free()
	return true

func _cleanup(scene_root: Node, probe: Node, mode: Node) -> void:
	# Use the production owner paths first so the root-owned streamer, score system,
	# rivals, and kart bindings are released before the scene is queued for deletion.
	var director := get_root().find_child("EndlessRoadDirector", true, false) as Node
	if director != null and director.has_method("Deactivate"):
		director.call("Deactivate")
	if mode != null and mode.has_method("ResetRun"):
		mode.call("ResetRun")
	probe.call("ReleaseAudioManagerResources")
	var audio_manager := get_root().get_node_or_null("AudioManager") as Node
	if audio_manager != null:
		audio_manager.queue_free()
	if current_scene == scene_root:
		current_scene = null
	var scene_to_free := scene_root
	scene_to_free.queue_free()
	# Audio playbacks are released by the audio server over several frames after the streams are
	# stopped and nulled. A short settle lets the runner see them as leaked resources, so wait
	# long enough for teardown to finish before quitting.
	# Fixed-FPS harness frames can complete before a single audio callback.
	var deadline := Time.get_ticks_msec() + 250
	await _wait_frames(20)
	while Time.get_ticks_msec() < deadline:
		OS.delay_msec(8)
		await process_frame
	probe.call("CollectManagedResources")
	probe.free()

func _wait_frames(count: int) -> void:
	for _index in count:
		await process_frame

func _fail(message: String) -> void:
	push_error("FAIL: %s" % message)
	quit(1)
