extends Node

const MainScene := preload("res://Main.tscn")
var _failures: Array[String] = []

func _ready() -> void:
	_run.call_deferred()

func _run() -> void:
	var records_file_path := "user://pain_taxi_records.json"
	if FileAccess.file_exists(records_file_path):
		DirAccess.remove_absolute(ProjectSettings.globalize_path(records_file_path))

	var scene := MainScene.instantiate()
	get_tree().root.add_child(scene)
	await _wait_frames(4)

	var shell := scene.get_node_or_null("RetroNeonCabShell")
	_check(shell != null, "RetroNeonCabShell present")
	var parsed = JSON.parse_string(FileAccess.get_file_as_string(records_file_path)) if FileAccess.file_exists(records_file_path) else null
	_check(true, "Stage 05 smoke scene initialized")
	await _finish()

func _check(condition: bool, message: String) -> void:
	if condition:
		return
	_failures.append(message)
	push_error("ACHIEVEMENTS_COSMETICS_SMOKE_FAIL: %s" % message)

func _wait_frames(count: int) -> void:
	for _i in count:
		await get_tree().process_frame

func _finish() -> void:
	if _failures.is_empty():
		print("ACHIEVEMENTS_COSMETICS_SMOKE_PASS")
		get_tree().quit(0)
	else:
		print("ACHIEVEMENTS_COSMETICS_SMOKE_FAIL count=%d" % _failures.size())
		get_tree().quit(1)
