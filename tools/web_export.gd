extends SceneTree

func _initialize():
    call_deferred("bake")

func bake():
    var exporter = load("res://tests/harness/WebBake.cs").new()
    root.add_child(exporter)
    var result = exporter.call("Bake")
    var probe = load("res://tests/harness/HarnessProbe.cs").new()
    probe.call("ReleaseAudioManagerResources")
    root.get_node("AudioManager").queue_free()
    exporter.queue_free()
    for i in 20:
        OS.delay_msec(8)
        await process_frame
    probe.call("CollectManagedResources")
    probe.free()
    quit(result)
