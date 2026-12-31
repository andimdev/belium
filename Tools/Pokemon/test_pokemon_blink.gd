extends SceneTree
## Prueba: pestañeo automático del nodo genérico PokemonView3D (Source/Pokemon/PokemonView3D.cs).
##   GODOT --headless --path . -s res://Tools/Pokemon/test_pokemon_blink.gd
## Por especie: si tiene pestañeo (pistas de párpados que se mueven), que cierre los párpados encima de la animación
## de reposo (comparado con una copia sin pestañeo), que salga solo y que no pestañee durante idle.

const SPECIES := ["pm0001", "pm0002", "pm0003", "pm0004", "pm0005", "pm0006", "pm0007", "pm0008", "pm0009", "pm0147", "pm0148", "pm0149", "pm0150", "pm0350", "pm0376", "pm0407", "pm0442", "pm0443", "pm0444", "pm0445", "pm0448", "pm0468", "pm0175", "pm0176", "pm0401", "pm0403", "pm0404", "pm0405", "pm0406", "pm0315", "pm0349", "pm0487", "pm0003_51", "pm0006_51", "pm0006_52", "pm0009_51", "pm0149_51", "pm0150_51", "pm0150_52"]
var _ok := 0
var _fail := 0


func _initialize() -> void:
	_run.call_deferred()
	create_timer(240.0).timeout.connect(func():
		print("Pestañeo: tiempo agotado")
		quit(2))


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _make(world: Node3D, species: String) -> Node3D:
	var view := (load("res://Source/Pokemon/PokemonView3D.cs") as CSharpScript).new() as Node3D
	view.set(&"LoadInBackground", false)
	view.set(&"AutoBlink", false)
	world.add_child(view)
	view.set(&"SpeciesId", species)
	return view


func _bones(view: Node3D) -> Array:
	var player := view.find_child("BlinkPlayer", true, false) as AnimationPlayer
	if player == null:
		return []
	var anim := player.get_animation(&"blink")
	var out := []
	for i in anim.get_track_count():
		var path := anim.track_get_path(i)
		if path.get_subname_count() > 0:
			out.append(str(path.get_subname(0)))
	return out


func _visible_skeleton(view: Node3D) -> Skeleton3D:
	for sk in view.find_children("*", "Skeleton3D", true, false):
		if (sk as Skeleton3D).is_visible_in_tree():
			return sk
	return null


func _max_diff(a: Node3D, b: Node3D, bones: Array) -> float:
	var sa := _visible_skeleton(a)
	var sb := _visible_skeleton(b)
	if sa == null or sb == null:
		return 0.0
	var best := 0.0
	for name in bones:
		var ia := sa.find_bone(name)
		var ib := sb.find_bone(name)
		if ia < 0 or ib < 0:
			continue
		var qa := sa.get_bone_pose_rotation(ia)
		var qb := sb.get_bone_pose_rotation(ib)
		best = maxf(best, rad_to_deg(qa.angle_to(qb)))
		best = maxf(best, (sa.get_bone_pose_position(ia) - sb.get_bone_pose_position(ib)).length() * 100.0)
	return best


func _run() -> void:
	var world := Node3D.new()
	root.add_child(world)
	var summary := []
	for species in SPECIES:
		if not ResourceLoader.exists("res://Resources/Pokemon/species/%s.json" % species):
			continue
		var a := _make(world, species)
		var b := _make(world, species)
		await process_frame
		await process_frame
		if a.get(&"Model") == null:
			print("  %s: sin modelo" % species)
			a.queue_free()
			b.queue_free()
			continue
		var can := bool(a.get(&"CanBlink"))
		var tracks := int(a.get(&"BlinkTrackCount"))
		var bones := _bones(a)
		if not can:
			summary.append("%s sin pestañeo" % species)
			print("  %s: no tiene pestañeo utilizable" % species)
			a.queue_free()
			b.queue_free()
			continue
		# Mismo punto de la animación de reposo en las dos copias.
		var pa := a.get(&"Animations") as AnimationPlayer
		var pb := b.get(&"Animations") as AnimationPlayer
		pb.seek(pa.current_animation_position, true)
		_check(bool(a.call(&"Blink")), "%s: Blink() empieza" % species)
		var peak := 0.0
		var t0 := Time.get_ticks_msec()
		while Time.get_ticks_msec() - t0 < 900:
			await process_frame
			pb.seek(pa.current_animation_position, true)
			await process_frame
			peak = maxf(peak, _max_diff(a, b, bones))
		print("  %s: %d pistas de pestañeo %s, cambio máx. %.1f" % [species, tracks, bones.slice(0, 4), peak])
		_check(peak > 2.0, "%s: los párpados se mueven encima del reposo (%.1f)" % [species, peak])
		_check(not bool(a.get(&"IsBlinking")), "%s: el pestañeo termina" % species)
		summary.append("%s %d pistas" % [species, tracks])

		# Automático: con intervalo corto sale solo.
		a.set(&"BlinkIntervalMin", 0.4)
		a.set(&"BlinkIntervalMax", 0.6)
		a.set(&"AutoBlink", true)
		var before := int(a.get(&"BlinkCount"))
		a.call(&"Blink")	# reinicia el contador con el intervalo nuevo
		await create_timer(2.5).timeout
		_check(int(a.get(&"BlinkCount")) >= before + 3, "%s: pestañea solo (%d)" % [species, int(a.get(&"BlinkCount")) - before])

		# En idle no pestañea y el contador vuelve a empezar.
		if bool(a.call(&"HasAction", "idle_1")):
			a.call(&"PlayAction", "idle_1")
			var during := int(a.get(&"BlinkCount"))
			await create_timer(1.5).timeout
			if str(a.get(&"CurrentAction")) == "idle_1":
				_check(int(a.get(&"BlinkCount")) == during, "%s: no pestañea durante idle" % species)
				_check(float(a.get(&"BlinkCountdown")) >= 0.39, "%s: el contador se reinicia en idle" % species)
		a.queue_free()
		b.queue_free()
		await process_frame
	print("  resumen: ", summary)
	_check(summary.size() > 0, "hay especies probadas")
	world.queue_free()
	await process_frame
	print("Pestañeo: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
