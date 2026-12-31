extends SceneTree
## Prueba: Kricketune (pm0402) listo para el seguidor genérico (Source/Pokemon/Overworld/PokemonFollower3D.cs).
##   GODOT --headless --path . -s res://Tools/Pokemon/test_follower_kricketune.gd [-- --female]
## Siempre con una copia de la partida en user://_test_kricketune_<sexo>, con Kricketune (uid c0402001) en el último puesto del equipo; se borra al
## final y la partida del jugador no se toca. Con --female lo pone hembra: tiene su propio esqueleto, sus clips (_01_00_) y el bigote más
## corto; la textura es la misma. Comprueba modelo, clips de tierra y de vuelo, que no se hunda ni se estire, las alas traseras, velocidad de caminar, que siga al
## jugador, los ojos (pestañeo, dormir), el bigote y los colores. Descanso y sueño: test_follower_rest.gd -- --only pm0402.

const Measure := preload("res://Tools/Pokemon/measure_follower_reach.gd")
const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const KRICKETUNE := "c0402001"
const FOLDER := "res://Resources/Pokemon/3D/pm0402"
const MAX_HP := 111	# base 80, IV 31, EV 0, nivel 35 (PokemonStatCalculator)
const MOVES := ["x_scissor", "slash", "sing", "screech"]
const GROUND_CLIPS := [
	"defaultwait01_loop", "battlewait01_loop", "defaultidle01", "defaultidle02", "turn_l090", "turn_r090", "walk01_loop", "run01_loop", "stepout01_start", "stepout01", "stepout01_end", "jumpup01_start", "jumpup01_loop", "jumpdown01_start", "jumpdown01_loop", "land02", "rest01_start", "rest01_loop", "rest01_end", "sleep01_start", "sleep01_loop", "sleep01_end", "eat01_start", "eat01_loop", "eat01_end", "eat02_start", "eat02_loop", "eat02_end", "roar01", "refresh01", "attack01", "attack02", "rangeattack01", "rangeattack02_start", "rangeattack02_loop", "rangeattack02_end", "damage01", "damage02", "stun01_start", "stun01_loop", "stun01_end", "down01_start", "down01_loop", "down01_end", "glad01", "notice01", "hate01", "eye01",
]
const AIR_CLIPS := [	# los de seguir volando
	"20000_defaultwait01_loop", "20010_defaultidle01", "20021_turn_r090", "20024_turn_l090", "20030_walk01_loop", "20100_run01_loop", "20300_roar01",
]
var _ok := 0
var _max_drift := 0.0
var TEST_DIR := "user://_test_kricketune_m"
var _female := false
var _real_dir := ""
var _fail := 0


func _initialize() -> void:
	_female = "--female" in OS.get_cmdline_user_args()
	if _female:
		TEST_DIR = "user://_test_kricketune_f"
	_run.call_deferred()
	create_timer(120.0).timeout.connect(func():
		print("Kricketune seguidor: tiempo agotado")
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
		if str(party[i].get("uid", "")) == KRICKETUNE:
			slot = i
			found = true
	for box in data["character"]["boxes"]:
		var slots: Array = box["slots"]
		for i in slots.size():
			if slots[i] is Dictionary and str(slots[i].get("uid", "")) == KRICKETUNE:
				var last: Variant = party[slot]
				party[slot] = slots[i]
				slots[i] = last
				found = true
	if not found:
		var kricketune: Dictionary = (party[slot] as Dictionary).duplicate(true)
		kricketune.merge({"uid": KRICKETUNE, "species": "pm0402", "form": 0, "shiny": false, "level": 35, "exp": 36435, "hp": MAX_HP, "ability": "swarm", "held_item": "", "nature": "jolly", "nickname": "", "status": "",
			"ivs": [31, 31, 31, 31, 31, 31], "evs": [0, 0, 0, 0, 0, 0],
			"moves": MOVES.map(func(id: String) -> Dictionary: return {"id": id, "pp": {"x_scissor": 15, "sing": 15, "screech": 40}.get(id, 20), "pp_ups": 0})}, true)
		party[slot] = kricketune
	party[slot]["gender"] = "f" if _female else "m"
	# JSON.parse_string da decimales a los enteros (35.0) y la partida los exige enteros.
	var integers := RegEx.create_from_string("(-?\\d+)\\.0(?=[,\\s}\\]])")
	var file := FileAccess.open(json_path, FileAccess.WRITE)
	file.store_string(integers.sub(JSON.stringify(data, "  "), "$1", true))
	file.close()
	error = str(partida.call(&"ConvertJsonToDat", json_path, TEST_DIR + "/partida.dat"))
	_check(error.is_empty(), "copia con Kricketune en el equipo (%s)" % error)
	partida.call(&"SetSaveDirectory", TEST_DIR)
	partida.call(&"LoadOrCreate")
	print("  copia de la partida, Kricketune ", "hembra" if _female else "macho")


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


## Ni la cabeza, ni el bigote ni las manos a escala 0 (le pasó a Bidoof con el hocico).
func _has_parts(view: Node3D, clip: String) -> bool:
	var anims := view.get(&"Animations") as AnimationPlayer
	var skeleton := _skeleton(view)
	var before := str(anims.current_animation)
	var ok := true
	anims.play(clip, 0.0)
	for k in 5:
		anims.seek(anims.get_animation(clip).length * k / 4.0, true)
		for bone in ["head", "left_feeler_a_04", "right_feeler_b_04", "left_hand", "right_hand"]:
			var s := skeleton.get_bone_global_pose(skeleton.find_bone(bone)).basis.get_scale()
			ok = ok and minf(s.x, minf(s.y, s.z)) > 0.3
	if not before.is_empty():
		anims.play(before, 0.0)
	return ok


## Las alas traseras, claras, solo se ven abiertas (rear_wings.py). Devuelve su tamaño menor y mayor en el clip, en tanto por uno.
func _rear_wings(view: Node3D, clip: String) -> Vector2:
	var anims := view.get(&"Animations") as AnimationPlayer
	var skeleton := _skeleton(view)
	var before := str(anims.current_animation)
	var size := Vector2(INF, -INF)
	anims.play(clip, 0.0)
	for k in 13:
		anims.seek(anims.get_animation(clip).length * k / 12.0, true)
		for bone in ["left_wing_a", "left_wing_b", "right_wing_a", "right_wing_b"]:
			var now := skeleton.get_bone_global_pose(skeleton.find_bone(bone)).basis.get_scale().x
			size = Vector2(minf(size.x, now), maxf(size.y, now))
	if not before.is_empty():
		anims.play(before, 0.0)
	return size


## Borra la copia y vuelve a la partida real.
func _restore_save() -> void:
	var partida := root.get_node_or_null(^"Partida")
	if partida == null or _real_dir.is_empty() or str(partida.call(&"GetSaveDirectory")) == _real_dir:
		return
	partida.call(&"DeleteSaveFiles")
	DirAccess.remove_absolute(ProjectSettings.globalize_path(TEST_DIR))
	partida.call(&"SetSaveDirectory", _real_dir)
	partida.call(&"LoadOrCreate")


## Se ve solo el modelo de su sexo (cuerpo con ojos, bigote, tapas y cuatro alas traseras), y el bigote del macho es más largo.
func _check_materials(view: Node3D) -> void:
	var meshes := 0
	var names := []
	for mi: MeshInstance3D in view.find_children("*", "MeshInstance3D", true, false):
		if not mi.is_visible_in_tree():
			continue
		meshes += 1
		if "feeler" in mi.name:
			var width := mi.get_aabb().size.x
			_check((width < 0.4) == _female, "bigote de %.3f m de ancho, más largo en el macho" % width)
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
	_check(meshes == 7, "mallas de su sexo (%d)" % meshes)
	_check(names == (["body_a.001", "body_b.001", "body_b_01.001", "l_eye.001", "r_eye.001"] if _female else ["body_a", "body_b", "body_b_01", "l_eye", "r_eye"]), "los materiales de su sexo (%s)" % [names])


## Los colores van pintados en la textura (retouch_shiny.py, pm0402_paint): rojo, marrón, crema y gris; en el shiny, dorado, naranja y marrón.
func _check_colors() -> void:
	var view := (load("res://Source/Pokemon/PokemonView3D.cs") as Script).new() as Node3D
	view.set(&"LoadInBackground", false)
	view.set(&"Gender", "female" if _female else "male")
	root.add_child(view)
	for shiny: bool in [false, true]:
		view.set(&"Shiny", shiny)
		view.call(&"ShowSpecies", "pm0402", 0)
		await process_frame
		_check(bool(view.get(&"IsShinyApplied")) == shiny, "shiny %s aplicado" % shiny)
		for mi: MeshInstance3D in view.find_children("*", "MeshInstance3D", true, false):
			if not mi.is_visible_in_tree():
				continue
			for s in mi.mesh.get_surface_count():
				var mat := mi.get_active_material(s) as ShaderMaterial
				if "_eye" in mat.resource_name:
					var pupil := mat.get_shader_parameter(&"layer1_color") as Color
					var around := mat.get_shader_parameter(&"layer2_color") as Color
					_check(pupil.v < 0.17 and around.v > 1.7 * pupil.v and mat.get_shader_parameter(&"highlight_mask") != null, "%s: pupila oscura con su brillo (%s, %s)" % [mat.resource_name, pupil, around])
					_check((around.s > 0.3) == shiny, "%s: ojo gris, marrón en el shiny (%s)" % [mat.resource_name, around])
					continue
				var texture := mat.get_shader_parameter(&"albedo_texture") as Texture2D
				var image := texture.get_image()
				image.decompress()
				var at := func(u: float, v: float) -> Color: return image.get_pixel(int(u * image.get_width()), int(v * image.get_height()))
				if mat.resource_name.begins_with("body_b_01"):
					var clear: Color = at.call(0.25, 0.2)
					_check(clear.v > 0.6 and clear.s < 0.1, "alas traseras claras (%s)" % clear)
					continue
				_check(("/shiny/" in texture.resource_path) == shiny, "%s: su textura (%s)" % [mat.resource_name, texture.resource_path])
				# rojo → dorado; marrón → naranja oscuro; las dos zonas se separan por lo verde que es el tono
				var is_skin := func(c: Color) -> bool: return c.r > 0.4 and c.b < 0.45 * c.r and (c.g > 0.58 * c.r) == shiny
				var is_brown := func(c: Color) -> bool: return c.r < 0.6 and c.g < 0.55 * c.r and c.b < 0.35 * c.r
				var is_dark := func(c: Color) -> bool: return c.v < 0.4 and (c.s > 0.25) == shiny
				if mat.resource_name.begins_with("body_a"):
					_check(is_skin.call(at.call(0.7, 0.45)), "espalda roja, dorada en el shiny (%s)" % at.call(0.7, 0.45))
					_check(is_skin.call(at.call(0.88, 0.3)), "cabeza roja, dorada en el shiny (%s)" % at.call(0.88, 0.3))
					_check(is_brown.call(at.call(0.5, 0.25)), "nariz marrón (%s)" % at.call(0.5, 0.25))
					_check(is_dark.call(at.call(0.41, 0.65)), "mancha gris, marrón en el shiny (%s)" % at.call(0.41, 0.65))
					var stripe: Color = at.call(0.485, 0.45)
					_check(stripe.v > 0.75 and stripe.g > 0.8 * stripe.r, "raya clara en el pecho (%s)" % stripe)
					_check(at.call(0.5, 0.78).v > 0.55 and at.call(0.5, 0.78).b > 0.35, "vientre crema (%s)" % at.call(0.5, 0.78))
				else:
					_check(is_dark.call(at.call(0.5, 0.2)), "bigote gris, marrón en el shiny (%s)" % at.call(0.5, 0.2))
					_check(is_dark.call(at.call(0.08, 0.75)) and is_dark.call(at.call(0.08, 0.25)), "tapas grises, marrones en el shiny (%s)" % at.call(0.08, 0.75))
	view.queue_free()
	await process_frame


## Los ojos son un atlas (abierto, medio, cerrado): la pista `eye_frame` de cada clip elige el cuadro (import_hints.json, "eye_frames").
## Van en la malla del cuerpo: el shader solo mueve los materiales de ojo.
func _check_eyes() -> void:
	var view := (load("res://Source/Pokemon/PokemonView3D.cs") as Script).new() as Node3D
	view.set(&"LoadInBackground", false)
	view.set(&"AutoBlink", false)
	view.set(&"Gender", "female" if _female else "male")
	root.add_child(view)
	view.call(&"ShowSpecies", "pm0402", 0)
	await process_frame
	var eye: MeshInstance3D = null
	for mi: MeshInstance3D in view.find_children("*body_mesh*", "MeshInstance3D", true, false):
		if mi.is_visible_in_tree():
			eye = mi
	_check(eye != null and bool(view.get(&"CanBlink")), "puede pestañear")
	if eye == null:
		return
	for step: Array in [["", 0.6, true, false], ["sleep", 2.5, true, true], ["wait", 0.3, false, false], ["faint", 2.8, true, true], ["wait", 0.3, false, false]]:
		if step[0] == "":
			view.call(&"Blink")
		else:
			view.call(&"PlayAction", step[0])
		var closed := false
		var end := Time.get_ticks_msec() + int(step[1] * 1000.0)
		while Time.get_ticks_msec() < end:
			await process_frame
			closed = closed or eye.get_instance_shader_parameter(&"eye_frame") == Vector2(0.5, 0)
		var now: Variant = eye.get_instance_shader_parameter(&"eye_frame")
		var name: String = "pestañeo" if step[0] == "" else step[0]
		_check(not step[2] or closed, "%s: cierra los ojos" % name)
		_check((now == Vector2(0.5, 0)) == step[3], "%s: acaba con los ojos %s (%s)" % [name, "cerrados" if step[3] else "abiertos", now])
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
		if str((p as Dictionary).get("uid", "")) == KRICKETUNE:
			in_party = true
	_check(in_party, "Kricketune (%s) está en el equipo" % KRICKETUNE)
	for p in partida.call(&"GetPartySummary"):
		if str(p["uid"]) == KRICKETUNE:
			_check(int(p["hp"]) == MAX_HP and int(p["level"]) == 35, "nivel 35 con %d PS (%s)" % [MAX_HP, p["hp"]])
			_check(Array(p["moves"]) == MOVES, "sus movimientos (%s)" % [p["moves"]])
	print("  seguidor guardado: ", original)
	partida.call(&"SetSpeciesFlying", "pm0402", false)	# por tierra, elija lo que elija la partida (solo en memoria)
	_check(bool(partida.call(&"SetFollower", KRICKETUNE)), "Kricketune puede ser seguidor")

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
	_check(bool(follower.get(&"IsActive")), "Kricketune aparece")
	var view := follower.get(&"View") as Node3D
	_check(str(view.get(&"SpeciesId")) == "pm0402", "el modelo es pm0402 (%s)" % view.get(&"SpeciesId"))
	var anims := view.get(&"Animations") as AnimationPlayer
	var count := anims.get_animation_list().size() if anims else 0
	print("  clips en el modelo: ", count)
	_check(count == 152, "el glb trae todas las animaciones (%d)" % count)
	_check_materials(view)
	var prefix := "pm0402_0%d_00_" % (1 if _female else 0)
	for clip in GROUND_CLIPS:
		var found := str(view.call(&"FindClip", clip))
		_check(found.begins_with(prefix) and not found.begins_with(prefix + "2"), "%s: clip de tierra de su sexo (%s)" % [clip, found])
		if found.is_empty():
			continue
		_check(_stretch(view, found) < 1.6, "%s: ningún hueso se estira (%.2f)" % [clip, _stretch(view, found)])
		var low := _lowest(view, found)
		_check(low > -0.02 or clip == "eye01", "%s: no se hunde en el suelo (%.3f m)" % [clip, low])	# eye01 solo se mezcla encima de otro
		_check(_has_parts(view, found), "%s: conserva cabeza, bigote y manos" % clip)
		var rear := _rear_wings(view, found)
		_check(rear.y < 0.01 or clip in ["turn_l090", "turn_r090", "eye01"], "%s: alas traseras plegadas y escondidas (%s)" % [clip, rear])
	for clip in AIR_CLIPS:
		var found := str(view.call(&"FindClip", clip))
		_check(found.begins_with(prefix + "2"), "%s: clip de vuelo de su sexo (%s)" % [clip, found])
		_check(_stretch(view, found) < 1.6, "%s: ningún hueso se estira (%.2f)" % [clip, _stretch(view, found)])
		_check(_has_parts(view, found), "%s: conserva cabeza, bigote y manos" % clip)
		_check(_rear_wings(view, found).x > 0.9, "%s: alas traseras abiertas (%s)" % [clip, _rear_wings(view, found)])
	for clip in ["defaultwait01_loop", "walk01_loop", "run01_loop", "jumpup01_loop", "jumpdown01_loop", "sleep01_loop", "eat01_loop"]:
		_check(anims.get_animation(str(view.call(&"FindClip", clip))).loop_mode != Animation.LOOP_NONE, "%s en bucle" % clip)
	var walk_speed := float(follower.get(&"WalkClipSpeed"))
	var run_speed := float(follower.get(&"RunClipSpeed"))
	print("  velocidad de clip: caminar %.2f m/s, correr %.2f m/s; reposo %d casillas, caminando %.1f" % [walk_speed, run_speed, int(follower.get(&"RestCellsBehind")), float(follower.get(&"WalkCellsBehind"))])
	print("  caja ", follower.get(&"BodyBoxSize"))
	_check(absf(walk_speed - 0.66) < 0.02 and absf(run_speed - 2.96) < 0.05, "0,66 y 2,96 m/s, como en la ficha")
	_check(absf(anims.get_animation(str(view.call(&"FindClip", "turn_l090"))).length - 1.0) < 0.05, "turn_l090 dura 1 s (60 fps)")
	var cry := (follower.get_node(^"Cry") as AudioStreamPlayer).stream
	_check(cry != null and cry.resource_path.ends_with("/pm0402.ogg"), "usa su grito (%s)" % (cry.resource_path if cry else "ninguno"))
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
	print("Kricketune seguidor: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
