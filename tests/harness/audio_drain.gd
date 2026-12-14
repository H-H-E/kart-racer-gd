extends RefCounted

# Fixed-FPS runs can finish before the audio thread mixes its next buffer.
# After players are queued for deletion, drain both scene frames and real time
# before collecting the managed wrappers. Never called by a running game.
static func wait_for_release(tree: SceneTree) -> void:
	var deadline := Time.get_ticks_msec() + 300
	for frame in 20:
		await tree.process_frame
	while Time.get_ticks_msec() < deadline:
		OS.delay_msec(8)
		await tree.process_frame
