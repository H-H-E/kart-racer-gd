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
		"res://artifacts/harness/pit-stop-skills-smoke-%s" % Time.get_ticks_usec())
	var make_error := DirAccess.make_dir_recursive_absolute(_profile_directory)
	_check(make_error == OK, "could create isolated profile dir: %s" % make_error)

	# Seed a v2 records file with Rank >= 5 XP to verify v2 -> v3 migration and unlock full draft pool.
	var records_file_path := _profile_directory.path_join("pain_taxi_records.json")
	var v2_seed := FileAccess.open(records_file_path, FileAccess.WRITE)
	_check(v2_seed != null, "could write seeded v2 records JSON")
	if v2_seed != null:
		v2_seed.store_string(JSON.stringify({
			"SchemaVersion": 2,
			"BestShiftNumber": 2,
			"HighestTotalCash": 1500,
			"DispatchXp": 2600,
			"DispatchRank": 5,
			"Scrap": 120
		}))
		v2_seed.close()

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
	var taxi_mode := _scene.find_child("TaxiMode", true, false) as Node
	var gm := _scene.find_child("GameManager", true, false) as Node
	_check(shell != null and taxi_mode != null and gm != null, "scene exposes shell, TaxiMode, and GameManager")
	if shell == null or taxi_mode == null or gm == null:
		await _finish()
		return

	var init_obs: Dictionary = shell.call("ObserveHarnessState")
	_check(int(init_obs.get("dispatch_rank", 0)) >= 5, "v2 migration preserved rank >= 5")
	_check(int(init_obs.get("cab_mastery_level", 0)) == 1, "v2 migration initialized cab_mastery_level to 1")
	_check(is_equal_approx(float(init_obs.get("surge_multiplier", 0.0)), 1.0), "initial surge_multiplier is 1.0")
	_check(Array(init_obs.get("active_skills", [])).is_empty(), "initial active_skills is empty")

	taxi_mode.set("CountdownSeconds", 0.0)
	shell.call("StartRun")
	for _i in 20:
		if int(taxi_mode.call("GetPhaseValue")) == 2:
			break
		await _wait_physics_frames(1)
	_check(int(taxi_mode.call("GetPhaseValue")) == 2, "TaxiMode entered Active phase")

	var player := gm.call("GetKart", 1) as Node3D
	_check(player != null, "solo run spawned player kart (peer 1)")
	if player == null:
		await _finish()
		return

	# Complete Shift 1 into Intermission to verify Pit Stop skill draft, reroll, cap, and Crown Vic repair discount.
	taxi_mode.call("AddCashScore", 1, 100000)
	await _wait_frames(2)
	_check(int(taxi_mode.call("GetPhaseValue")) == 4, "quota cleared Shift 1 into Intermission Pit Stop")

	gm.call("AwardPayout", 1, 3000)
	await _wait_frames(1)

	var repair_btn := shell.find_child("PitRepairButton", true, false) as Button
	var armor_btn := shell.find_child("PitArmorButton", true, false) as Button
	var card1_btn := shell.find_child("PitSkillCard1", true, false) as Button
	var reroll_btn := shell.find_child("PitRerollButton", true, false) as Button
	_check(repair_btn != null and repair_btn.visible, "PitRepairButton is visible in Pit Stop")
	_check(armor_btn != null and armor_btn.visible, "Shift 1 pins armor_plating as PitArmorButton")
	_check(card1_btn != null and card1_btn.visible, "PitSkillCard1 is visible in Pit Stop")
	_check(reroll_btn != null and reroll_btn.visible, "PitRerollButton is visible in Pit Stop")

	# Buy slot 0 (armor_plating) and verify harness observation updates.
	shell.call("BuyPitSkillSlot", 0)
	_check(bool(gm.call("HasSkill", 1, "armor_plating")), "BuyPitSkillSlot(0) granted armor_plating")
	var mid_obs: Dictionary = shell.call("ObserveHarnessState")
	_check("armor_plating" in Array(mid_obs.get("active_skills", [])), "ObserveHarnessState exposes drafted skill")

	# Verify $75 reroll increments PitRerollCount and spends $75.
	var bank_before_reroll := int(gm.call("GetPlayerMoney", 1))
	shell.call("RerollPitSkills")
	_check(int(gm.call("GetPitRerollCount", 1)) == 1, "RerollPitSkills incremented PitRerollCount")
	_check(int(gm.call("GetPlayerMoney", 1)) == bank_before_reroll - 75, "RerollPitSkills charged $75")

	# Enforce 5-passive skill cap while still permitting nitrous_pack consumable.
	_check(bool(gm.call("TryPurchaseSkill", 1, "fare_radar", -1)), "can draft 2nd passive skill (fare_radar)")
	_check(bool(gm.call("TryPurchaseSkill", 1, "velvet_suspension", -1)), "can draft 3rd passive skill (velvet_suspension)")
	_check(bool(gm.call("TryPurchaseSkill", 1, "auto_flare", -1)), "can draft 4th passive skill (auto_flare)")
	_check(bool(gm.call("TryPurchaseSkill", 1, "double_fare_rig", -1)), "can draft 5th passive skill (double_fare_rig)")
	_check(int(gm.call("GetPassiveSkillCount", 1)) == 5, "GetPassiveSkillCount reports 5/5 cap reached")
	_check(not bool(gm.call("TryPurchaseSkill", 1, "surge_meter", -1)), "6th passive skill rejected at 5/5 cap")
	_check(bool(gm.call("TryPurchaseSkill", 1, "nitrous_pack", -1)), "nitrous_pack consumable succeeds even at 5/5 passive cap")
	_check(int(gm.call("GetNitrousCharges", 1)) == 3, "nitrous_pack granted 3 charges")

	# Verify Auto-Flare intercepts 1 hit per Shift.
	_check(bool(gm.call("TryConsumeAutoFlare", 1)), "TryConsumeAutoFlare intercepts 1st hit in Shift 1")
	_check(not bool(gm.call("TryConsumeAutoFlare", 1)), "TryConsumeAutoFlare only intercepts once in Shift 1")

	# Verify Old-School Grit halves Crown Victoria pit repair cost ($100 -> $50).
	player.call("SetVehicleOption", 5)
	await _wait_frames(1)
	gm.call("ApplyVehicleDamage", 1, 40)
	var bank_before_vic_repair := int(gm.call("GetPlayerMoney", 1))
	shell.call("BuyPitRepair")
	_check(int(gm.call("GetPlayerHealth", 1)) == 100, "Crown Victoria pit repair restored health to 100")
	_check(int(gm.call("GetPlayerMoney", 1)) == bank_before_vic_repair - 50, "Crown Victoria pit repair cost $50 (50% off)")

	# Advance into Shift 2: verify auto_flare re-arms and double_fare_rig queues & promotes a 2nd fare.
	shell.call("AdvanceOrRestartRun")
	for _i in 20:
		if int(taxi_mode.call("GetPhaseValue")) == 2:
			break
		await _wait_physics_frames(1)
	_check(int(taxi_mode.call("GetShiftNumber")) == 2, "advanced to Shift 2")
	_check(bool(gm.call("TryConsumeAutoFlare", 1)), "Auto-Flare Pod re-armed for Shift 2")

	await _wait_frames(2)
	var zones: Array[Node3D] = []
	for child in taxi_mode.get_children():
		if child is Area3D and not child.is_queued_for_deletion() and child.name.begins_with("PickupZone"):
			zones.append(child as Node3D)
	_check(zones.size() >= 2, "Shift 2 spawned >= 2 pickup zones for double_fare_rig")
	if zones.size() >= 2:
		var z1 := zones[0]
		var z2 := zones[1]
		z1.set("LoadTime", 0.05)
		z2.set("LoadTime", 0.05)
		for _step in 40:
			if bool(player.call("HasPassenger")):
				break
			player.set("linear_velocity", Vector3.ZERO)
			player.global_position = z1.global_position + Vector3(0.0, 0.25, 0.0)
			await _wait_physics_frames(1)
		_check(bool(player.call("HasPassenger")), "player boarded primary fare")
		for _step in 40:
			if int(gm.call("GetTrunkFareCount", 1)) == 1:
				break
			player.set("linear_velocity", Vector3.ZERO)
			player.global_position = z2.global_position + Vector3(0.0, 0.25, 0.0)
			await _wait_physics_frames(1)
		_check(int(gm.call("GetTrunkFareCount", 1)) == 1, "double_fare_rig queued 2nd fare in trunk")
		taxi_mode.call("ClearActiveFare", 1, true)
		await _wait_frames(1)
		_check(int(gm.call("GetTrunkFareCount", 1)) == 0, "ClearActiveFare consumed queued trunk fare")
		_check(bool(player.call("HasPassenger")), "queued trunk fare promoted immediately to active passenger")

	# Flush records and verify SchemaVersion == 3 persistence.
	shell.call("ExitToMainMenu")
	await _wait_frames(3)
	var saved_text := FileAccess.get_file_as_string(records_file_path)
	var parsed = JSON.parse_string(saved_text)
	_check(parsed is Dictionary, "saved records JSON parsed cleanly")
	if parsed is Dictionary:
		_check(int(parsed.get("SchemaVersion", 0)) >= 3, "persisted SchemaVersion >= 3")
		_check(int(parsed.get("BestShiftNumber", 0)) >= 2, "v2 BestShiftNumber preserved")
		_check(int(parsed.get("HighestTotalCash", 0)) >= 1500, "v2 HighestTotalCash preserved")
		_check(int(parsed.get("TotalSkillDraftsBought", 0)) >= 6, "persisted TotalSkillDraftsBought >= 6")
		var mastery = parsed.get("CabMasteryXp", [])
		_check(mastery is Array and mastery.size() == 6, "CabMasteryXp persisted with 6 vehicle entries")
		if mastery is Array and mastery.size() == 6:
			_check(int(mastery[0]) + int(mastery[5]) > 0, "CabMasteryXp earned during Shift 1/2 persisted")

	await _finish()

func _check(condition: bool, message: String) -> void:
	if condition:
		return
	_failures.append(message)
	push_error("PIT_STOP_SKILLS_SMOKE_FAIL: %s" % message)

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
		print("PIT_STOP_SKILLS_SMOKE_SUCCESS")
		quit(0)
	else:
		push_error("PIT_STOP_SKILLS_SMOKE_FAILED: %d assertion(s)" % _failures.size())
		quit(1)
