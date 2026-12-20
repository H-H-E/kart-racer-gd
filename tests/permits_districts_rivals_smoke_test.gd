extends SceneTree

const MAIN_SCENE := "res://default_3d.tscn"
const SEED := 1337
const AudioDrain := preload("res://tests/harness/audio_drain.gd")

var _failures: Array[String] = []
var _scene: Node
var _probe: Node

func _initialize() -> void:
	call_deferred("_run")

func _run() -> void:
	var profile_dir := ProjectSettings.globalize_path(
		"res://artifacts/harness/permits-districts-smoke-%s" % Time.get_ticks_usec())
	var make_error := DirAccess.make_dir_recursive_absolute(profile_dir)
	_check(make_error == OK, "could create isolated profile dir: %s" % make_error)

	var records_file_path := profile_dir.path_join("pain_taxi_records.json")
	var seed_data := {
		"SchemaVersion": 3,
		"BestShiftNumber": 2,
		"HighestTotalCash": 2000,
		"DispatchRank": 6,
		"DispatchXp": 2500,
		"Scrap": 800,
		"CabMasteryXp": [100, 0, 0, 0, 0, 0],
	}
	var fw := FileAccess.open(records_file_path, FileAccess.WRITE)
	_check(fw != null, "could write seeded records JSON")
	if fw != null:
		fw.store_string(JSON.stringify(seed_data))
		fw.close()

	var packed := load(MAIN_SCENE) as PackedScene
	_check(packed != null, "could load %s" % MAIN_SCENE)
	var probe_script = load("res://tests/harness/HarnessProbe.cs")
	_check(probe_script != null, "could load HarnessProbe.cs")
	if packed == null or probe_script == null:
		await _finish()
		return

	_scene = packed.instantiate()
	_probe = probe_script.new() as Node
	_probe.call("ConfigureScene", _scene, SEED, profile_dir)
	_probe.call("SetSetupMode", "fixture")
	root.add_child(_probe)
	root.add_child(_scene)
	await _wait_frames(4)

	var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
	_check(shell != null, "RetroNeonCabShell present")
	if shell == null:
		await _finish()
		return

	var obs0: Dictionary = shell.call("ObserveHarnessState")
	_check(obs0.has("unlocked_permits"), "ObserveHarnessState exposes unlocked_permits")
	_check(obs0.has("current_district"), "ObserveHarnessState exposes current_district")
	_check(obs0.has("highway_sector"), "ObserveHarnessState exposes highway_sector")
	_check(obs0.has("city_heat"), "ObserveHarnessState exposes city_heat")

	var permits_btn := shell.find_child("PermitsButton", true, false)
	_check(permits_btn != null, "Main menu exposes PermitsButton")
	var bought_harbor := bool(shell.call("TryPurchasePermit", "permit_harbor"))
	_check(bought_harbor, "TryPurchasePermit unlocks permit_harbor with rank 6 & 800 scrap")
	var obs1: Dictionary = shell.call("ObserveHarnessState")
	var unlocked: Array = obs1.get("unlocked_permits", [])
	_check(unlocked.has("permit_harbor"), "unlocked_permits includes permit_harbor after purchase")

	shell.call("StartRun")
	await _wait_frames(4)
	var taxi_mode := _scene.find_child("TaxiMode", true, false) as Node
	_check(taxi_mode != null, "TaxiMode present after StartRun")
	if taxi_mode != null:
		taxi_mode.call("AddCityHeat", 100.0)
		await _wait_frames(2)
		var obs2: Dictionary = shell.call("ObserveHarnessState")
		_check(float(obs2.get("city_heat", 0.0)) >= 0.0, "city_heat observable during shift")

	shell.call("ExitToMainMenu")
	await _wait_frames(3)
	var saved_text := FileAccess.get_file_as_string(records_file_path)
	var parsed = JSON.parse_string(saved_text)
	_check(parsed is Dictionary, "saved records JSON parsed cleanly")
	if parsed is Dictionary:
		_check(int(parsed.get("SchemaVersion", 0)) == 7, "persisted SchemaVersion == 7")
		var permits: Array = parsed.get("UnlockedPermits", [])
		_check(permits.has("permit_downtown") and permits.has("permit_harbor"), "UnlockedPermits persisted downtown + harbor")

	await _finish()

func _check(condition: bool, message: String) -> void:
	if condition:
		return
	_failures.append(message)
	push_error("PERMITS_DISTRICTS_RIVALS_SMOKE_FAIL: %s" % message)

func _wait_frames(count: int) -> void:
	for _i in count:
		await process_frame

func _finish() -> void:
	if is_instance_valid(_scene):
		var shell := _scene.find_child("RetroNeonCabShell", true, false) as Node
		if shell != null and shell.has_method("ExitToMainMenu"):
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

	await AudioDrain.wait_for_release(self)
	var collector_script: Script = load("res://tests/harness/HarnessProbe.cs")
	var collector := collector_script.new() as Node if collector_script != null else null
	if collector != null:
		root.add_child(collector)
		collector.call("CollectManagedResources")
		collector.free()

	if _failures.is_empty():
		print("PERMITS_DISTRICTS_RIVALS_SMOKE_PASS")
		quit(0)
	else:
		print("PERMITS_DISTRICTS_RIVALS_SMOKE_FAIL count=%d" % _failures.size())
		quit(1)
