extends SceneTree

const MAIN_SCENE := "res://default_3d.tscn"
const SEED := 1337
const AudioDrain := preload("res://tests/harness/audio_drain.gd")

var _failures: Array[String] = []
var _scene: Node
var _probe: Node
var _profile_directory := ""

func _initialize() -> void:
	call_deferred("_run")

func _run() -> void:
	_profile_directory = ProjectSettings.globalize_path(
		"res://artifacts/harness/progression-bounty-smoke-%s" % Time.get_ticks_usec())
	var make_error := DirAccess.make_dir_recursive_absolute(_profile_directory)
	_check(make_error == OK, "could create isolated profile dir: %s" % make_error)

	# Seed a legacy v1 records file to verify v1 -> v2 migration preserves personal bests.
	var records_file_path := _profile_directory.path_join("pain_taxi_records.json")
	var v1_seed := FileAccess.open(records_file_path, FileAccess.WRITE)
	_check(v1_seed != null, "could write seeded v1 records JSON")
	if v1_seed != null:
		v1_seed.store_string(JSON.stringify({
			"BestShiftNumber": 3,
			"HighestTotalCash": 1800,
			"HighestSingleFare": 420,
			"TotalFaresDelivered": 9,
			"TotalStyleTipsEarned": 120,
			"BestEndlessDistance": 650
		}))
		v1_seed.close()

	var packed := load(MAIN_SCENE) as PackedScene
	_check(packed != null, "could load %s" % MAIN_SCENE)
	if packed == null:
		await _finish()
		return

	var probe_script = load("res://tests/harness/HarnessProbe.cs")
	_check(probe_script != null, "could load HarnessProbe.cs")
	if probe_script == null:
		await _finish()
		return

	_scene = packed.instantiate()
	_probe = probe_script.new() as Node
	_probe.call("ConfigureScene", _scene, SEED, _profile_directory)
	_probe.call("SetSetupMode", "fixture")
	root.add_child(_probe)
	root.add_child(_scene)
	await _wait_frames(3)

	var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
	_check(shell != null, "scene exposes RetroNeonCabShell")
	if shell == null:
		await _finish()
		return

	var initial_obs: Dictionary = shell.call("ObserveHarnessState")
	_check(int(initial_obs.get("dispatch_rank", 0)) == 1, "v1 migration initializes dispatch_rank to 1")
	_check(int(initial_obs.get("dispatch_xp", -1)) == 0, "v1 migration initializes dispatch_xp to 0")
	_check(int(initial_obs.get("scrap", -1)) == 0, "v1 migration initializes scrap to 0")
	_check(int(initial_obs.get("rivals_wrecked_run", -1)) == 0, "initial rivals_wrecked_run is 0")

	var taxi_mode := _scene.find_child("TaxiMode", true, false) as Node
	var gm := _scene.find_child("GameManager", true, false) as Node
	_check(taxi_mode != null and gm != null, "scene exposes TaxiMode and GameManager")
	if taxi_mode == null or gm == null:
		await _finish()
		return

	taxi_mode.set("CountdownSeconds", 0.0)
	shell.call("StartRun")
	for _i in 20:
		if int(taxi_mode.call("GetPhaseValue")) == 2:
			break
		await _wait_physics_frames(1)
	_check(int(taxi_mode.call("GetPhaseValue")) == 2, "TaxiMode entered Active phase")

	var player := gm.call("GetKart", 1) as Node3D
	var rival := gm.call("GetKart", 100) as Node3D
	_check(player != null and rival != null, "solo run spawns player (1) and rival (100)")
	if player == null or rival == null:
		await _finish()
		return

	# Locate two pickup zones so both player and rival board real CustomerData structs.
	var zones: Array[Node3D] = []
	for child in taxi_mode.get_children():
		if child is Area3D and child.name.begins_with("PickupZone"):
			zones.append(child as Node3D)
	_check(zones.size() >= 2, "TaxiMode spawned at least 2 pickup zones")
	if zones.size() >= 2:
		var player_zone := zones[0]
		var rival_zone := zones[1]
		player_zone.set("LoadTime", 0.05)
		player_zone.set("Archetype", 2) # GameManager.CustomerArchetype.ThrillSeeker
		rival_zone.set("LoadTime", 0.05)
		for _step in 40:
			if not bool(player.call("HasPassenger")):
				player.set("linear_velocity", Vector3.ZERO)
				player.global_position = player_zone.global_position + Vector3(0.0, 0.25, 0.0)
			if not bool(rival.call("HasPassenger")):
				rival.set("linear_velocity", Vector3.ZERO)
				rival.global_position = rival_zone.global_position + Vector3(0.0, 0.25, 0.0)
			if bool(player.call("HasPassenger")) and bool(rival.call("HasPassenger")):
				break
			await _wait_physics_frames(1)
	_check(bool(player.call("HasPassenger")), "player boarded active fare")
	_check(bool(rival.call("HasPassenger")), "rival boarded fare to steal/rescue")

	# Position Rival within 5 m and fire EMP Shunt.
	rival.set("linear_velocity", Vector3.ZERO)
	rival.global_position = player.global_position + Vector3(4.5, 0.0, 0.0)
	player.set("linear_velocity", Vector3.ZERO)

	_check(bool(gm.call("AddNudgeCharge", 1)) == true, "AddNudgeCharge arms emp_shunt")
	_check(bool(gm.call("AddNudgeCharge", 1)) == false, "AddNudgeCharge rejects duplicate emp_shunt charge")
	player.call("FireWeapon")
	await _wait_physics_frames(2)

	var rival_hp_after_emp := int(gm.call("GetPlayerHealth", 100))
	_check(rival_hp_after_emp <= 75, "EMP Shunt damaged Rival (hp=%d)" % rival_hp_after_emp)
	_check(float(rival.get("StunTimer")) > 0.0, "EMP Shunt stunned Rival")
	_check(is_equal_approx(float(player.get("PanicMeter")), 0.0), "EMP Shunt caused zero player passenger panic")
	_check(int(player.get("PendingBrawlEvents")) >= 1, "EMP Shunt recorded brawl event on player")

	# Wreck Rival clear of player auto-magnet radius and verify BountyCrate + Rescued PickupZone spawn.
	rival.set("linear_velocity", Vector3.ZERO)
	rival.global_position = player.global_position + Vector3(18.0, 0.0, 0.0)
	var money_before := int(gm.call("GetPlayerMoney", 1))
	var nitrous_before := int(gm.call("GetNitrousCharges", 1))
	gm.call("ApplyVehicleDamageFrom", 100, 999, 1)
	await _wait_frames(2)

	_check(int(taxi_mode.get("RivalsWreckedRun")) >= 1, "TaxiMode incremented RivalsWreckedRun")
	var bounty_node: Node3D = null
	var rescued_zone: Node3D = null
	for child in taxi_mode.get_children():
		if child is Area3D and child.name.begins_with("BountyCrate_"):
			bounty_node = child as Node3D
		elif child is Area3D and child.get("IsRescuedFare") == true:
			rescued_zone = child as Node3D
	_check(bounty_node != null, "wrecking Rival spawned a BountyCrate")
	_check(rescued_zone != null, "wrecking Rival with passenger spawned a rescued PickupZone")

	# Collect BountyCrate by moving player onto it and stepping process frames.
	if bounty_node != null:
		for _f in 12:
			if not is_instance_valid(bounty_node) or bounty_node.is_queued_for_deletion():
				break
			player.set("linear_velocity", Vector3.ZERO)
			player.global_position = bounty_node.global_position + Vector3(0.0, 0.25, 0.0)
			await _wait_frames(1)

	var money_after := int(gm.call("GetPlayerMoney", 1))
	var nitrous_after := int(gm.call("GetNitrousCharges", 1))
	_check(money_after >= money_before + 125, "collecting BountyCrate awarded >= $125 (%d -> %d)" % [money_before, money_after])
	_check(nitrous_after >= nitrous_before + 1, "collecting BountyCrate granted +1 Nitrous (%d -> %d)" % [nitrous_before, nitrous_after])

	# Exit to main menu to flush progression and check persisted v2 JSON.
	shell.call("ExitToMainMenu")
	await _wait_frames(3)
	var final_obs: Dictionary = shell.call("ObserveHarnessState")
	_check(int(final_obs.get("dispatch_xp", 0)) > 0, "ExitToMainMenu flushed dispatch_xp > 0")
	_check(int(final_obs.get("scrap", 0)) > 0, "ExitToMainMenu flushed scrap > 0")

	var saved_text := FileAccess.get_file_as_string(records_file_path)
	var parsed = JSON.parse_string(saved_text)
	_check(parsed is Dictionary, "saved records JSON parsed cleanly")
	if parsed is Dictionary:
		_check(int(parsed.get("SchemaVersion", 0)) >= 2, "persisted SchemaVersion >= 2")
		_check(int(parsed.get("BestShiftNumber", 0)) == 3, "v1 BestShiftNumber preserved")
		_check(int(parsed.get("HighestTotalCash", 0)) >= 1800, "v1 HighestTotalCash preserved")
		_check(int(parsed.get("BestEndlessDistance", 0)) == 650, "v1 BestEndlessDistance preserved")
		_check(int(parsed.get("DispatchXp", 0)) > 0, "persisted DispatchXp > 0")
		_check(int(parsed.get("Scrap", 0)) >= 25, "persisted Scrap >= 25")
		_check(int(parsed.get("LifetimeRivalsWrecked", 0)) >= 1, "persisted LifetimeRivalsWrecked >= 1")

	await _finish()

func _check(condition: bool, message: String) -> void:
	if condition:
		return
	_failures.append(message)
	push_error("PROGRESSION_BOUNTY_SMOKE_FAIL: %s" % message)

func _wait_frames(count: int) -> void:
	for _i in count:
		await process_frame

func _wait_physics_frames(count: int) -> void:
	for _i in count:
		await physics_frame

func _finish() -> void:
	if is_instance_valid(_scene):
		var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
		if shell != null:
			shell.call("ExitToMainMenu")
		var director := root.find_child("EndlessRoadDirector", true, false) as Node
		if director != null and director.has_method("Deactivate"):
			director.call("Deactivate")
		var endless_mode := root.get_node_or_null("EndlessRoadMode") as Node
		if endless_mode != null and endless_mode.has_method("ResetRun"):
			endless_mode.call("ResetRun")

	var audio_manager := root.get_node_or_null("AudioManager") as Node
	if is_instance_valid(_probe):
		_probe.call("ReleaseAudioManagerResources")
	if audio_manager != null:
		audio_manager.queue_free()
	audio_manager = null

	var scene_to_free := _scene
	var probe_to_free := _probe
	_scene = null
	_probe = null
	if current_scene == scene_to_free:
		current_scene = null
	if is_instance_valid(scene_to_free):
		scene_to_free.queue_free()
	if is_instance_valid(probe_to_free):
		probe_to_free.queue_free()
	scene_to_free = null
	probe_to_free = null

	await AudioDrain.wait_for_release(self)
	var collector_script: Script = load("res://tests/harness/HarnessProbe.cs")
	var collector := collector_script.new() as Node if collector_script != null else null
	if collector != null:
		root.add_child(collector)
		collector.call("CollectManagedResources")
		collector.free()

	if _failures.is_empty():
		print("PROGRESSION_BOUNTY_SMOKE_SUCCESS")
		quit(0)
	else:
		push_error("PROGRESSION_BOUNTY_SMOKE_FAILED: %d assertion(s)" % _failures.size())
		quit(1)
