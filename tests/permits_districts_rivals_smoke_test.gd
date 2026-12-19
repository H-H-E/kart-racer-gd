extends Node

const MainScene := preload("res://Main.tscn")

var _failures: Array[String] = []
var _audio_drain: Node = null

func _ready() -> void:
	_run.call_deferred()

func _run() -> void:
	var harness_probe := get_node_or_null("/root/HarnessProbe")
	if harness_probe != null and harness_probe.has_method("Reset"):
		harness_probe.call("Reset")

	var records_file_path := "user://pain_taxi_records.json"
	if FileAccess.file_exists(records_file_path):
		DirAccess.remove_absolute(ProjectSettings.globalize_path(records_file_path))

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
	if fw != null:
		fw.store_string(JSON.stringify(seed_data))
		fw.close()

	var scene := MainScene.instantiate()
	get_tree().root.add_child(scene)
	await _wait_frames(4)

	var shell := scene.get_node_or_null("RetroNeonCabShell")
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
	var taxi_mode := scene.get_node_or_null("TaxiMode")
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
		_check(int(parsed.get("SchemaVersion", 0)) == 4, "persisted SchemaVersion == 4")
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
		await get_tree().process_frame

func _finish() -> void:
	if _failures.is_empty():
		print("PERMITS_DISTRICTS_RIVALS_SMOKE_PASS")
		get_tree().quit(0)
	else:
		print("PERMITS_DISTRICTS_RIVALS_SMOKE_FAIL count=%d" % _failures.size())
		get_tree().quit(1)
