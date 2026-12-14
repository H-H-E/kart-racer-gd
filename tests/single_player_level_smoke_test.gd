extends SceneTree

const MAIN_SCENE := "res://default_3d.tscn"
const LOCAL_PLAYER_ID := 1

var _scene_root: Node

func _initialize() -> void:
	call_deferred("_run")

func _run() -> void:
	var packed_scene: PackedScene = load(MAIN_SCENE)
	if packed_scene == null:
		_fail("Unable to load %s" % MAIN_SCENE)
		await _finish()
		return

	_scene_root = packed_scene.instantiate()
	# Synthetic quotas and payouts must never become the player's records.
	var profile_probe := preload("res://tests/harness/HarnessProbe.cs").new()
	var profile := "res://artifacts/harness/single-player-%d-%d" % [OS.get_process_id(), Time.get_ticks_usec()]
	profile_probe.call("ConfigureScene", _scene_root, 1337, profile)
	profile_probe.free()
	get_root().add_child(_scene_root)
	await process_frame
	await physics_frame

	var shell: Node = _scene_root.get_node_or_null("RetroNeonCabShell")
	var mode: Node = _scene_root.get_node_or_null("Modes/TaxiMode")
	var manager: Node = _scene_root.get_node_or_null("GameManager")
	var kart: RigidBody3D = _scene_root.get_node_or_null("Kart")
	_expect(shell != null and mode != null and manager != null and kart != null, "single-player scene dependencies exist")
	if shell == null or mode == null or manager == null or kart == null:
		await _finish()
		return

	_expect(int(mode.call("GetCurrentCashQuota")) == 750, "endless run uses the designed starting cash quota")
	mode.set("WinningCashTarget", 100000)
	shell.call("StartRun")
	await process_frame
	await physics_frame

	var countdown: Control = shell.find_child("CountdownLabel", true, false) as Control
	_expect(int(mode.call("GetPhaseValue")) == 1, "solo shift begins with a countdown")
	_expect(not bool(kart.call("GetControlsEnabled")), "driving controls are locked during the countdown")
	_expect(countdown != null and countdown.visible, "countdown is visible to the player")
	_expect(await _wait_for_phase(mode, 2, 300), "countdown transitions into the active match phase")
	_expect(bool(kart.call("GetControlsEnabled")), "driving controls unlock when the shift starts")
	_expect(int(manager.call("GetRegisteredPlayerCount")) == 3, "one player and two AI rivals are registered")
	var cab_path := "VisualContainer/NeonCabVisual/NeonCabSource"
	var hero := kart.get_node(cab_path) as MeshInstance3D
	var rival_a := _scene_root.get_node("100/" + cab_path) as MeshInstance3D
	var rival_b := _scene_root.get_node("101/" + cab_path) as MeshInstance3D
	var paint := (hero.mesh as ArrayMesh).surface_find_by_name("NCAB_MAT_Paint_Solar")
	var bulb := (hero.mesh as ArrayMesh).surface_find_by_name("NCAB_MAT_Headlamp")
	_expect(hero.mesh == rival_a.mesh and hero.mesh == rival_b.mesh, "rivals share the batched cab mesh")
	_expect(hero.get_surface_override_material(paint) == null and rival_a.get_active_material(paint) != hero.get_active_material(paint)
			and rival_b.get_active_material(paint) != rival_a.get_active_material(paint), "rival paint stays off the player cab")
	_expect(hero.get_active_material(bulb) is ShaderMaterial and rival_a.get_active_material(bulb).get_shader_parameter("rival")
			and not hero.get_active_material(bulb).get_shader_parameter("rival"), "only AI cabs have striped roof signs")
	_expect(kart.get_node("VisualContainer/HeadlightLeft").visible, "player keeps the headlight beams")
	for id in ["100", "101"]:
		var rival := _scene_root.get_node(id)
		for lamp in rival.find_children("*", "Light3D", true, false):
			_expect(not lamp.is_visible_in_tree(), "AI uses emissive lenses without a live " + str(lamp.name))
	_expect(bool(kart.get("IsLocalPlayer")), "scene kart is configured as the local player")
	_expect(kart.get_node_or_null("CompassArrow") != null, "local player receives objective navigation")
	_expect(int(mode.call("GetActivePickupCount")) > 0, "fare pickup zones are available")
	_expect(int(kart.call("GetVehicleOptionCount")) >= 5, "garage exposes multiple vehicle options")
	# Start from a non-default option even on a clean profile. The old visual
	# must release its name before its replacement is added in the same frame.
	kart.call("SetVehicleOption", 2)
	kart.call("SetVehicleOption", 1)
	await process_frame
	_expect(kart.get_node_or_null("VisualContainer/VehicleOptionVisual") != null, "selected garage vehicle replaces the default cab visual")
	kart.call("SetVehicleOption", 0)

	var first_fare_completed := await _complete_fare(mode, manager, kart)
	_expect(first_fare_completed, "first passenger can be picked up and delivered")
	var first_payout := int(manager.call("GetPlayerMoney", LOCAL_PLAYER_ID))
	_expect(first_payout > 0, "first delivery awards cash")
	_expect(int(kart.get("LastFarePayoutMs")) > 0, "delivery records a fare payout breakdown for the HUD")
	_expect(not bool(kart.call("HasPassenger")), "first delivery clears the passenger")
	_expect(mode.call("GetPlayerDestination", LOCAL_PLAYER_ID) == Vector3.ZERO, "first delivery clears the destination")

	var second_fare_completed := await _complete_fare(mode, manager, kart)
	_expect(second_fare_completed, "a second fare can be completed without restarting")
	_expect(int(manager.call("GetPlayerMoney", LOCAL_PLAYER_ID)) > first_payout, "second delivery increases cash")

	manager.call("ApplyVehicleDamage", LOCAL_PLAYER_ID, 50)
	mode.call("AddCashScore", LOCAL_PLAYER_ID, 100000)
	await process_frame
	var results: Control = shell.find_child("ResultsScreen", true, false) as Control
	var repair_button: Button = shell.find_child("PitRepairButton", true, false) as Button
	_expect(int(mode.call("GetPhaseValue")) == 4, "cash quota clears the shift into intermission")
	_expect(int(mode.call("GetWinnerPeerId")) == LOCAL_PLAYER_ID, "local player is recorded as the winner")
	_expect(int(mode.call("GetShiftNumber")) == 1, "first cleared shift is recorded")
	_expect(results != null and results.visible, "cleared shift opens the intermission screen")
	_expect(paused, "intermission safely pauses the level")
	_expect(repair_button != null and repair_button.visible and not repair_button.disabled, "damaged taxi can buy a pit repair")
	# The two deliveries above pay 110 + 165, which cannot cover both a $100 pit repair and the
	# $200 armor plating. Bank the cash the storefront assertions need before spending it.
	manager.call("AwardPayout", LOCAL_PLAYER_ID, 1000)
	await process_frame
	var bank_before_repair := int(manager.call("GetPlayerMoney", LOCAL_PLAYER_ID))
	shell.call("BuyPitRepair")
	_expect(int(manager.call("GetPlayerHealth", LOCAL_PLAYER_ID)) == 100, "pit repair restores taxi health")
	_expect(int(manager.call("GetPlayerMoney", LOCAL_PLAYER_ID)) == bank_before_repair - 100, "pit repair spends earned cash")
	var standings := shell.find_child("ResultStandingsLabel", true, false) as Label
	_expect(standings.text.contains("BANK: $%d" % (bank_before_repair - 100)), "pit receipt updates the bank after spending")
	var armor_button: Button = shell.find_child("PitArmorButton", true, false) as Button
	_expect(armor_button != null and armor_button.visible, "garage storefront provides armor plating upgrade")
	shell.call("BuyArmorUpgrade")
	_expect(bool(manager.call("HasArmorPlating", LOCAL_PLAYER_ID)), "buying armor plating equips damage resistance")

	mode.set("MatchDurationSeconds", 0.15)
	mode.set("CountdownSeconds", 0.0)
	mode.set("WinningCashTarget", 100000)
	shell.call("AdvanceOrRestartRun")
	await process_frame
	_expect(int(manager.call("GetRegisteredPlayerCount")) == 3, "advancing keeps rivals without duplicating them")
	_expect(int(mode.call("GetShiftNumber")) == 2, "advancing starts the second shift")
	_expect(int(mode.call("GetCurrentCashQuota")) == 100250, "second shift raises the cash quota")
	_expect(int(mode.call("GetTotalRunCash")) >= 100000, "run cash carries across shifts")
	mode.call("AddCashScore", LOCAL_PLAYER_ID, 100250)
	await process_frame
	_expect(int(mode.call("GetPhaseValue")) == 4, "second quota opens another intermission")
	shell.call("AdvanceOrRestartRun")
	await process_frame
	_expect(int(mode.call("GetShiftNumber")) == 3, "endless run advances into a third shift")
	_expect(int(mode.call("GetCurrentCashQuota")) == 100500, "third shift raises the quota again")
	_expect(int(manager.call("GetRegisteredPlayerCount")) == 4, "third shift adds an escalating Rival")
	var timer_finished := await _wait_for_phase(mode, 3, 120)
	_expect(timer_finished, "missing the quota when time expires ends the run")
	_expect(results.visible, "run failure returns to the results screen")
	shell.call("AdvanceOrRestartRun")
	await process_frame
	_expect(int(mode.call("GetShiftNumber")) == 1, "run-over primary action starts a fresh run")
	_expect(int(mode.call("GetCurrentCashQuota")) == 100000, "fresh run resets to the starting quota")
	_expect(int(mode.call("GetTotalRunCash")) == 0, "fresh run clears accumulated run cash")
	_expect(int(manager.call("GetRegisteredPlayerCount")) == 3, "fresh run resets to the base Rival count")

	await _finish()

func _complete_fare(mode: Node, manager: Node, kart: RigidBody3D) -> bool:
	var available := int(mode.call("GetActivePickupCount"))
	var zone := _find_pickup(mode)
	if zone == null:
		_fail("No valid pickup zone remained for fare test")
		return false

	zone.set("LoadTime", 0.05)
	_teleport_kart(kart, zone.global_position)
	if not await _wait_for_passenger(kart, true, 120):
		_fail("Passenger did not board inside pickup zone")
		return false
	_expect(kart.get_node_or_null("VisualContainer/PassengerInCab") != null, "boarding adds the visible passenger to the taxi cabin")
	await process_frame
	_expect(int(mode.call("GetActivePickupCount")) == available, "boarding replaces the consumed pickup")
	_expect(mode.get_node_or_null("DropoffArea_1/Visual/HolographicArrow") != null, "local passenger receives a visible destination")

	var destination: Vector3 = mode.call("GetPlayerDestination", LOCAL_PLAYER_ID)
	if destination == Vector3.ZERO:
		_fail("Boarded passenger did not receive a destination")
		return false

	_teleport_kart(kart, destination)
	if not await _wait_for_passenger(kart, false, 120):
		_fail("Passenger did not complete drop-off")
		return false
	_expect(kart.get_parent().get_node_or_null("PassengerInCab") != null, "drop-off releases a visible passenger from the taxi")

	await process_frame
	return true

func _find_pickup(mode: Node) -> Area3D:
	for child in mode.get_children():
		if child is Area3D and child.name.begins_with("PickupZone") and not child.is_queued_for_deletion():
			return child
	return null

func _teleport_kart(kart: RigidBody3D, position: Vector3) -> void:
	kart.linear_velocity = Vector3.ZERO
	kart.angular_velocity = Vector3.ZERO
	kart.global_position = position + Vector3.UP * 0.65
	kart.sleeping = false

func _wait_for_passenger(kart: Node, expected: bool, max_frames: int) -> bool:
	for _frame in range(max_frames):
		if bool(kart.call("HasPassenger")) == expected:
			return true
		await physics_frame
	return false

func _wait_for_phase(mode: Node, expected_phase: int, max_frames: int) -> bool:
	for _frame in range(max_frames):
		if int(mode.call("GetPhaseValue")) == expected_phase:
			return true
		await physics_frame
	return false

func _expect(condition: bool, message: String) -> void:
	if condition:
		print("PASS: %s" % message)
	else:
		_fail(message)

func _fail(message: String) -> void:
	push_error("FAIL: %s" % message)
	set_meta("failed", true)

func _finish() -> void:
	paused = false
	await _cleanup()
	if get_meta("failed", false):
		quit(1)
	else:
		print("Single-player level end-to-end smoke test passed.")
		quit(0)

func _cleanup() -> void:
	if _scene_root == null or not is_instance_valid(_scene_root):
		return
	var shell := _scene_root.get_node_or_null("RetroNeonCabShell") as Node
	if shell != null and shell.has_method("ExitToMainMenu"):
		shell.call("ExitToMainMenu")
	var director := get_root().find_child("EndlessRoadDirector", true, false) as Node
	if director != null and director.has_method("Deactivate"):
		director.call("Deactivate")
	var mode := get_root().get_node_or_null("EndlessRoadMode") as Node
	if mode != null and mode.has_method("ResetRun"):
		mode.call("ResetRun")
	var probe_script: Script = load("res://tests/harness/HarnessProbe.cs")
	var probe := probe_script.new() as Node if probe_script != null else null
	if probe != null:
		get_root().add_child(probe)
		probe.call("ReleaseAudioManagerResources")
	var audio_manager := get_root().get_node_or_null("AudioManager") as Node
	if audio_manager != null:
		audio_manager.queue_free()
	var scene_to_free := _scene_root
	_scene_root = null
	if current_scene == scene_to_free:
		current_scene = null
	scene_to_free.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	if probe != null:
		probe.call("CollectManagedResources")
		probe.free()
