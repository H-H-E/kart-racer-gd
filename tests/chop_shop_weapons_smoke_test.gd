extends Node

const MainScene := preload("res://Main.tscn")

var _failures: Array[String] = []

func _ready() -> void:
	_run.call_deferred()

func _run() -> void:
	var records_file_path := "user://pain_taxi_records.json"
	if FileAccess.file_exists(records_file_path):
		DirAccess.remove_absolute(ProjectSettings.globalize_path(records_file_path))

	var seed_data := {
		"SchemaVersion": 4,
		"DispatchRank": 7,
		"DispatchXp": 3000,
		"Scrap": 1000,
		"NeonCells": 500,
		"ContrabandTech": 500,
		"UnlockedPermits": ["permit_downtown", "permit_harbor", "permit_docks", "permit_ringway"],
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

	_check(shell.find_child("ChopShopButton", true, false) != null, "ChopShopButton present")
	_check(bool(shell.call("TryCraftWeapon", "oil_slick")), "Craft oil_slick Mk.I")
	_check(bool(shell.call("TryCraftWeapon", "emp_horn")), "Craft emp_horn Mk.I")
	_check(bool(shell.call("TryCraftWeapon", "side_flak")), "Craft side_flak Mk.I")
	_check(bool(shell.call("TryCraftWeapon", "magnet_harpoon")), "Craft magnet_harpoon Mk.I")
	_check(bool(shell.call("TryCraftWeapon", "oil_slick")), "Upgrade oil_slick Mk.II")
	_check(bool(shell.call("TryEquipStartingWeapon", "side_flak")), "Equip side_flak as starting weapon")

	var obs: Dictionary = shell.call("ObserveHarnessState")
	_check(str(obs.get("equipped_starting_weapon", "")) == "side_flak", "ObserveHarnessState shows starting weapon")

	shell.call("StartRun")
	await _wait_frames(4)
	var gm := scene.get_node_or_null("GameManager")
	_check(gm != null, "GameManager present")
	if gm != null:
		var wep = gm.call("GetPlayerWeapon", 1)
		_check(wep != null, "Starting crafted weapon equipped at shift start")

	shell.call("ExitToMainMenu")
	await _wait_frames(3)
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(records_file_path))
	_check(parsed is Dictionary and int(parsed.get("SchemaVersion", 0)) == 5, "Persisted SchemaVersion == 5")
	await _finish()

func _check(condition: bool, message: String) -> void:
	if condition:
		return
	_failures.append(message)
	push_error("CHOP_SHOP_SMOKE_FAIL: %s" % message)

func _wait_frames(count: int) -> void:
	for _i in count:
		await get_tree().process_frame

func _finish() -> void:
	if _failures.is_empty():
		print("CHOP_SHOP_SMOKE_PASS")
		get_tree().quit(0)
	else:
		print("CHOP_SHOP_SMOKE_FAIL count=%d" % _failures.size())
		get_tree().quit(1)
