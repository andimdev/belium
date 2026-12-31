extends SceneTree
## Prueba: Dragonite (pm0149) listo para el seguidor genérico (Source/Pokemon/Overworld/PokemonFollower3D.cs).
##   GODOT --headless --path . -s res://Tools/Pokemon/test_follower_dragonite.gd
## Siempre con una copia de la partida en user://_test_dragonite, con Dragonite (uid c0149001) en el último puesto del equipo; se borra al
## final y la partida del jugador no se toca (los dos sexos usan el mismo modelo). Comprueba modelo, clips de cada rol, que los pies apoyen sin hundirse, flotar ni estirarse, velocidad de caminar, que siga al
## jugador, los párpados (pestañeo, dormir) y los colores. Descanso y sueño: test_follower_rest.gd -- --only pm0149.

const Measure := preload("res://Tools/Pokemon/measure_follower_reach.gd")
const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const DRAGONITE := "c0149001"
const FOLDER := "res://Resources/Pokemon/3D/pm0149"
const MAX_HP := 119	# base 91, IV 31, EV 0, nivel 35 (PokemonStatCalculator)
const MOVES := ["dragon_tail", "agility", "slam", "aqua_tail"]
const GROUND_CLIPS := [
	"defaultwait01_loop", "defaultidle01", "turn_l090", "turn_r090", "walk01_loop", "run01_loop", "jumpup01_start", "jumpup01_loop", "jumpdown01_start", "jumpdown01_loop", "land02", "rest01_start", "rest01_loop", "rest01_end", "sleep01_start", "sleep01_loop", "sleep01_end", "eat01_start", "eat01_loop", "eat01_end", "eat02_start", "eat02_loop", "eat02_end", "roar01", "refresh01", "glad01", "notice01", "hate01",
]
const AIR_CLIPS := [	# solo existen volando (20xxx y 28xxx)
	"20000_defaultwait01_loop", "battlewait01_loop", "defaultidle02", "stepout01_start", "stepout01", "stepout01_end", "attack01", "attack02", "rangeattack01", "rangeattack02_start", "rangeattack02_loop", "rangeattack02_end", "damage01", "damage02", "stun01_start", "stun01_loop", "stun01_end", "down01_start", "down01_loop", "down01_end", "eye01", "mouth01",
]
var _ok := 0
var _max_drift := 0.0
var TEST_DIR := "user://_test_dragonite"
var _real_dir := ""
var _fail := 0


func _initialize() -> void:
	_run.call_deferred()
	create_timer(120.0).timeout.connect(func():
		print("Dragonite seguidor: tiempo agotado")
		quit(2))


## Distancia horizontal entre el seguidor y el hueso raíz (origin) del esqueleto visible.
func _sample_drift(follower: Node3D, view: Node3D) -> void:
	for sk in view.find_children("*", "Skeleton3D", true, false):
		var skeleton := sk as Skeleton3D
		if not skeleton.is_visible_in_tree():
			continue
		var bone := skeleton.find_bone("Origin")
		if bone < 0:
			bone = skeleton.find_bone("origin")
		if bone < 0:
			return
		var p := skeleton.global_transform * skeleton.get_bone_global_pose(bone).origin
		var d := Vector2(p.x - follower.global_position.x, p.z - follower.global_position.z).length()
		_max_drift = maxf(_max_drift, d)
		return


## Carga una copia de la partida con él en el último puesto del equipo; si no está en una caja, lo crea a partir de otro Pokémon.
func _ensure_in_party(partida: Node) -> void:
	var json_path := TEST_DIR + "/partida.json"
	var error := str(partida.call(&"ConvertDatToJson", partida.call(&"GetDatPath"), json_path))
	_check(error.is_empty(), "copia de la partida (%s)" % error)
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(json_path))
	var party: Array = data["character"]["party"]
	var slot := 0 if str(party[-1].get("uid", "")) == str(partida.call(&"GetFollower")) else party.size() - 1	# no quitar al seguidor
	var found := false
	for i in party.size():
		if str(party[i].get("uid", "")) == DRAGONITE:
			slot = i
			found = true
	for box in data["character"]["boxes"]:
		var slots: Array = box["slots"]
		for i in slots.size():
			if slots[i] is Dictionary and str(slots[i].get("uid", "")) == DRAGONITE:
				var last: Variant = party[slot]
				party[slot] = slots[i]
				slots[i] = last
				found = true
	if not found:
		var dragonite: Dictionary = (party[slot] as Dictionary).duplicate(true)
		dragonite.merge({"uid": DRAGONITE, "species": "pm0149", "form": 0, "shiny": false, "level": 35, "exp": 53593, "hp": MAX_HP, "ability": "inner_focus", "held_item": "", "nature": "jolly", "nickname": "", "status": "",
			"ivs": [31, 31, 31, 31, 31, 31], "evs": [0, 0, 0, 0, 0, 0],
			"moves": MOVES.map(func(id: String) -> Dictionary: return {"id": id, "pp": {"agility": 30, "slam": 20}.get(id, 10), "pp_ups": 0})}, true)
		party[slot] = dragonite
	party[slot]["gender"] = "m"
	# JSON.parse_string da decimales a los enteros (35.0) y la partida los exige enteros.
	var integers := RegEx.create_from_string("(-?\\d+)\\.0(?=[,\\s}\\]])")
	var file := FileAccess.open(json_path, FileAccess.WRITE)
	file.store_string(integers.sub(JSON.stringify(data, "  "), "$1", true))
	file.close()
	error = str(partida.call(&"ConvertJsonToDat", json_path, TEST_DIR + "/partida.dat"))
	_check(error.is_empty(), "copia con Dragonite en el equipo (%s)" % error)
	partida.call(&"SetSaveDirectory", TEST_DIR)
	partida.call(&"LoadOrCreate")
	print("  copia de la partida con Dragonite")


func _skeleton(view: Node3D) -> Skeleton3D:
	for sk: Skeleton3D in view.find_children("*", "Skeleton3D", true, false):
		if sk.is_visible_in_tree():
			return sk
	return null


## El punto más bajo de la malla en un clip, en metros desde el suelo (negativo = se hunde).
## Con `gap`, el momento en que más lejos queda del suelo.
func _lowest(view: Node3D, clip: String, gap := false) -> float:
	var anims := view.get(&"Animations") as AnimationPlayer
	var skeleton := _skeleton(view)
	var parts: Array = Measure._parts(view)
	var before := str(anims.current_animation)
	var low := INF
	var high := -INF
	anims.play(clip, 0.0)
	for k in 13:
		anims.seek(anims.get_animation(clip).length * k / 12.0, true)
		skeleton.force_update_all_bone_transforms()
		var now := INF
		for points in Measure._points(parts):
			for p: Vector3 in points:
				now = minf(now, p.y)
		low = minf(low, now)
		high = maxf(high, now)
	if not before.is_empty():
		anims.play(before, 0.0)
	return high if gap else low


## Cuánto se alejan los huesos del cuerpo del hueso cintura en un clip, frente a la pose de reposo (1 = igual; Docs/pokemon_3d.md, Inherit Scale).
func _stretch(view: Node3D, clip: String) -> float:
	var anims := view.get(&"Animations") as AnimationPlayer
	var skeleton := _skeleton(view)
	var waist := skeleton.find_bone("waist")
	var size := 0.0
	for i in skeleton.get_bone_count():
		size = maxf(size, skeleton.get_bone_global_rest(i).origin.distance_to(skeleton.get_bone_global_rest(waist).origin))
	var before := str(anims.current_animation)
	var worst := 0.0
	anims.play(clip, 0.0)
	for k in 21:
		anims.seek(anims.get_animation(clip).length * k / 20.0, true)
		for i in skeleton.get_bone_count():
			if skeleton.get_bone_name(i).begins_with("tail") or skeleton.get_bone_name(i).contains("wing_") or skeleton.get_bone_name(i) == "head":
				worst = maxf(worst, skeleton.get_bone_global_pose(i).origin.distance_to(skeleton.get_bone_global_pose(waist).origin))
	if not before.is_empty():
		anims.play(before, 0.0)
	return worst / size


## Ni la cabeza, ni las alas, ni las antenas, ni la punta de la cola a escala 0 (le pasó a Bidoof con el hocico).
func _has_snout(view: Node3D, clip: String) -> bool:
	var anims := view.get(&"Animations") as AnimationPlayer
	var skeleton := _skeleton(view)
	var before := str(anims.current_animation)
	var ok := true
	anims.play(clip, 0.0)
	for k in 5:
		anims.seek(anims.get_animation(clip).length * k / 4.0, true)
		for bone in ["head", "jaw", "left_wing_03", "right_wing_03", "left_feeler_02", "right_feeler_02", "tail_06"]:
			var s := skeleton.get_bone_global_pose(skeleton.find_bone(bone)).basis.get_scale()
			ok = ok and minf(s.x, minf(s.y, s.z)) > 0.3
	if not before.is_empty():
		anims.play(before, 0.0)
	return ok


## Borra la copia y vuelve a la partida real.
func _restore_save() -> void:
	var partida := root.get_node_or_null(^"Partida")
	if partida == null or _real_dir.is_empty() or str(partida.call(&"GetSaveDirectory")) == _real_dir:
		return
	partida.call(&"DeleteSaveFiles")
	DirAccess.remove_absolute(ProjectSettings.globalize_path(TEST_DIR))
	partida.call(&"SetSaveDirectory", _real_dir)
	partida.call(&"LoadOrCreate")


## Dos mallas, cuerpo y ojos; ninguna oculta.
func _check_materials(view: Node3D) -> void:
	var meshes := 0
	var names := []
	for mi: MeshInstance3D in view.find_children("*", "MeshInstance3D", true, false):
		if not mi.is_visible_in_tree():
			continue
		meshes += 1
		for s in mi.mesh.get_surface_count():
			var mat := mi.get_active_material(s) as ShaderMaterial
			_check(mat != null and mat.shader.resource_path.ends_with("pokemon_layered.gdshader"), "%s superficie %d usa el shader por capas" % [mi.name, s])
			if mat == null:
				continue
			if not mat.resource_name in names:
				names.append(mat.resource_name)
			var texture := mat.get_shader_parameter(&"albedo_texture") as Texture2D
			if texture != null:
				_check(texture.resource_path.begins_with(FOLDER + "/textures/"), "%s usa la textura de su carpeta" % mat.resource_name)
	names.sort()
	_check(meshes == 2, "cuerpo y ojos (%d)" % meshes)
	_check(names == ["body_a", "body_b", "l_eye", "r_eye"], "sus materiales (%s)" % [names])


## Los colores van pintados en la textura (retouch_shiny.py, pm0149_paint): naranja, crema y alas verde azulado; en el shiny, verde, crema y alas moradas.
func _check_colors() -> void:
	var view := (load("res://Source/Pokemon/PokemonView3D.cs") as Script).new() as Node3D
	view.set(&"LoadInBackground", false)
	root.add_child(view)
	for shiny: bool in [false, true]:
		view.set(&"Shiny", shiny)
		view.call(&"ShowSpecies", "pm0149", 0)
		await process_frame
		_check(bool(view.get(&"IsShinyApplied")) == shiny, "shiny %s aplicado" % shiny)
		for mi: MeshInstance3D in view.find_children("*", "MeshInstance3D", true, false):
			if not mi.is_visible_in_tree():
				continue
			for s in mi.mesh.get_surface_count():
				var mat := mi.get_active_material(s) as ShaderMaterial
				if "_eye" in mat.resource_name:
					var white := mat.get_shader_parameter(&"layer1_color") as Color
					var iris := mat.get_shader_parameter(&"layer3_color") as Color
					var pupil := mat.get_shader_parameter(&"layer4_color") as Color
					_check(white.v > 0.85 and white.s < 0.1 and pupil.v < 0.1 and iris.v > 2.0 * pupil.v and iris.b < iris.g, "%s: blanco, iris oliva y pupila negra (%s, %s, %s)" % [mat.resource_name, white, iris, pupil])
					continue
				var texture := mat.get_shader_parameter(&"albedo_texture") as Texture2D
				_check(("/shiny/" in texture.resource_path) == shiny, "%s: su textura (%s)" % [mat.resource_name, texture.resource_path])
				var image := texture.get_image()
				image.decompress()
				var at := func(u: float, v: float) -> Color: return image.get_pixel(int(u * image.get_width()), int(v * image.get_height()))
				var body := func(c: Color) -> bool: return (c.g > 1.3 * c.r and c.g > 1.3 * c.b) if shiny else (c.r > 1.35 * c.g and c.g > 1.7 * c.b)
				var skin := [["cabeza", 0.2, 0.08], ["ala por fuera", 0.13, 0.83], ["brazo", 0.28, 0.72], ["muslo", 0.1, 0.3]] if mat.resource_name == "body_b" else [["lomo", 0.36, 0.85], ["cuello", 0.08, 0.3], ["pie", 0.09, 0.82]]
				for spot: Array in skin:
					var c: Color = at.call(spot[1], spot[2])
					_check(body.call(c), "%s: naranja, verde en el shiny (%s)" % [spot[0], c])
				if mat.resource_name == "body_b":
					for spot: Array in [["membrana", 0.36, 0.57], ["la otra membrana", 0.64, 0.57]]:
						var c: Color = at.call(spot[1], spot[2])
						_check((c.r > 2.0 * c.g and c.b > 2.0 * c.g) if shiny else (c.g > 2.0 * c.r and c.b > 0.75 * c.g), "%s: verde azulado, morada en el shiny (%s)" % [spot[0], c])
					continue
				for spot: Array in [["vientre", 0.5, 0.2], ["vientre abajo", 0.5, 0.42], ["cola por debajo", 0.25, 0.8], ["antena", 0.035, 0.55]]:
					var c: Color = at.call(spot[1], spot[2])
					_check(c.v > 0.5 and c.r > c.g and c.g > 1.2 * c.b and c.r < 1.25 * c.g, "%s: crema (%s)" % [spot[0], c])
				for spot: Array in [["garra", 0.28, 0.115], ["garra de la mano", 0.45, 0.96]]:
					var c: Color = at.call(spot[1], spot[2])
					_check(c.v > 0.6 and c.s < 0.2, "%s: blanca (%s)" % [spot[0], c])
	view.queue_free()
	await process_frame


## Los párpados son huesos: se cierran al pestañear, al dormir y al debilitarse, y se abren al volver al reposo.
func _check_eyes() -> void:
	var view := (load("res://Source/Pokemon/PokemonView3D.cs") as Script).new() as Node3D
	view.set(&"LoadInBackground", false)
	view.set(&"AutoBlink", false)
	root.add_child(view)
	view.call(&"ShowSpecies", "pm0149", 0)
	await process_frame
	await process_frame
	_check(bool(view.get(&"CanBlink")), "puede pestañear")
	var skeleton := _skeleton(view)
	var lid := skeleton.find_bone("left_upper_eyelid_01")
	var open := skeleton.get_bone_pose_rotation(lid)
	for step: Array in [["", 0.6, true, false], ["sleep", 2.5, true, true], ["wait", 0.6, false, false], ["faint", 2.8, true, true], ["wait", 0.6, false, false]]:
		if step[0] == "":
			view.call(&"Blink")
		else:
			view.call(&"PlayAction", step[0])
		var most := 0.0
		var end := Time.get_ticks_msec() + int(step[1] * 1000.0)
		while Time.get_ticks_msec() < end:
			await process_frame
			most = maxf(most, rad_to_deg(open.angle_to(skeleton.get_bone_pose_rotation(lid))))
		var now := rad_to_deg(open.angle_to(skeleton.get_bone_pose_rotation(lid)))
		var name: String = "pestañeo" if step[0] == "" else step[0]
		_check(not step[2] or most > 40.0, "%s: cierra los ojos (%.0f°)" % [name, most])
		_check((now > 40.0) == step[3] and (now < 3.0) != step[3], "%s: acaba con los ojos %s (%.0f°)" % [name, "cerrados" if step[3] else "abiertos", now])
	view.queue_free()
	await process_frame


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _run() -> void:
	var partida := root.get_node_or_null(^"Partida")
	_check(partida != null, "autoload Partida")
	if partida == null:
		_finish()
		return
	var original := str(partida.call(&"GetFollower"))
	_real_dir = str(partida.call(&"GetSaveDirectory"))
	_ensure_in_party(partida)
	var in_party := false
	for p in partida.call(&"GetPartySummary"):
		if str((p as Dictionary).get("uid", "")) == DRAGONITE:
			in_party = true
	_check(in_party, "Dragonite (%s) está en el equipo" % DRAGONITE)
	for p in partida.call(&"GetPartySummary"):
		if str(p["uid"]) == DRAGONITE:
			_check(int(p["hp"]) == MAX_HP and int(p["level"]) == 35, "nivel 35 con %d PS (%s)" % [MAX_HP, p["hp"]])
			_check(Array(p["moves"]) == MOVES, "sus movimientos (%s)" % [p["moves"]])
	print("  seguidor guardado: ", original)
	partida.call(&"SetSpeciesFlying", "pm0149", false)	# por tierra, elija lo que elija la partida (solo en memoria)
	_check(bool(partida.call(&"SetFollower", DRAGONITE)), "Dragonite puede ser seguidor")

	var world := Node3D.new()
	root.add_child(world)
	var camera := Camera3D.new()
	world.add_child(camera)
	camera.position = Vector3(0, 8, 8)
	camera.look_at(Vector3.ZERO)
	var player := (load(PLAYER_SCENE) as PackedScene).instantiate() as Node3D
	world.add_child(player)
	await process_frame
	var follower := player.get_node_or_null(^"PokemonFollower") as Node3D
	_check(follower != null, "player_3d.tscn tiene PokemonFollower")
	if follower == null:
		_finish()
		return
	for i in 900:
		if bool(follower.get(&"IsActive")) and not bool(follower.get(&"IsSummoning")):
			break
		await process_frame
	_check(bool(follower.get(&"IsActive")), "Dragonite aparece")
	var view := follower.get(&"View") as Node3D
	_check(str(view.get(&"SpeciesId")) == "pm0149", "el modelo es pm0149 (%s)" % view.get(&"SpeciesId"))
	var anims := view.get(&"Animations") as AnimationPlayer
	var count := anims.get_animation_list().size() if anims else 0
	print("  clips en el modelo: ", count)
	_check(count == 62, "el glb trae todas las animaciones (%d)" % count)
	_check_materials(view)
	var prefix := "pm0149_00_00_"
	for clip in GROUND_CLIPS:
		var found := str(view.call(&"FindClip", clip))
		_check(found.begins_with(prefix) and found.begins_with(prefix + "00"), "%s: clip de tierra (%s)" % [clip, found])
		if found.is_empty():
			continue
		_check(_stretch(view, found) < 1.6, "%s: ningún hueso se estira (%.2f)" % [clip, _stretch(view, found)])
		var low := _lowest(view, found)
		_check(low > (-0.11 if clip.begins_with("rest") or clip.begins_with("sleep") else -0.055), "%s: no se hunde en el suelo (%.3f m)" % [clip, low])	# sentado se apoya hasta 10 cm bajo el suelo, como en Blender
		_check(_has_snout(view, found), "%s: conserva cabeza, alas, antenas y cola" % clip)
	for clip in AIR_CLIPS:
		var found := str(view.call(&"FindClip", clip))
		_check(found.begins_with(prefix + "2"), "%s: clip de vuelo (%s)" % [clip, found])
		_check(_stretch(view, found) < 1.6, "%s: ningún hueso se estira (%.2f)" % [clip, _stretch(view, found)])
		_check(_has_snout(view, found), "%s: conserva cabeza, alas, antenas y cola" % clip)
	# En tierra algún pie toca siempre el suelo; al correr da pequeños saltos.
	for clip in ["defaultwait01_loop", "walk01_loop", "run01_loop", "sleep01_loop"]:
		var gap := _lowest(view, str(view.call(&"FindClip", clip)), true)
		_check(gap < 0.03, "%s: no flota (%.3f m)" % [clip, gap])
	for clip in ["defaultwait01_loop", "walk01_loop", "run01_loop", "jumpup01_loop", "jumpdown01_loop", "sleep01_loop", "eat01_loop"]:
		_check(anims.get_animation(str(view.call(&"FindClip", clip))).loop_mode != Animation.LOOP_NONE, "%s en bucle" % clip)
	var walk_speed := float(follower.get(&"WalkClipSpeed"))
	var run_speed := float(follower.get(&"RunClipSpeed"))
	print("  velocidad de clip: caminar %.2f m/s, correr %.2f m/s; reposo %d casillas, caminando %.1f" % [walk_speed, run_speed, int(follower.get(&"RestCellsBehind")), float(follower.get(&"WalkCellsBehind"))])
	print("  caja ", follower.get(&"BodyBoxSize"))
	_check(absf(walk_speed - 1.19) < 0.02 and absf(run_speed - 3.9) < 0.05, "1,19 y 3,90 m/s, como en la ficha")
	_check(absf(anims.get_animation(str(view.call(&"FindClip", "turn_l090"))).length - 1.0) < 0.05, "turn_l090 dura 1 s (60 fps)")
	var cry := (follower.get_node(^"Cry") as AudioStreamPlayer).stream
	_check(cry != null and cry.resource_path.ends_with("/pm0149.ogg"), "usa su grito (%s)" % (cry.resource_path if cry else "ninguno"))
	_check(walk_speed > 0.1 and run_speed > walk_speed, "velocidades de caminar y correr")
	_check(int(follower.get(&"RestCellsBehind")) >= 1, "distancia de reposo")

	var start := follower.global_position
	var seen := {}
	Input.action_press(&"move_right")
	var end := Time.get_ticks_msec() + 1500
	while Time.get_ticks_msec() < end:
		await process_frame
		seen[str(view.get(&"CurrentAction"))] = true
		_sample_drift(follower, view)
	var ahead := (player.global_position - follower.global_position).normalized()
	_check(ahead.x > 0.9, "va detrás del jugador (%s)" % ahead)
	_check((view.global_basis.z.normalized()).x > 0.9, "mira hacia donde va el jugador (%s)" % view.global_basis.z.normalized())
	Input.action_release(&"move_right")
	# Girar caminando: el giro turn_* se mezcla encima de walk.
	var blended := false
	Input.action_press(&"move_up")
	end = Time.get_ticks_msec() + 3000
	while Time.get_ticks_msec() < end:
		await process_frame
		seen[str(view.get(&"CurrentAction"))] = true
		_sample_drift(follower, view)
		if bool(follower.get(&"IsTurnBlended")) and "turn" in str(view.get(&"OverlayClip")):
			blended = true
	Input.action_release(&"move_up")
	await create_timer(1.5).timeout
	_check(_max_drift < 0.35, "el modelo no se adelanta: el hueso raíz queda sobre el seguidor (máx. %.2f m)" % _max_drift)
	print("  acciones vistas: ", seen.keys())
	_check(seen.has("walk"), "camina con su clip de caminar")
	_check(follower.global_position.distance_to(start) > 1.0, "sigue al jugador")
	_check(absf(float(follower.get(&"CurrentCellsBehind")) - float(follower.get(&"RestCellsBehind"))) < 0.15, "vuelve a su distancia de reposo")

	await _check_eyes()
	await _check_colors()
	partida.call(&"SetFollower", original)
	_check(str(partida.call(&"GetFollower")) == original, "seguidor original restaurado (sin guardar)")
	world.queue_free()
	await process_frame
	_finish()


func _finish() -> void:
	_restore_save()
	print("Dragonite seguidor: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
