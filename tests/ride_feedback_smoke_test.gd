extends SceneTree

# Run with --fixed-fps 60, or add --write-movie for a synchronized visual/audio review.
var failed := false

func _initialize() -> void:
	call_deferred("_run")

func _check(ok: bool, message: String) -> void:
	if not ok:
		failed = true
		push_error("FAIL: " + message)
	else:
		print("PASS: " + message)

func _wait(seconds: float) -> void:
	await create_timer(seconds, true, true).timeout

func _run() -> void:
	var scene := preload("res://default_3d.tscn").instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	probe.call("ConfigureScene", scene, 1337, "res://artifacts/harness/feedback-%d" % OS.get_process_id())
	root.add_child(scene)
	current_scene = scene
	await process_frame
	await process_frame
	var shell := scene.get_node("RetroNeonCabShell")
	var kart := scene.get_node("Kart") as RigidBody3D
	var mode := root.get_node("EndlessRoadMode")
	var tag := shell.find_child("ShiftTag", true, false) as Label
	var arrow := shell.find_child("HeadingArrow", true, false) as Label
	var prompt := shell.find_child("DrivingPrompt", true, false) as Label
	var countdown := shell.find_child("CountdownLabel", true, false) as Label
	var cash := shell.find_child("FloatingCashLabel", true, false) as Label
	var speech := shell.find_child("PassengerSpeechPanel", true, false) as PanelContainer

	shell.call("StartRun")
	await _wait(3.25)
	_check(tag.text.contains("SHIFT 1") and tag.text.contains("QUOTA"), "first shift shows quota before a fare")
	_check(arrow.visible and arrow.pivot_offset.is_equal_approx(arrow.size * 0.5), "navigation arrow rotates in place")
	probe.call("ArrangePassenger", scene, true)
	await _wait(0.4)
	_check(prompt.visible and prompt.text.contains("WAIT") and not arrow.visible, "boarding holds directions")
	kart.call("SetBoardingProgress", 0.0)
	await _wait(0.35)
	_check(prompt.visible and prompt.text.contains("GO") and arrow.visible, "boarding completion gives a departure cue")
	await _wait(0.6)
	_check(not prompt.visible, "GO clears even when stationary")
	probe.call("ArrangeDropoff", scene)
	await _wait(1.1)
	_check(cash.visible and cash.text.contains("PAID") and speech.visible, "delivery displays both payout and receipt")
	var receipt := speech.get_child(0) as Label
	_check(receipt.text.contains("BASE") and receipt.text.contains("CLEAN"), "clean driving bonus is itemized")
	_check(not speech.get_global_rect().intersects(prompt.get_global_rect()), "receipt and boarding prompt have separate space")
	await _wait(1.8)
	_check(not cash.visible, "cash animation expires")
	shell.call("ExitToMainMenu")
	await process_frame
	shell.call("StartEndlessRoadWithSeed", 1337)
	_check(not kart.call("GetControlsEnabled"), "highway countdown locks the cab")
	for second in [3, 2, 1]:
		await _wait(0.4)
		_check(countdown.visible and countdown.text == str(second), "highway countdown %d" % second)
		await _wait(0.6)
	await _wait(0.25)
	_check(not countdown.visible and int(mode.get("State")) == 2 and tag.text.contains("BOOST"), "highway starts with driving hints")
	_check(kart.call("GetControlsEnabled"), "highway start releases controls")
	Input.action_press("boost")
	await _wait(0.75)
	Input.action_release("boost")
	await _wait(1.1)
	shell.call("TogglePause")
	await _wait(0.25)
	shell.call("RestartRun")
	await _wait(0.25)
	_check(int(mode.get("RunSeed")) == 1337 and int(mode.get("State")) == 1 and not paused, "pause retry keeps the same highway")
	await _wait(3.1)
	mode.set("Health", 1.0)
	mode.call("ApplyImpact", 2)
	await _wait(1.5)
	_check(paused and shell.find_child("ResultsScreen", true, false).visible, "wreck enters results")
	shell.call("AdvanceOrRestartRun")
	await _wait(0.25)
	_check(not paused and int(mode.get("State")) == 1 and int(mode.get("RunSeed")) == 1337, "results retry restarts highway")
	shell.call("ExitToMainMenu")
	await process_frame
	shell.call("StartRun")
	await _wait(0.3)
	_check(int(mode.get("State")) == 0 and tag.text.contains("QUOTA") and not speech.visible, "city HUD returns without prior rewards")
	await _wait(3.0)
	probe.call("ArrangeRepair", scene)
	await _wait(0.5)
	var status := shell.find_child("StatusPill", true, false).get_child(0) as Label
	_check(status.text.contains("REPAIRING") and prompt.visible and not kart.get_node("CompassArrow").visible, "repair status replaces fare instructions")
	await _wait(2.9)
	_check(int(scene.get_node("GameManager").call("GetPlayerHealth", 1)) == 100 and prompt.text.contains("GO") and prompt.visible, "completed repair releases the cab")
	shell.call("ExitToMainMenu")
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	current_scene = null
	scene.queue_free()
	await preload("res://tests/harness/audio_drain.gd").wait_for_release(self)
	probe.call("CollectManagedResources")
	probe.free()
	quit(1 if failed else 0)
