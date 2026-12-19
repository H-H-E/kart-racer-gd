extends Node

const MainScene := preload("res://Main.tscn")
var _failures: Array[String] = []

func _ready() -> void:
	_run.call_deferred()

func _run() -> void:
	var scene := MainScene.instantiate()
	get_tree().root.add_child(scene)
	await _wait_frames(4)
	_check(scene.get_node_or_null("RetroNeonCabShell") != null, "RetroNeonCabShell present")
	await _finish()

func _check(condition: bool, message: String) -> void:
	if condition:
		return
	_failures.append(message)
	push_error("ENDGAME_RAID_SMOKE_FAIL: %s" % message)

func _wait_frames(count: int) -> void:
	for _i in count:
		await get_tree().process_frame

func _finish() -> void:
	if _failures.is_empty():
		print("ENDGAME_RAID_SMOKE_PASS")
		get_tree().quit(0)
	else:
		print("ENDGAME_RAID_SMOKE_FAIL count=%d" % _failures.size())
		get_tree().quit(1)
