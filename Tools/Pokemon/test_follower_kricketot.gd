extends SceneTree
## Prueba: Kricketot (pm0401) listo para el seguidor genérico (Source/Pokemon/Overworld/PokemonFollower3D.cs).
##   GODOT --headless --path . -s res://Tools/Pokemon/test_follower_kricketot.gd [-- --female]
## Siempre con una copia de la partida en user://_test_kricketot_<sexo>, con Kricketot (uid c0401001) en el último puesto del equipo; se borra al
## final y la partida del jugador no se toca. Con --female lo pone hembra: tiene su propio esqueleto, sus clips (_01_00_) y el collar más
## grande; la textura es la misma. Comprueba modelo, clips de cada rol, que no se hunda ni se estire, velocidad de caminar, que siga al
## jugador, los párpados (pestañeo, dormir), el collar de la hembra y los colores. Descanso y sueño: test_follower_rest.gd -- --only pm0401.

const Measure := preload("res://Tools/Pokemon/measure_follower_reach.gd")
const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const KRICKETOT := "c0401001"
const FOLDER := "res://Resources/Pokemon/3D/pm0401"
const MAX_HP := 81	# base 37, IV 31, EV 0, nivel 35 (PokemonStatCalculator)
const MOVES := ["bug_bite", "struggle_bug", "pound", "growl"]
const GROUND_CLIPS := [
	"defaultwait01_loop", "defaultidle01", "defaultidle02", "turn_l090", "turn_r090", "walk01_loop", "run01_loop", "stepout01_start", "stepout01", "stepout01_end", "jumpup01_start", "jumpup01_loop", "jumpdown01_start", "jumpdown01_loop", "land02", "rest01_start", "rest01_loop", "rest01_end", "sleep01_start", "sleep01_loop", "sleep01_end", "eat01_start", "eat01_loop", "eat01_end", "eat02_start", "eat02_loop", "eat02_end", "roar01", "refresh01", "attack01", "attack02", "rangeattack01", "rangeattack02_start", "rangeattack02_loop", "rangeattack02_end", "damage01", "damage02", "stun01_start", "stun01_loop", "stun01_end", "down01_start", "down01_loop", "down01_end", "glad01", "notice01", "hate01", "eye01",
]
var _ok := 0
var _max_drift := 0.0
var TEST_DIR := "user://_test_kricketot_m"
var _female := false
var _real_dir := ""
var _fail := 0


func _initialize() -> void:
	_female = "--female" in OS.get_cmdline_user_args()
	if _female:
		TEST_DIR = "user://_test_kricketot_f"
	_run.call_deferred()
	create_timer(120.0).timeout.connect(func():
		print("Kricketot seguidor: tiempo agotado")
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
		if str(party[i].get("uid", "")) == KRICKETOT:
			slot = i
			found = true
	for box in data["character"]["boxes"]:
		var slots: Array = box["slots"]
		for i in slots.size():
			if slots[i] is Dictionary and str(slots[i].get("uid", "")) == KRICKETOT:
				var last: Variant = party[slot]
				party[slot] = slots[i]
				slots[i] = last
				found = true
	if not found:
		var kricketot: Dictionary = (party[slot] as Dictionary).duplicate(true)
		kricketot.merge({"uid": KRICKETOT, "species": "pm0401", "form": 0, "shiny": false, "level": 35, "exp": 36435, "hp": MAX_HP, "ability": "shed_skin", "held_item": "", "nature": "jolly", "nickname": "", "status": "",
			"ivs": [31, 31, 31, 31, 31, 31], "evs": [0, 0, 0, 0, 0, 0],
			"moves": MOVES.map(func(id: String) -> Dictionary: return {"id": id, "pp": {"pound": 35, "growl": 40}.get(id, 20), "pp_ups": 0})}, true)
		party[slot] = kricketot
	party[slot]["gender"] = "f" if _female else "m"
	# JSON.parse_string da decimales a los enteros (35.0) y la partida los exige enteros.
	var integers := RegEx.create_from_string("(-?\\d+)\\.0(?=[,\\s}\\]])")
	var file := FileAccess.open(json_path, FileAccess.WRITE)
	file.store_string(integers.sub(JSON.stringify(data, "  "), "$1", true))
	file.close()
	error = str(partida.call(&"ConvertJsonToDat", json_path, TEST_DIR + "/partida.dat"))
	_check(error.is_empty(), "copia con Kricketot en el equipo (%s)" % error)
	partida.call(&"SetSaveDirectory", TEST_DIR)
	partida.call(&"LoadOrCreate")
	print("  copia de la partida, Kricketot ", "hembra" if _female else "macho")


func _skeleton(view: Node3D) -> Skeleton3D:
	for sk: Skeleton3D in view.find_children("*", "Skeleton3D", true, false):
		if sk.is_visible_in_tree():
			return sk
	return null


## El punto más bajo de la malla en un clip, en metros desde el suelo (negativo = se hunde).
func _lowest(view: Node3D, clip: String) -> float:
	var anims := view.get(&"Animations") as AnimationPlayer
	var skeleton := _skeleton(view)
	var parts: Array = Measure._parts(view)
	var before := str(anims.current_animation)
	var low := INF
	anims.play(clip, 0.0)
	for k in 13:
		anims.seek(anims.get_animation(clip).length * k / 12.0, true)
		skeleton.force_update_all_bone_transforms()
		for points in Measure._points(parts):
			for p: Vector3 in points:
				low = minf(low, p.y)
	if not before.is_empty():
		anims.play(before, 0.0)
	return low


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
			if skeleton.get_bone_name(i).contains("foot") or skeleton.get_bone_name(i).contains("hand") or skeleton.get_bone_name(i) == "head":
				worst = maxf(worst, skeleton.get_bone_global_pose(i).origin.distance_to(skeleton.get_bone_global_pose(waist).origin))
	if not before.is_empty():
		anims.play(before, 0.0)
	return worst / size


## Ni la cabeza, ni las antenas ni las manos a escala 0 (le pasó a Bidoof con el hocico).
func _has_parts(view: Node3D, clip: String) -> bool:
	var anims := view.get(&"Animations") as AnimationPlayer
	var skeleton := _skeleton(view)
	var before := str(anims.current_animation)
	var ok := true
	anims.play(clip, 0.0)
	for k in 5:
		anims.seek(anims.get_animation(clip).length * k / 4.0, true)
		for bone in ["head", "left_horn_03", "right_horn_03", "left_hand", "right_hand"]:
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


## Se ve solo el modelo de su sexo (cuerpo, ojos y collar), y el collar de la hembra es más grande.
func _check_materials(view: Node3D) -> void:
	var meshes := 0
	var names := []
	for mi: MeshInstance3D in view.find_children("*", "MeshInstance3D", true, false):
		if not mi.is_visible_in_tree():
			continue
		meshes += 1
		if "neck" in mi.name:
			var width := mi.get_aabb().size.x
			_check((width > 0.21) == _female, "collar de %.3f m de ancho, más grande en la hembra" % width)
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
	_check(meshes == 3, "mallas de su sexo (%d)" % meshes)
	_check(names == (["body_a.001", "body_b.001", "l_eye.001", "r_eye.001"] if _female else ["body_a", "body_b", "l_eye", "r_eye"]), "los materiales de su sexo (%s)" % [names])


## Los colores van pintados en la textura (retouch_shiny.py, pm0401_paint): rojo, marrón, crema y gris; en el shiny, dorado, naranja y marrón.
func _check_colors() -> void:
	var view := (load("res://Source/Pokemon/PokemonView3D.cs") as Script).new() as Node3D
	view.set(&"LoadInBackground", false)
	view.set(&"Gender", "female" if _female else "male")
	root.add_child(view)
	for shiny: bool in [false, true]:
		view.set(&"Shiny", shiny)
		view.call(&"ShowSpecies", "pm0401", 0)
		await process_frame
		_check(bool(view.get(&"IsShinyApplied")) == shiny, "shiny %s aplicado" % shiny)
		for mi: MeshInstance3D in view.find_children("*", "MeshInstance3D", true, false):
			if not mi.is_visible_in_tree():
				continue
			for s in mi.mesh.get_surface_count():
				var mat := mi.get_active_material(s) as ShaderMaterial
				if "_eye" in mat.resource_name:
					var ring := mat.get_shader_parameter(&"layer1_color") as Color
					_check(ring.v < 0.1 and mat.get_shader_parameter(&"highlight_mask") != null, "%s: ojo negro con su brillo blanco (%s)" % [mat.resource_name, ring])
					continue
				var texture := mat.get_shader_parameter(&"albedo_texture") as Texture2D
				_check(("/shiny/" in texture.resource_path) == shiny, "%s: su textura (%s)" % [mat.resource_name, texture.resource_path])
				var image := texture.get_image()
				image.decompress()
				var at := func(u: float, v: float) -> Color: return image.get_pixel(int(u * image.get_width()), int(v * image.get_height()))
				# rojo → dorado; marrón → naranja oscuro; las dos zonas se separan por lo verde que es el tono
				var is_skin := func(c: Color) -> bool: return c.r > 0.4 and c.b < 0.45 * c.r and (c.g > 0.58 * c.r) == shiny
				var is_brown := func(c: Color) -> bool: return c.r < 0.6 and c.g < 0.55 * c.r and c.b < 0.35 * c.r
				if mat.resource_name.begins_with("body_a"):
					var collar: Color = at.call(0.5, 0.1)
					_check(collar.v > 0.8 and collar.g > 0.9 * collar.r and collar.s > 0.25, "collar crema (%s)" % collar)
					_check(is_skin.call(at.call(0.1, 0.85)), "cara roja, dorada en el shiny (%s)" % at.call(0.1, 0.85))
					_check(is_brown.call(at.call(0.5, 0.62)), "nariz marrón (%s)" % at.call(0.5, 0.62))
					_check(is_brown.call(at.call(0.25, 0.46)), "gorro marrón (%s)" % at.call(0.25, 0.46))
					_check(at.call(0.42, 0.9).v > 0.65 and at.call(0.42, 0.9).b > 0.4, "vientre crema (%s)" % at.call(0.42, 0.9))
				else:
					var dark: Color = at.call(0.5, 0.65)
					_check(is_skin.call(at.call(0.3, 0.9)), "costado rojo, dorado en el shiny (%s)" % at.call(0.3, 0.9))
					_check(dark.v < 0.4 and (dark.s > 0.25) == shiny, "alas grises, marrones en el shiny (%s)" % dark)
					_check(is_brown.call(at.call(0.05, 0.62)), "faja marrón (%s)" % at.call(0.05, 0.62))
	view.queue_free()
	await process_frame


## Los párpados son huesos: se cierran al pestañear, al dormir y al debilitarse, y se abren al volver al reposo.
func _check_eyes() -> void:
	var view := (load("res://Source/Pokemon/PokemonView3D.cs") as Script).new() as Node3D
	view.set(&"LoadInBackground", false)
	view.set(&"AutoBlink", false)
	view.set(&"Gender", "female" if _female else "male")
	root.add_child(view)
	view.call(&"ShowSpecies", "pm0401", 0)
	await process_frame
	await process_frame
	_check(bool(view.get(&"CanBlink")), "puede pestañear")
	var skeleton := _skeleton(view)
	var lid := skeleton.find_bone("left_upper_eyelid_a")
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
		_check(not step[2] or most > 15.0, "%s: cierra los ojos (%.0f°)" % [name, most])
		_check((now > 15.0) == step[3] and (now < 5.0) != step[3], "%s: acaba con los ojos %s (%.0f°)" % [name, "cerrados" if step[3] else "abiertos", now])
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
		if str((p as Dictionary).get("uid", "")) == KRICKETOT:
			in_party = true
	_check(in_party, "Kricketot (%s) está en el equipo" % KRICKETOT)
	for p in partida.call(&"GetPartySummary"):
		if str(p["uid"]) == KRICKETOT:
			_check(int(p["hp"]) == MAX_HP and int(p["level"]) == 35, "nivel 35 con %d PS (%s)" % [MAX_HP, p["hp"]])
			_check(Array(p["moves"]) == MOVES, "sus movimientos (%s)" % [p["moves"]])
	print("  seguidor guardado: ", original)
	_check(bool(partida.call(&"SetFollower", KRICKETOT)), "Kricketot puede ser seguidor")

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
	_check(bool(follower.get(&"IsActive")), "Kricketot aparece")
	var view := follower.get(&"View") as Node3D
	_check(str(view.get(&"SpeciesId")) == "pm0401", "el modelo es pm0401 (%s)" % view.get(&"SpeciesId"))
	var anims := view.get(&"Animations") as AnimationPlayer
	var count := anims.get_animation_list().size() if anims else 0
	print("  clips en el modelo: ", count)
	_check(count == 96, "el glb trae todas las animaciones (%d)" % count)
	_check_materials(view)
	var prefix := "pm0401_0%d_00_" % (1 if _female else 0)
	for clip in GROUND_CLIPS:
		var found := str(view.call(&"FindClip", clip))
		_check(found.begins_with(prefix) and not found.begins_with(prefix + "1"), "%s: clip de tierra de su sexo (%s)" % [clip, found])
		if found.is_empty():
			continue
		_check(_stretch(view, found) < 1.6, "%s: ningún hueso se estira (%.2f)" % [clip, _stretch(view, found)])
		var low := _lowest(view, found)
		_check(low > -0.02 or clip == "eye01", "%s: no se hunde en el suelo (%.3f m)" % [clip, low])	# eye01 solo se mezcla encima de otro
		_check(_has_parts(view, found), "%s: conserva cabeza, antenas y manos" % clip)
	for clip in ["defaultwait01_loop", "walk01_loop", "run01_loop", "jumpup01_loop", "jumpdown01_loop", "sleep01_loop", "eat01_loop"]:
		_check(anims.get_animation(str(view.call(&"FindClip", clip))).loop_mode != Animation.LOOP_NONE, "%s en bucle" % clip)
	var walk_speed := float(follower.get(&"WalkClipSpeed"))
	var run_speed := float(follower.get(&"RunClipSpeed"))
	print("  velocidad de clip: caminar %.2f m/s, correr %.2f m/s; reposo %d casillas, caminando %.1f" % [walk_speed, run_speed, int(follower.get(&"RestCellsBehind")), float(follower.get(&"WalkCellsBehind"))])
	print("  caja ", follower.get(&"BodyBoxSize"))
	_check(absf(walk_speed - 0.52) < 0.02 and absf(run_speed - 2.80) < 0.05, "0,52 y 2,80 m/s, como en la ficha")
	_check(absf(anims.get_animation(str(view.call(&"FindClip", "turn_l090"))).length - 1.0) < 0.05, "turn_l090 dura 1 s (60 fps)")
	var cry := (follower.get_node(^"Cry") as AudioStreamPlayer).stream
	_check(cry != null and cry.resource_path.ends_with("/pm0401.ogg"), "usa su grito (%s)" % (cry.resource_path if cry else "ninguno"))
	_check(walk_speed > 0.1 and run_speed > walk_speed, "velocidades de caminar y correr (de la ficha: sus clips no avanzan)")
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
	print("Kricketot seguidor: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
