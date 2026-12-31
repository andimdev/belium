extends SceneTree
## Prueba: Mega-Mewtwo X (pm0150 en forma 51, archivos pm0150_51) listo para el seguidor genérico (Source/Pokemon/Overworld/PokemonFollower3D.cs).
##   GODOT --headless --path . -s res://Tools/Pokemon/test_follower_mega_mewtwo_x.gd
## Siempre con una copia de la partida en user://_test_mega_mewtwo_x, con Mega-Mewtwo X (uid c0150002) en el último puesto del equipo; se borra al
## final y la partida del jugador no se toca (no tiene sexo). Comprueba modelo, clips de cada rol, que los pies apoyen sin hundirse, flotar ni estirarse, velocidad de caminar, que siga al
## jugador, los párpados (pestañeo) y los colores. Descanso y sueño: test_follower_rest.gd -- --only pm0150_51.

const Measure := preload("res://Tools/Pokemon/measure_follower_reach.gd")
const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const MEGA := "c0150002"
const FOLDER := "res://Resources/Pokemon/3D/pm0150/pm0150_51"
const MAX_HP := 130	# base 106, IV 31, EV 0, nivel 35 (PokemonStatCalculator)
const MOVES := ["ancient_power", "psycho_cut", "safeguard", "amnesia"]
const GROUND_CLIPS := [
	"battlewait01_loop", "turn_l090", "turn_r090", "walk01_loop", "run01_loop", "jumpup01_start", "jumpup01_loop", "jumpdown01_start", "jumpdown01_loop", "land02", "stepin01_start", "stepin01", "stepin01_end", "stepout01_start", "stepout01", "stepout01_end", "roar01", "turn_r000", "turnmove01_l090", "turnmove01_r090", "charge01_loop", "megaappeal01", "eye01",
	"attack01", "attack03_start", "attack03_loop", "attack03_end", "rangeattack01", "rangeattack02_start", "rangeattack02_loop", "rangeattack02_end", "damage01", "damage02", "stun01_start", "stun01_loop", "stun01_end", "down01_start", "down01_loop", "down01_end",
]
const AIR_CLIPS := [	# los de seguir volando
	"20001_battlewait01_loop", "20021_turn_r090", "20024_turn_l090", "20030_walk01_loop", "20100_run01_loop", "20300_roar01",
]
var _ok := 0
var _max_drift := 0.0
var TEST_DIR := "user://_test_mega_mewtwo_x"
var _real_dir := ""
var _fail := 0


func _initialize() -> void:
	_run.call_deferred()
	create_timer(120.0).timeout.connect(func():
		print("Mega-Mewtwo X seguidor: tiempo agotado")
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
		if str(party[i].get("uid", "")) == MEGA:
			slot = i
			found = true
	for box in data["character"]["boxes"]:
		var slots: Array = box["slots"]
		for i in slots.size():
			if slots[i] is Dictionary and str(slots[i].get("uid", "")) == MEGA:
				var last: Variant = party[slot]
				party[slot] = slots[i]
				slots[i] = last
				found = true
	if not found:
		var mega: Dictionary = (party[slot] as Dictionary).duplicate(true)
		mega.merge({"uid": MEGA, "species": "pm0150", "form": 51, "shiny": false, "level": 35, "exp": 53593, "hp": MAX_HP, "ability": "psychic_impulse", "held_item": "mewtwonite-x", "nature": "timid", "nickname": "", "status": "",
			"ivs": [31, 31, 31, 31, 31, 31], "evs": [0, 0, 0, 0, 0, 0],
			"moves": MOVES.map(func(id: String) -> Dictionary: return {"id": id, "pp": {"ancient_power": 5, "safeguard": 25}.get(id, 20), "pp_ups": 0})}, true)
		party[slot] = mega
	party[slot]["gender"] = ""
	# JSON.parse_string da decimales a los enteros (35.0) y la partida los exige enteros.
	var integers := RegEx.create_from_string("(-?\\d+)\\.0(?=[,\\s}\\]])")
	var file := FileAccess.open(json_path, FileAccess.WRITE)
	file.store_string(integers.sub(JSON.stringify(data, "  "), "$1", true))
	file.close()
	error = str(partida.call(&"ConvertJsonToDat", json_path, TEST_DIR + "/partida.dat"))
	_check(error.is_empty(), "copia con Mega-Mewtwo X en el equipo (%s)" % error)
	partida.call(&"SetSaveDirectory", TEST_DIR)
	partida.call(&"LoadOrCreate")
	print("  copia de la partida con Mega-Mewtwo X")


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
			if skeleton.get_bone_name(i).begins_with("tail") or skeleton.get_bone_name(i).ends_with("_hand") or skeleton.get_bone_name(i) == "head":
				worst = maxf(worst, skeleton.get_bone_global_pose(i).origin.distance_to(skeleton.get_bone_global_pose(waist).origin))
	if not before.is_empty():
		anims.play(before, 0.0)
	return worst / size


## Ni la cabeza, ni las manos, ni la punta de la cola a escala 0 (le pasó a Bidoof con el hocico).
func _has_snout(view: Node3D, clip: String) -> bool:
	var anims := view.get(&"Animations") as AnimationPlayer
	var skeleton := _skeleton(view)
	var before := str(anims.current_animation)
	var ok := true
	anims.play(clip, 0.0)
	for k in 5:
		anims.seek(anims.get_animation(clip).length * k / 4.0, true)
		for bone in ["head", "jaw", "left_hand", "right_hand", "tail_05"]:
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


## Colores de Andi (Resources/Pokemon/Img/pm0150/pm0150_51): blanco con partes lilas, verdes en el shiny; los ojos, azul.
func _check_colors() -> void:
	var view := (load("res://Source/Pokemon/PokemonView3D.cs") as Script).new() as Node3D
	view.set(&"LoadInBackground", false)
	root.add_child(view)
	for shiny: bool in [false, true]:
		view.set(&"Shiny", shiny)
		view.call(&"ShowSpecies", "pm0150", 51)
		await process_frame
		_check(bool(view.get(&"IsShinyApplied")) == shiny, "shiny %s aplicado" % shiny)
		for mi: MeshInstance3D in view.find_children("*", "MeshInstance3D", true, false):
			for s in mi.mesh.get_surface_count():
				var mat := mi.get_active_material(s) as ShaderMaterial
				if "_eye" in mat.resource_name:
					var iris := mat.get_shader_parameter(&"layer2_color") as Color
					_check(iris.b > 1.3 * iris.g and iris.b > 3.0 * iris.r, "%s: iris azul (%s)" % [mat.resource_name, iris])
					continue
				var white := mat.get_shader_parameter(&"layer1_color") as Color
				_check(white.v > 0.85 and white.s < 0.1, "%s: blanco (%s)" % [mat.resource_name, white])
				if mat.resource_name == "body_a":
					var part := mat.get_shader_parameter(&"layer4_color") as Color
					_check((part.g > 1.4 * part.r and part.g > 1.4 * part.b) if shiny else (part.r > 1.2 * part.g and part.b > 1.1 * part.g), "%s: lila, verde en el shiny (%s)" % [mat.resource_name, part])
	view.queue_free()
	await process_frame


## La forma 51 en el nodo genérico: cambiar desde Mewtwo y volver, con su modelo, sus roles y su shiny.
func _check_form() -> void:
	var view := (load("res://Source/Pokemon/PokemonView3D.cs") as Script).new() as Node3D
	view.set(&"LoadInBackground", false)
	root.add_child(view)
	view.call(&"ShowSpecies", "pm0150", 0)
	await process_frame
	_check(str(view.get(&"ModelPath")) == "res://Resources/Pokemon/3D/pm0150/pm0150.glb", "forma 0: modelo normal")
	view.set(&"Form", 51)
	await process_frame
	_check(str(view.get(&"ModelPath")) == FOLDER + "/pm0150_51.glb", "forma 51: modelo de la mega (%s)" % view.get(&"ModelPath"))
	_check("battlewait01" in str((view.get(&"Animations") as AnimationPlayer).current_animation), "en reposo usa battlewait01")
	_check(not bool(view.call(&"HasAction", "sleep")), "la mega no tiene sleep")
	_check(bool(view.call(&"PlayAction", "mega_appeal")), "tiene mega_appeal")
	view.set(&"Form", 52)
	await process_frame
	_check(str(view.get(&"ModelPath")).ends_with("/pm0150_52.glb"), "cambia a la otra mega")
	view.set(&"Form", 0)
	await process_frame
	_check(str(view.get(&"ModelPath")) == "res://Resources/Pokemon/3D/pm0150/pm0150.glb", "vuelve al modelo normal")
	view.queue_free()
	await process_frame


## Submenú Pokémon: nombre e imagen de la mega.
func _check_menu() -> void:
	var screen := (load("res://Scenes/GUI/sub_menu_pokemon.tscn") as PackedScene).instantiate() as Control
	root.add_child(screen)
	await process_frame
	screen.call(&"Open")
	await process_frame
	var art := []
	for node in screen.find_children("*", "", true, false):
		for prop in node.get_property_list():
			if prop["type"] == TYPE_OBJECT and node.get(prop["name"]) is Texture2D:
				art.append((node.get(prop["name"]) as Texture2D).resource_path)
	_check("res://Resources/Pokemon/Img/pm0150/pm0150_51/pm0150_51.png" in art or "res://Resources/Pokemon/Img/pm0150/pm0150_51/pm0150_51_shiny.png" in art, "la tarjeta del equipo muestra pm0150_51.png")
	screen.queue_free()
	await process_frame


## Los párpados son huesos: se cierran al pestañear y se abren después. Al debilitarse en tierra solo los entorna, como en Blender.
func _check_eyes() -> void:
	var view := (load("res://Source/Pokemon/PokemonView3D.cs") as Script).new() as Node3D
	view.set(&"LoadInBackground", false)
	view.set(&"AutoBlink", false)
	root.add_child(view)
	view.call(&"ShowSpecies", "pm0150", 51)
	await process_frame
	await process_frame
	_check(bool(view.get(&"CanBlink")), "puede pestañear")
	var skeleton := _skeleton(view)
	var lid := skeleton.find_bone("left_upper_eyelid_a_01")
	var open := skeleton.get_bone_pose_rotation(lid)
	for step: Array in [["", 0.6, true, false]]:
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
		_check(not step[2] or most > 20.0, "%s: cierra los ojos (%.0f°)" % [name, most])
		_check((now > 20.0) == step[3] and (now < 3.0) != step[3], "%s: acaba con los ojos %s (%.0f°)" % [name, "cerrados" if step[3] else "abiertos", now])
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
		if str((p as Dictionary).get("uid", "")) == MEGA:
			in_party = true
	_check(in_party, "Mega-Mewtwo X (%s) está en el equipo" % MEGA)
	for p in partida.call(&"GetPartySummary"):
		if str(p["uid"]) == MEGA:
			_check(int(p["hp"]) == MAX_HP and int(p["level"]) == 35, "nivel 35 con %d PS (%s)" % [MAX_HP, p["hp"]])
			_check(Array(p["moves"]) == MOVES, "sus movimientos (%s)" % [p["moves"]])
	print("  seguidor guardado: ", original)
	partida.call(&"SetSpeciesFlying", "pm0150", false)	# por tierra, elija lo que elija la partida (solo en memoria)
	_check(bool(partida.call(&"SetFollower", MEGA)), "Mega-Mewtwo X puede ser seguidor")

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
	_check(bool(follower.get(&"IsActive")), "Mega-Mewtwo X aparece")
	var view := follower.get(&"View") as Node3D
	_check(str(view.get(&"SpeciesId")) == "pm0150", "el modelo es pm0150 (%s)" % view.get(&"SpeciesId"))
	var anims := view.get(&"Animations") as AnimationPlayer
	var count := anims.get_animation_list().size() if anims else 0
	print("  clips en el modelo: ", count)
	_check(count == 77, "el glb trae todas las animaciones (%d)" % count)
	_check_materials(view)
	var prefix := "pm0150_51_00_"
	for clip in GROUND_CLIPS:
		var found := str(view.call(&"FindClip", clip))
		_check(found.begins_with(prefix) and found.begins_with(prefix + "0"), "%s: clip de tierra (%s)" % [clip, found])
		if found.is_empty():
			continue
		_check(_stretch(view, found) < 1.6, "%s: ningún hueso se estira (%.2f)" % [clip, _stretch(view, found)])
		var low := _lowest(view, found)
		_check(low > (-0.19 if clip == "jumpdown01_start" else -0.1 if clip == "jumpup01_loop" else -0.065), "%s: no se hunde en el suelo (%.3f m)" % [clip, low])	# al empezar a caer, la punta de la cola baja 18 cm, como en Blender
		_check(_has_snout(view, found), "%s: conserva cabeza, manos y cola" % clip)
	for clip in AIR_CLIPS:
		var found := str(view.call(&"FindClip", clip))
		_check(found.begins_with(prefix + "2"), "%s: clip de vuelo (%s)" % [clip, found])
		_check(_stretch(view, found) < 1.6, "%s: ningún hueso se estira (%.2f)" % [clip, _stretch(view, found)])
		_check(_has_snout(view, found), "%s: conserva cabeza, manos y cola" % clip)
	# En tierra algún pie toca siempre el suelo.
	for clip in ["battlewait01_loop", "walk01_loop", "stun01_loop"]:
		var gap := _lowest(view, str(view.call(&"FindClip", clip)), true)
		_check(gap < 0.03, "%s: no flota (%.3f m)" % [clip, gap])
	_check(int(view.get(&"Form")) == 51, "en forma 51")
	for clip in ["battlewait01_loop", "walk01_loop", "run01_loop", "jumpup01_loop", "jumpdown01_loop"]:
		_check(anims.get_animation(str(view.call(&"FindClip", clip))).loop_mode != Animation.LOOP_NONE, "%s en bucle" % clip)
	var walk_speed := float(follower.get(&"WalkClipSpeed"))
	var run_speed := float(follower.get(&"RunClipSpeed"))
	print("  velocidad de clip: caminar %.2f m/s, correr %.2f m/s; reposo %d casillas, caminando %.1f" % [walk_speed, run_speed, int(follower.get(&"RestCellsBehind")), float(follower.get(&"WalkCellsBehind"))])
	print("  caja ", follower.get(&"BodyBoxSize"))
	_check(absf(walk_speed - 1.55) < 0.02 and absf(run_speed - 13.5) < 0.05, "1,55 y 13,5 m/s, como en la ficha")
	_check(absf(anims.get_animation(str(view.call(&"FindClip", "turn_l090"))).length - 1.0) < 0.05, "turn_l090 dura 1 s (60 fps)")
	var cry := (follower.get_node(^"Cry") as AudioStreamPlayer).stream
	_check(cry != null and cry.resource_path.ends_with("/pm0150_51.ogg"), "usa su propio grito (%s)" % (cry.resource_path if cry else "ninguno"))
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
	await _check_form()
	await _check_menu()
	partida.call(&"SetFollower", original)
	_check(str(partida.call(&"GetFollower")) == original, "seguidor original restaurado (sin guardar)")
	world.queue_free()
	await process_frame
	_finish()


func _finish() -> void:
	_restore_save()
	print("Mega-Mewtwo X seguidor: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
