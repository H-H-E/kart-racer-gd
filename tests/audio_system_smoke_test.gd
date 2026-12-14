extends SceneTree

const MAIN_SCENE := "res://default_3d.tscn"
const REQUIRED_BUSES := ["Master", "Music", "Ambience", "Vehicles", "Weapons", "Impacts", "UI", "Voice"]
const REQUIRED_ASSETS := [
	"res://assets/audio/ui/confirm.ogg",
	"res://assets/audio/gameplay/countdown_go.ogg",
	"res://assets/audio/vehicles/engine_idle.wav",
	"res://assets/audio/vehicles/tire_skid.wav",
	"res://assets/audio/ambience/city_traffic.ogg",
	"res://assets/audio/music/game/PTX_01_MeterGlow_B.ogg",
	"res://assets/audio/music/game/PTX_02_DispatchAfterDark_A.ogg",
	"res://assets/audio/music/game/PTX_03_FlagfallFever_B.ogg",
	"res://assets/audio/music/game/PTX_04_RushHourRiot_B.ogg",
]

var _scene_root: Node

func _initialize() -> void:
	call_deferred("_run")

func _run() -> void:
	var audio_manager: Node = get_root().get_node_or_null("AudioManager")
	_expect(audio_manager != null, "AudioManager autoload exists")
	if audio_manager == null:
		await _finish()
		return

	for bus_name in REQUIRED_BUSES:
		_expect(AudioServer.get_bus_index(bus_name) >= 0, "audio bus exists: %s" % bus_name)

	for asset_path in REQUIRED_ASSETS:
		_expect(load(asset_path) != null, "audio asset imports: %s" % asset_path.get_file())

	var packed_scene: PackedScene = load(MAIN_SCENE)
	_scene_root = packed_scene.instantiate()
	get_root().add_child(_scene_root)
	await process_frame
	await process_frame

	var kart: Node = _scene_root.get_node_or_null("Kart")
	_expect(kart != null and kart.get_node_or_null("VehicleAudio") != null, "kart has positional vehicle audio controller")
	_expect(audio_manager.get_node_or_null("CityTraffic") != null, "city ambience player is active")
	_expect(_has_music(audio_manager, "PTX_01_MeterGlow_B.ogg"), "main menu selects Meter Glow B")
	_expect(kart.get_node_or_null("VehicleAudio/MeterMotor") == null, "no synth in the menu")

	var shell: Node = _scene_root.get_node_or_null("RetroNeonCabShell")
	_expect(shell != null, "game shell exists")
	if shell != null:
		# Enter the highway first. A previous solo game sets IsLocalPlayer on the baked cab.
		shell.call("StartEndlessRoadWithSeed", 1337)
		await process_frame
		await process_frame
		var highway := kart.get_node_or_null("VehicleAudio/MeterMotor") as AudioStreamPlayer
		_expect(highway != null and highway.playing, "direct highway start activates the cab")
		shell.call("ExitToMainMenu")
		await process_frame
		shell.call("StartRun")
		await process_frame
		await process_frame
		_expect(_has_music(audio_manager, "PTX_03_FlagfallFever_B.ogg"), "gameplay starts with Flagfall Fever B")
		var motor := kart.get_node_or_null("VehicleAudio/MeterMotor") as AudioStreamPlayer
		_expect(motor != null and motor.playing and motor.bus == &"Vehicles" and motor.stream is AudioStreamGenerator, "local motor streams on Vehicles")
		_expect(_scene_root.find_children("MeterMotor", "AudioStreamPlayer", true, false).size() == 1, "rivals don't duplicate the instrument")
		if motor != null:
			paused = true
			await process_frame
			_expect(motor.stream_paused, "motor follows pause")
			paused = false
			await process_frame
			_expect(motor.playing and not motor.stream_paused, "motor resumes")
			shell.call("ExitToMainMenu")
			await process_frame
			await process_frame
			_expect(not motor.playing, "motor stops on menu return")

	var probe := load("res://tests/harness/MeterMotorProbe.cs").new() as Node
	var preview := OS.get_cmdline_user_args().has("--render-motor")
	_expect(probe.call("CheckMotor", preview), "motor pitch, transposition, dynamics and stereo output")
	probe.free()

	await _finish()

func _has_music(audio_manager: Node, filename: String) -> bool:
	for child_name in ["MusicA", "MusicB"]:
		var player := audio_manager.get_node_or_null(child_name) as AudioStreamPlayer
		if player != null and player.stream != null and player.stream.resource_path.ends_with(filename):
			return true
	return false

func _expect(condition: bool, message: String) -> void:
	if condition:
		print("PASS: %s" % message)
	else:
		push_error("FAIL: %s" % message)
		set_meta("failed", true)

func _finish() -> void:
	paused = false
	await _cleanup()
	if get_meta("failed", false):
		quit(1)
	else:
		print("Audio system smoke test passed.")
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
