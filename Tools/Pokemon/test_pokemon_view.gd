extends SceneTree
## Prueba headless de PokemonView3D (Source/Pokemon/PokemonView3D.cs):
##   Godot_v4.7.2-stable_mono_win64_console.exe --headless --path . -s res://Tools/Pokemon/test_pokemon_view.gd
## Carga todos los glb de Resources/Pokemon/3D, comprueba variantes y clips de Milotic y una ruta inválida.

const VIEW := preload("res://Source/Pokemon/PokemonView3D.cs")
var _ok := 0
var _fail := 0

func _initialize() -> void:
	_run.call_deferred()
	# Si algo se corta a medias, no quedar colgado.
	create_timer(300.0).timeout.connect(func():
		print("PokemonView3D: tiempo agotado (la prueba no terminó)")
		quit(2))

func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)

func _make(path: String, background := true) -> Node3D:
	var v: Node3D = VIEW.new()
	v.set("LoadInBackground", background)
	v.set("ModelPath", path)
	root.add_child(v)
	return v

func _wait_loaded(v: Node3D, max_frames := 2000) -> bool:
	for i in max_frames:
		if v.get("Model") != null:
			return true
		if not v.get("IsLoading"):
			return v.get("Model") != null
		await process_frame
	return false

func _skeletons(n: Node, out: Array) -> void:
	for c in n.get_children():
		if c is Skeleton3D:
			out.append(c)
		_skeletons(c, out)

func _run() -> void:
	# 1. Todos los glb.
	var dir := DirAccess.open("res://Resources/Pokemon/3D")
	for species in dir.get_directories():
		var sd := DirAccess.open("res://Resources/Pokemon/3D/" + species)
		for f in sd.get_files():
			if not f.ends_with(".glb"):
				continue
			var path := "res://Resources/Pokemon/3D/%s/%s" % [species, f]
			var t := Time.get_ticks_msec()
			var v := _make(path)
			var loading_at_start: bool = v.get("IsLoading")
			var loaded: bool = await _wait_loaded(v)
			_check(loaded, "carga " + path)
			if loaded:
				var sk := []
				_skeletons(v.get("Model"), sk)
				var visible := sk.filter(func(s): return s.visible).size()
				var clips: PackedStringArray = v.call("GetClipNames")
				print("%s: %d ms, en segundo plano=%s, esqueletos=%d (visibles %d), clips=%d, reproduciendo=%s" % [
					f, Time.get_ticks_msec() - t, loading_at_start, sk.size(), visible, clips.size(),
					v.get("Animations").current_animation if v.get("Animations") else "-"])
				_check(sk.size() <= 1 or visible == 1, "una sola variante visible en " + f)
			v.queue_free()
			await process_frame

	# 2. Milotic a fondo.
	var m := _make("res://Resources/Pokemon/3D/pm0350/pm0350.glb")
	_check(await _wait_loaded(m), "Milotic carga")
	var clips: PackedStringArray = m.call("GetClipNames")
	_check(clips.size() == 150, "Milotic trae 150 clips (trae %d)" % clips.size())
	print("ejemplo de nombre de clip: ", clips[0] if clips.size() else "-")
	var ap: AnimationPlayer = m.get("Animations")
	_check(ap.current_animation.contains("pm0350_00_00_00000_defaultwait01_loop"), "autoplay reposo variante 0: " + ap.current_animation)
	_check(ap.get_animation(ap.current_animation).loop_mode == Animation.LOOP_LINEAR, "_loop en bucle")
	_check(m.call("FindClip", "walk01_loop").contains("pm0350_00_00_00030"), "walk variante 0 → " + m.call("FindClip", "walk01_loop"))
	_check(m.call("FindClip", "10030_walk01_loop").contains("pm0350_00_00_10030"), "walk juego 10xxx")
	_check(m.call("FindClip", "no_existe") == "", "clip inexistente da vacío")
	_check(not m.call("PlayClip", "no_existe"), "PlayClip inexistente da false")
	var len: float = m.call("GetClipLength", "roar01")
	print("roar01 dura %.3f s" % len)
	_check(len > 1.0, "duración de roar01")
	_check(ap.get_animation(m.call("FindClip", "roar01")).loop_mode == Animation.LOOP_NONE, "roar01 sin bucle")

	m.set("VariantIndex", 1)
	var sk := []
	_skeletons(m.get("Model"), sk)
	sk.sort_custom(func(a, b): return String(a.name) < String(b.name))
	print("esqueletos: ", sk.map(func(s): return "%s/%s visible=%s" % [s.get_parent().name, s.name, s.visible]))
	_check(sk.size() == 2 and not sk[0].visible and sk[1].visible, "variante 1 visible")
	_check(ap.current_animation.contains("pm0350_01_00_00000_defaultwait01_loop"), "al cambiar variante sigue el reposo de la 1: " + ap.current_animation)
	_check(m.call("FindClip", "walk01_loop").contains("pm0350_01_00_00030"), "walk variante 1")

	var finished := []
	m.connect("ClipFinished", func(c): finished.append(c))
	m.set("AnimationSpeed", 4.0)
	_check(m.call("PlayClipBlended", "damage01", 0.0), "PlayClip damage01")
	for i in 600:
		if finished.size() > 0:
			break
		await process_frame
	_check(finished.size() == 1 and String(finished[0]).contains("damage01"), "ClipFinished de damage01: %s" % [finished])

	# 3. Segunda instancia: sale de la caché al momento.
	var m2 := _make("res://Resources/Pokemon/3D/pm0350/pm0350.glb")
	_check(m2.get("Model") != null and not m2.get("IsLoading"), "segunda instancia desde la caché sin esperar")
	var cur2: String = m2.get("Animations").current_animation
	_check(cur2 != "" and m2.get("Animations").get_animation(cur2) == ap.get_animation(cur2), "animaciones compartidas entre instancias")

	# 4. Cambiar de modelo en caliente y ruta inválida.
	m2.set("ModelPath", "res://Resources/Pokemon/3D/pm0407/pm0407.glb")
	_check(await _wait_loaded(m2), "cambio de modelo a pm0407")
	_check(m2.get_child_count() == 1, "un solo hijo tras cambiar de modelo (hay %d)" % m2.get_child_count())
	var failed := []
	var bad: Node3D = VIEW.new()
	bad.connect("ModelLoadFailed", func(p): failed.append(p))
	bad.set("ModelPath", "res://no/existe.glb")
	root.add_child(bad)
	await process_frame
	_check(failed.size() == 1 and bad.get("Model") == null, "ruta inválida emite ModelLoadFailed")

	# 5. Escena .tscn (Pokemon3D) también vale.
	var t := _make("res://Resources/Pokemon/3D/pm0350/pm0350.tscn", false)
	_check(t.get("Model") != null and t.get("Animations") != null, "carga pm0350.tscn al momento")

	# 6. Especie: species/pm0350.json y roles de visual.animations.
	var sp := _make("")
	var looping := []
	var done := []
	sp.connect("ActionLooping", func(r): looping.append(r))
	sp.connect("ActionFinished", func(r): done.append(r))
	sp.set("Gender", "female")
	sp.set("SpeciesId", "pm0350")
	_check(String(sp.get("ModelPath")).ends_with("pm0350/pm0350.glb"), "SpeciesId pone el modelo de la especie: " + String(sp.get("ModelPath")))
	_check(sp.get("VariantIndex") == 1, "Gender female → variante 1")
	_check(await _wait_loaded(sp), "carga por especie")
	var sap: AnimationPlayer = sp.get("Animations")
	_check(sp.get("CurrentAction") == "wait" and sap.current_animation.contains("pm0350_01_00_00000_defaultwait01_loop"), "autoplay del rol wait en la variante 1: " + sap.current_animation)
	_check(sp.call("HasAction", "sleep") and not sp.call("HasAction", "no_existe"), "HasAction")
	_check(not sp.call("PlayAction", "no_existe"), "rol inexistente da false")
	var species_json: Dictionary = JSON.parse_string(FileAccess.get_file_as_string("res://Resources/Pokemon/species/pm0350.json"))
	var anims: Dictionary = species_json["visual"]["animations"]
	for role in anims:
		var entry = anims[role]
		var names: Array = [entry] if entry is String else (entry as Dictionary).values()
		for n in names:
			_check(sp.call("FindClip", n) != "", "el clip «%s» del rol %s existe en el modelo" % [n, role])
	sp.set("AnimationSpeed", 4.0)

	# Rol por fases: start → loop (espera) → end → vuelve a wait.
	_check(sp.call("PlayActionBlended", "sleep", 0.0), "PlayAction sleep")
	_check(sap.current_animation.contains("sleep01_start") and sp.get("CurrentActionPhase") == "Start", "sleep empieza por start: " + sap.current_animation)
	for i in 900:
		if looping.size() > 0:
			break
		await process_frame
	_check(looping == ["sleep"] and sap.current_animation.contains("sleep01_loop"), "sleep llega a loop: %s %s" % [looping, sap.current_animation])
	for i in 120:
		await process_frame
	_check(sp.get("CurrentActionPhase") == "Loop" and done.is_empty(), "sigue en loop hasta EndAction")
	_check(sp.call("EndActionBlended", 0.0) and sap.current_animation.contains("sleep01_end"), "EndAction pasa a end: " + sap.current_animation)
	for i in 900:
		if done.size() > 0:
			break
		await process_frame
	_check(done == ["sleep"], "ActionFinished(sleep): %s" % [done])
	_check(sp.get("CurrentAction") == "wait" and sap.current_animation.contains("defaultwait01_loop"), "vuelve a wait: " + sap.current_animation)

	# Clip suelto sin bucle: termina solo y vuelve a wait.
	done.clear()
	_check(sp.call("PlayActionBlended", "damage", 0.0), "PlayAction damage")
	for i in 600:
		if done.size() > 0:
			break
		await process_frame
	_check(done == ["damage"] and sp.get("CurrentAction") == "wait", "damage termina y vuelve a wait: %s" % [done])

	# Sin loop: start → main → end seguidos.
	done.clear()
	var seen := {}
	sp.call("PlayActionBlended", "step_out", 0.0)
	for i in 900:
		seen[sp.get("CurrentActionPhase")] = true
		if done.size() > 0:
			break
		await process_frame
	_check(done == ["step_out"] and seen.has("Start") and seen.has("Main") and seen.has("End"), "step_out pasa por start, main y end: %s" % [seen.keys()])

	# Cambiar de sexo a mitad de un loop sigue el mismo rol en la otra variante.
	looping.clear()
	sp.call("PlayActionBlended", "range_charge", 0.0)
	for i in 900:
		if looping.size() > 0:
			break
		await process_frame
	sp.set("Gender", "male")
	_check(sap.current_animation.contains("pm0350_00_00_00461_rangeattack02_loop") and sp.get("CurrentActionPhase") == "Loop", "cambio de sexo en loop: " + sap.current_animation)
	sp.call("EndActionBlended", 0.0)
	_check(sap.current_animation.contains("pm0350_00_00_00462_rangeattack02_end"), "end en la variante nueva")

	# Rol pedido antes de que el modelo cargue.
	var early := _make("")
	early.set("SpeciesId", "pm0350")
	early.call("PlayAction", "walk")
	_check(await _wait_loaded(early), "carga early")
	_check(early.get("CurrentAction") == "walk", "rol pedido antes de cargar se aplica al cargar")

	print("\nPokemonView3D: %d bien, %d fallas" % [_ok, _fail])
	quit(1 if _fail > 0 else 0)
