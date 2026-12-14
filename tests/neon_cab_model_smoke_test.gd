extends SceneTree

const KART_SCENE := "res://kart.tscn"
const MODULAR_SOURCE := "res://assets/neon-cab/neon_cab.glb"


func _initialize() -> void:
	call_deferred("_run")


func _run() -> void:
	var packed := load(KART_SCENE) as PackedScene
	if packed == null:
		_fail("Unable to load %s." % KART_SCENE)
		return

	var kart := packed.instantiate() as Node3D
	get_root().add_child(kart)
	await process_frame

	var visual_container := kart.get_node_or_null("VisualContainer") as Node3D
	var neon_cab := kart.get_node_or_null(
		"VisualContainer/NeonCabVisual/NeonCabSource"
	) as MeshInstance3D
	if visual_container == null or neon_cab == null or neon_cab.mesh == null:
		_fail("Kart is missing the Neon Cab visual hierarchy.")
		return

	if kart.get_node_or_null("VisualContainer/ambulance") != null:
		_fail("Legacy ambulance visual is still present.")
		return

	var baked := neon_cab.mesh as ArrayMesh
	if baked == null or baked.get_meta("source_md5", "") != FileAccess.get_md5(MODULAR_SOURCE):
		_fail("Neon Cab bake is stale. Run tools/bake_neon_cab.gd after importing the GLB.")
		return
	if baked.get_surface_count() > 16 or neon_cab.cast_shadow != GeometryInstance3D.SHADOW_CASTING_SETTING_OFF:
		_fail("Expected one batched cab with at most 16 material surfaces.")
		return
	var caster := neon_cab.get_node_or_null("Silhouette") as MeshInstance3D
	if caster == null or caster.cast_shadow != GeometryInstance3D.SHADOW_CASTING_SETTING_SHADOWS_ONLY or caster.mesh.get_surface_count() != 1 or caster.mesh.get_meta("source_md5", "") != baked.get_meta("source_md5"):
		_fail("Missing or stale single-surface cab shadow.")
		return

	# The source still needs its editable modules. Align them with the runtime
	# mesh for the orientation test, without rendering a second cab.
	var source := (load(MODULAR_SOURCE) as PackedScene).instantiate() as Node3D
	source.visible = false
	neon_cab.add_child(source)
	var mesh_nodes := source.find_children("*", "MeshInstance3D", true, false)
	if mesh_nodes.size() < 150:
		_fail("Expected the modular Neon Cab mesh hierarchy; found %d meshes." % mesh_nodes.size())
		return

	var indices_by_material := {}
	var opaque_indices := 0
	for part: MeshInstance3D in mesh_nodes:
		for i in part.mesh.get_surface_count():
			var key := part.get_active_material(i).resource_name
			if part.get_active_material(i).transparency == BaseMaterial3D.TRANSPARENCY_DISABLED:
				opaque_indices += part.mesh.surface_get_array_index_len(i)
			indices_by_material[key] = indices_by_material.get(key, 0) + part.mesh.surface_get_array_index_len(i)
	if opaque_indices != caster.mesh.surface_get_array_index_len(0):
		_fail("Cab shadow must include every opaque source triangle and skip the glass.")
		return
	for i in baked.get_surface_count():
		var key := baked.surface_get_name(i)
		if not baked.surface_get_material(i) or indices_by_material.get(key, -1) != baked.surface_get_array_index_len(i):
			_fail("Unexpected baked geometry for material %s." % key)
			return
		indices_by_material.erase(key)
	if not indices_by_material.is_empty():
		_fail("Missing baked materials: %s" % str(indices_by_material.keys()))
		return

	var relative_transform := visual_container.global_transform.affine_inverse() * neon_cab.global_transform
	var bounds: AABB = relative_transform * baked.get_aabb()
	if bounds.size.x < 1.35 or bounds.size.x > 1.65:
		_fail("Unexpected Neon Cab width: %.3f m." % bounds.size.x)
		return
	if bounds.size.y < 1.45 or bounds.size.y > 1.75:
		_fail("Unexpected Neon Cab height: %.3f m." % bounds.size.y)
		return
	if bounds.size.z < 2.80 or bounds.size.z > 3.15:
		_fail("Unexpected Neon Cab length: %.3f m." % bounds.size.z)
		return
	if bounds.position.y < -0.5 or bounds.position.y > -0.3:
		_fail("Neon Cab ground alignment is out of range: %.3f m." % bounds.position.y)
		return

	var front_bumper := neon_cab.find_child("NCAB_MOD_FrontBumper_A", true, false) as Node3D
	var rear_bumper := neon_cab.find_child("NCAB_MOD_RearBumper_A", true, false) as Node3D
	if front_bumper == null or rear_bumper == null:
		_fail("Neon Cab modular bumper nodes were not preserved by GLB import.")
		return

	var front_z := visual_container.to_local(front_bumper.global_position).z
	var rear_z := visual_container.to_local(rear_bumper.global_position).z
	if front_z <= rear_z:
		_fail("Neon Cab is not facing the kart's +Z driving direction.")
		return

	print(
		"PASS: Neon Cab integrated | meshes=%d surfaces=%d bounds=%s front_z=%.3f rear_z=%.3f"
		% [mesh_nodes.size(), baked.get_surface_count(), bounds, front_z, rear_z]
	)
	mesh_nodes.clear()
	front_bumper = null
	rear_bumper = null
	neon_cab = null
	visual_container = null
	kart.free()
	kart = null
	packed = null
	var probe_script: Script = load("res://tests/harness/HarnessProbe.cs")
	var probe := probe_script.new() as Node if probe_script != null else null
	if probe != null:
		get_root().add_child(probe)
		probe.call("ReleaseAudioManagerResources")
	var audio := get_root().get_node_or_null("AudioManager") as Node
	if audio != null:
		audio.free()
	audio = null
	# Audio playbacks are released by the audio server over several frames after the streams are
	# stopped and nulled. A short settle lets the runner see them as leaked resources, so wait
	# long enough for teardown to finish before quitting.
	var deadline := Time.get_ticks_msec() + 250
	for _index in 20:
		await process_frame
	while Time.get_ticks_msec() < deadline:
		OS.delay_msec(8)
		await process_frame
	if probe != null:
		probe.call("CollectManagedResources")
		probe.free()
	quit(0)

func _fail(message: String) -> void:
	push_error("FAIL: %s" % message)
	quit(1)
