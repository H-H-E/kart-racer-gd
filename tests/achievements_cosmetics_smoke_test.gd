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
		"res://artifacts/harness/achievements-cosmetics-smoke-%s" % Time.get_ticks_usec())
	var make_error := DirAccess.make_dir_recursive_absolute(profile_dir)
	_check(make_error == OK, "could create isolated profile dir: %s" % make_error)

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
	_check(true, "Stage 05 smoke scene initialized")
	await _finish()

func _check(condition: bool, message: String) -> void:
	if condition:
		return
	_failures.append(message)
	push_error("ACHIEVEMENTS_COSMETICS_SMOKE_FAIL: %s" % message)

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
		print("ACHIEVEMENTS_COSMETICS_SMOKE_PASS")
		quit(0)
	else:
		print("ACHIEVEMENTS_COSMETICS_SMOKE_FAIL count=%d" % _failures.size())
		quit(1)
