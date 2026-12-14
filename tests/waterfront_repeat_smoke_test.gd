extends SceneTree

## A moving origin must never swap the scenery within sight of the driver.
## Run with the OpenGL renderer for the optional before/after captures.
const LENGTH := 640.0
var _failed := false

func _initialize() -> void:
	call_deferred("_run")

func _run() -> void:
	var output := ""
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--output="):
			output = arg.trim_prefix("--output=")
			DirAccess.make_dir_recursive_absolute(output)
	var camera := Camera3D.new()
	root.add_child(camera)
	camera.make_current()
	camera.rotation.y = PI
	camera.fov = 76.0
	var skyline := preload("res://DistantSkyline.cs").new()
	root.add_child(skyline)
	skyline.call("SetHighway", true)
	var district := skyline.get_node("ExpresswayDistrict") as Node3D
	_check(district.get_child_count() == 2, "Expected exactly two expressway scenery batches")
	for tile in [1, 2, 3]:
		var previous := {}
		for side in [-1, 1]:
			camera.position = Vector3(0, 2.5, tile * LENGTH + side * 0.01)
			for frame in 3: await process_frame
			var expected: float = (tile - 1 if side < 0 else tile) * LENGTH
			_check(is_equal_approx(district.global_position.z, expected), "Wrong origin at %s" % camera.position.z)
			if DisplayServer.get_name() == "headless": continue
			await RenderingServer.frame_post_draw
			for node: MultiMeshInstance3D in district.get_children():
				var transforms := _nearby(node, tile * LENGTH)
				_check(not transforms.is_empty(), "Missing scenery in " + str(node.name))
				if side < 0:
					previous[node.name] = transforms
				else:
					_check(previous[node.name] == transforms, "Changed scenery at seam in " + str(node.name))
			if not output.is_empty():
				var path := output.path_join("seam-%d-%s.png" % [tile, "before" if side < 0 else "after"])
				_check(root.get_texture().get_image().save_png(path) == OK, "Cannot save " + path)
	skyline.call("SetHighway", false)
	_check(not district.visible, "Expressway still visible after exit")
	skyline.free()
	camera.free()
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	probe.call("ReleaseAudioManagerResources")
	root.get_node("AudioManager").queue_free()
	for frame in 20:
		OS.delay_msec(8)
		await process_frame
	probe.call("CollectManagedResources")
	probe.free()
	if not _failed: print("PASS: Three 640 m origin changes (", DisplayServer.get_name(), ")")
	quit(1 if _failed else 0)

func _nearby(node: MultiMeshInstance3D, seam: float) -> Dictionary:
	var items := {}
	var batch := node.multimesh
	for i in batch.instance_count:
		var pose := node.global_transform * batch.get_instance_transform(i)
		if absf(pose.origin.z - seam) > LENGTH * 0.75: continue
		# Quantize translation to a centimetre after shifting large world coordinates.
		var key := [pose.origin.snapped(Vector3.ONE * 0.01), pose.basis]
		if batch.use_custom_data: key.append(batch.get_instance_custom_data(i))
		items[key] = items.get(key, 0) + 1
	return items

func _check(ok: bool, message: String) -> void:
	if not ok:
		push_error(message)
		_failed = true
