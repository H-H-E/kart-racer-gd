extends SceneTree

## Regenerate after importing a changed modular GLB with Godot 4.6.
## godot --headless --path . --script res://tools/bake_neon_cab.gd
const SOURCE := "res://assets/neon-cab/neon_cab.glb"
const OUTPUT := "res://assets/neon-cab/neon_cab_batched.res"
const SHADOW := "res://assets/neon-cab/neon_cab_shadow.res"


func _initialize() -> void:
	call_deferred("_bake")


func _bake() -> void:
	var source := (load(SOURCE) as PackedScene).instantiate() as Node3D
	root.add_child(source)
	var batches := {}
	var caster := SurfaceTool.new()
	caster.begin(Mesh.PRIMITIVE_TRIANGLES)
	var inverse := source.global_transform.affine_inverse()
	var parts := source.find_children("*", "MeshInstance3D", true, false)
	for part: MeshInstance3D in parts:
		# Only the rigid Neon Cab uses this bake. Independently moving parts
		# and damage morphs need to stay separate on other vehicles.
		var transform := inverse * part.global_transform
		if part.skin or part.get_blend_shape_count() or not part.is_visible_in_tree() or transform.basis.determinant() <= 0:
			push_error("Cannot bake %s as static geometry" % part.name)
			quit(1)
			return
		for i in part.mesh.get_surface_count():
			var material := part.get_active_material(i)
			if not batches.has(material):
				var builder := SurfaceTool.new()
				builder.begin(Mesh.PRIMITIVE_TRIANGLES)
				batches[material] = builder
			batches[material].append_from(part.mesh, i, transform)
			# The shadow map needs the opaque silhouette only. Keep glass out.
			if material is BaseMaterial3D and material.transparency == BaseMaterial3D.TRANSPARENCY_DISABLED:
				caster.append_from(part.mesh, i, transform)

	var importer := ImporterMesh.new()
	for material: Material in batches:
		var builder: SurfaceTool = batches[material]
		builder.optimize_indices_for_cache()
		importer.add_surface(Mesh.PRIMITIVE_TRIANGLES, builder.commit_to_arrays(),
				[], {}, material.duplicate(), material.resource_name)
	importer.generate_lods(60.0, 25.0, [])
	var mesh := importer.get_mesh()
	mesh.set_meta("source_md5", FileAccess.get_md5(SOURCE))
	var result := ResourceSaver.save(mesh, OUTPUT, ResourceSaver.FLAG_COMPRESS)
	if result == OK:
		caster.optimize_indices_for_cache()
		var arrays := caster.commit_to_arrays()
		for channel in Mesh.ARRAY_MAX:
			if channel != Mesh.ARRAY_VERTEX and channel != Mesh.ARRAY_INDEX and channel != Mesh.ARRAY_NORMAL:
				arrays[channel] = null
		var depth := ImporterMesh.new()
		var two_sided := StandardMaterial3D.new()
		two_sided.cull_mode = BaseMaterial3D.CULL_DISABLED
		depth.add_surface(Mesh.PRIMITIVE_TRIANGLES, arrays, [], {}, two_sided)
		depth.generate_lods(60.0, 25.0, [])
		var shadow := depth.get_mesh()
		shadow.set_meta("source_md5", mesh.get_meta("source_md5"))
		result = ResourceSaver.save(shadow, SHADOW, ResourceSaver.FLAG_COMPRESS)
		print("Single shadow surface with %d LODs" % depth.get_surface_lod_count(0))
	print("Neon Cab bake: %d parts, %d surfaces, %d LODs on first surface, %s" %
			[parts.size(), mesh.get_surface_count(), importer.get_surface_lod_count(0), error_string(result)])
	source.free()
	root.get_node("AudioManager").free()
	for frame in 20:
		await process_frame
	var probe := preload("res://tests/harness/HarnessProbe.cs").new()
	probe.call("CollectManagedResources")
	probe.free()
	quit(result)
