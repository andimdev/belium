extends SceneTree
## Prueba: Milotic (pm0350) reexportado a 60 fps: duración real de los clips y 60 claves por segundo en Godot.
##   GODOT --headless --path . -s res://Tools/Pokemon/test_milotic_60fps.gd

const VIEW_SCRIPT := "res://Source/Pokemon/PokemonView3D.cs"
var _ok := 0
var _fail := 0


func _initialize() -> void:
	_run.call_deferred()
	create_timer(90.0).timeout.connect(func():
		print("Milotic 60 fps: tiempo agotado")
		quit(2))


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


## Claves por segundo de la pista con más claves del clip.
func _keys_per_second(anim: Animation) -> float:
	var most := 0
	for t in anim.get_track_count():
		most = maxi(most, anim.track_get_key_count(t))
	return (most - 1) / anim.length if anim.length > 0 else 0.0


func _run() -> void:
	var view := (load(VIEW_SCRIPT) as Script).new() as Node3D
	root.add_child(view)
	view.set(&"SpeciesId", "pm0350")
	for i in 900:
		if view.get(&"Model") != null and not bool(view.get(&"IsLoading")):
			break
		await process_frame
	_check(view.get(&"Model") != null, "carga pm0350.glb")
	var anims := view.get(&"Animations") as AnimationPlayer
	var count := anims.get_animation_list().size() if anims else 0
	print("  clips: ", count)
	_check(count >= 150, "trae los 150 clips (%d)" % count)
	for pair in [["turn_l090", 61.0, true], ["walk01_loop", 81.0, true], ["defaultwait01_loop", 129.0, false], ["roar01", 141.0, true]]:
		var clip := str(view.call(&"FindClip", pair[0]))
		var anim := anims.get_animation(clip)
		var expected: float = pair[1] / 60.0
		var kps := _keys_per_second(anim)
		print("  %s: %.2f s (esperado %.2f), %.0f claves/s" % [pair[0], anim.length, expected, kps])
		_check(absf(anim.length - expected) < 0.05, "%s dura lo que en el juego original (%.2f s)" % [pair[0], anim.length])
		# El optimizador de importación de Godot quita claves que se pueden interpolar sin error visible
		# (en clips lentos como el reposo); en los rápidos deben quedar las 60 por segundo.
		if pair[2]:
			_check(kps > 55.0, "%s a 60 claves por segundo (%.0f)" % [pair[0], kps])
	_check(anims.get_animation(str(view.call(&"FindClip", "walk01_loop"))).loop_mode != Animation.LOOP_NONE, "walk en bucle")
	_check(bool(view.call(&"PlayAction", "walk")), "reproduce walk")
	view.queue_free()
	await process_frame
	print("Milotic 60 fps: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
