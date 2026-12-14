extends SceneTree

const MAIN_SCENE := "res://default_3d.tscn"

const TEST_RESOLUTIONS := [Vector2i(1280, 720), Vector2i(1920, 1080), Vector2i(2560, 1080), Vector2i(3440, 1440)]

var _scene_root: Node

func _initialize() -> void:
	for argument in OS.get_cmdline_user_args():
		if argument.begins_with("--resolution="):
			var parts := argument.trim_prefix("--resolution=").split("x")
			if parts.size() == 2:
				DisplayServer.window_set_size(Vector2i(int(parts[0]), int(parts[1])))
	call_deferred("_run")

func _run() -> void:
	var packed_scene: PackedScene = load(MAIN_SCENE)
	if packed_scene == null:
		_fail("Unable to load %s" % MAIN_SCENE)
		return

	_scene_root = packed_scene.instantiate()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	probe.call("ConfigureScene", _scene_root, 1337, "res://artifacts/harness/ui-%d" % OS.get_process_id())
	probe.free()
	get_root().add_child(_scene_root)
	await process_frame
	await process_frame

	var shell: Node = _scene_root.get_node_or_null("RetroNeonCabShell")
	_expect(shell != null, "RetroNeonCabShell is instanced in default_3d")
	if shell == null:
		await _finish()
		return

	var main_menu: Control = _find_control(shell, "MainMenuScreen")
	var gameplay: Control = _find_control(shell, "GameplayScreen")
	var pause: Control = _find_control(shell, "PauseScreen")
	var settings: Control = _find_control(shell, "SettingsScreen")
	var credits: Control = _find_control(shell, "CreditsScreen")
	var results: Control = _find_control(shell, "ResultsScreen")
	_expect(main_menu != null and gameplay != null and pause != null and settings != null and credits != null and results != null, "all shell screens exist")
	_expect(main_menu.visible and not gameplay.visible and not pause.visible and not settings.visible and not credits.visible and not results.visible, "main menu is the default screen")
	_expect(paused, "game starts paused behind the main menu")
	_expect(ProjectSettings.get_setting("display/window/size/viewport_width") == 1920 and ProjectSettings.get_setting("display/window/size/viewport_height") == 1080, "UI uses the 1920x1080 logical canvas")
	_expect(ProjectSettings.get_setting("display/window/stretch/mode") == "canvas_items" and ProjectSettings.get_setting("display/window/stretch/aspect") == "expand", "UI canvas expands across aspect ratios")
	_expect(_find_control(shell, "MainMenuScroll") != null, "main menu has a scroll fallback")
	_expect(_all_focusable_controls_have_neighbors(main_menu), "main menu controls have keyboard/gamepad focus neighbors")

	shell.call("StartRun")
	_expect(gameplay.visible and not main_menu.visible and not paused, "StartRun enters active gameplay")
	var countdown: Control = _find_control(shell, "CountdownLabel")
	_expect(countdown != null and countdown.visible, "single-player run displays its start countdown")
	var objective: Control = _find_control(shell, "ObjectiveIndicator")
	_expect(objective != null and objective.visible, "gameplay uses a screen-space objective indicator")
	_expect(_within_safe_area(objective), "objective indicator stays inside the safe area")

	shell.call("TogglePause")
	_expect(pause.visible and gameplay.visible and paused, "TogglePause shows pause overlay and pauses gameplay")

	shell.call("OpenSettings", "pause")
	_expect(settings.visible and pause.visible and paused, "settings opened from pause keeps pause context")

	shell.call("SetPixelation", 8)
	var postprocess: MeshInstance3D = _scene_root.get_node_or_null("Camera3D/MeshInstance3D")
	var material := postprocess.material_override as ShaderMaterial
	_expect(material != null and int(material.get_shader_parameter("pixel_size")) == 8, "pixelation button path updates shader uniform")
	if DisplayServer.get_name() != "headless":
		var world := shell.find_child("PixelWorld", true, false) as SubViewport
		for factor in [1, 2, 3, 4, 8]:
			shell.call("SetPixelation", factor)
			await process_frame
			var grid: bool = factor > 1
			_expect(root.disable_3d == grid and postprocess.visible == (factor > 1), "world rendering switches at %dx" % factor)
			_expect(world != null and (world.render_target_update_mode == SubViewport.UPDATE_ALWAYS) == grid, "only one world viewport renders")
			_expect(int(material.get_shader_parameter("grid_scale")) == (3 if factor == 3 else (2 if grid else 1)), "pixel size accounts for world resolution")
		_expect(world != null and world.size == (root.size + Vector2i.ONE) / 2, "world grid follows display pixels")
		for index in 4:
			var button := shell.find_child("Look" + ["CLASSIC","NEON","ARCADE","CLEAR"][index], true, false) as Button
			button.pressed.emit()
			await process_frame
			_expect(material.get_shader_parameter("treatment") == index and material.get_shader_parameter("pixel_size") == [2,2,3,1][index], "display preset %d applies" % index)

	shell.call("CloseSettings")
	_expect(pause.visible and not settings.visible and paused, "closing pause settings returns to pause")

	shell.call("ResumeRun")
	_expect(gameplay.visible and not pause.visible and not paused, "ResumeRun returns to gameplay")

	var reward := _find_control(shell, "FloatingCashLabel") as Label
	shell.call("TriggerFloatingCash", "TAKEDOWN! +BOOST", Color.ORANGE)
	await create_timer(1.3).timeout
	_expect(reward.visible and reward.modulate.a > 0.0 and reward.modulate.a < 1.0, "score popup fades after the rise")
	shell.call("TriggerFloatingCash", "RIVAL WRECKED!", Color.GOLD)
	await create_timer(0.5).timeout
	_expect(reward.visible and reward.modulate.a == 1.0 and reward.text == "RIVAL WRECKED!", "a newer reward survives the old expiry")
	await create_timer(1.2).timeout
	_expect(not reward.visible, "reward ends after its own animation")

	shell.call("ExitToMainMenu")
	_expect(main_menu.visible and not gameplay.visible and paused, "ExitToMainMenu restores main menu")

	shell.call("OpenCredits")
	_expect(credits.visible and not main_menu.visible, "OpenCredits shows credits")

	shell.call("CloseCredits")
	_expect(main_menu.visible and not credits.visible, "CloseCredits returns to main")

	await _finish()

func _all_focusable_controls_have_neighbors(parent: Node) -> bool:
	for child in parent.get_children():
		if child is Control and child.focus_mode == Control.FOCUS_ALL:
			if child.focus_neighbor_top.is_empty() or child.focus_neighbor_bottom.is_empty():
				return false
		if not _all_focusable_controls_have_neighbors(child):
			return false
	return true

func _within_safe_area(control: Control) -> bool:
	var viewport_size := get_root().get_visible_rect().size
	var rect := control.get_global_rect()
	return rect.position.x >= 0 and rect.position.y >= 0 and rect.end.x <= viewport_size.x and rect.end.y <= viewport_size.y

func _find_control(parent: Node, node_name: String) -> Control:
	return parent.find_child(node_name, true, false) as Control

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
		print("Retro Neon Cab UI shell smoke test passed.")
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
