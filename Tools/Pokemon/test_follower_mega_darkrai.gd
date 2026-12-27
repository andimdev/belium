extends SceneTree
## Prueba: Mega-Darkrai (pm0491 en forma 51, archivos pm0491_51) listo para el seguidor genérico (Source/Pokemon/Overworld/PokemonFollower3D.cs).
##   GODOT --headless --path . -s res://Tools/Pokemon/test_follower_mega_darkrai.gd
## Parte de la partida real; si Mega-Darkrai (uid c0491002) no está en el equipo, usa una copia en user://_test_mega_darkrai con él
## en el último puesto (se borra al final; la partida del jugador no se toca). Lo pone de seguidor solo en memoria
## (SetFollower, sin guardar) y comprueba modelo, clips de cada rol, velocidad de caminar y que siga al jugador.

const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const MEGA := "c0491002"
const FOLDER := "res://Resources/Pokemon/3D/pm0491/pm0491_51"
const FORM_DATA := "res://Resources/Pokemon/species/pm0491_51.json"
const ROLE_CLIPS := [
	"battlewait01_loop", "turn_l090", "turn_r090", "walk01_loop", "run01_loop", "stepout01_start", "stepout01", "stepout01_end", "jumpup01_start", "jumpup01_loop", "jumpdown01_start", "jumpdown01_loop", "land02", "roar01", "attack01", "attack03_start", "attack03_loop", "attack03_end", "rangeattack01", "rangeattack02_start", "rangeattack02_loop", "rangeattack02_end", "damage01", "damage02", "stun01_start", "stun01_loop", "stun01_end", "down01_start", "down01_loop", "down01_end", "eye01", "turn_r000", "turnmove01_l090", "turnmove01_r090", "stepin01_start", "stepin01", "stepin01_end", "charge01_loop", "megaappeal01",
]
var _ok := 0
var _max_drift := 0.0
var _fail := 0
const CHAINS := [["hair_06", "head"], ["left_arm_07", "spine"], ["center_horn_06", "spine"], ["left_horn_a_06", "spine"]]
const TEST_DIR := "user://_test_mega_darkrai"
var _real_dir := ""


func _initialize() -> void:
	_run.call_deferred()
	create_timer(120.0).timeout.connect(func():
		print("Mega-Darkrai seguidor: tiempo agotado")
		quit(2))


## Distancia horizontal entre el seguidor y el hueso raíz (Origin) del esqueleto visible.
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


## PS máximos con los PS base de la ficha: IV 31, EV 0, nivel 35 (la cuenta de PokemonStatCalculator).
func _max_hp() -> int:
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(FORM_DATA))
	return floori((2 * int(data["species"]["base_stats"]["hp"]) + 31) * 35 / 100.0) + 45


## Un solo esqueleto con sus 6 mallas de HOME y 4 materiales. foot_b y neck_c (rojas) y neck_b son de los ataques: no se ven. Sin fuego ni luz.
func _check_model(view: Node3D) -> void:
	var skeletons := view.find_children("*", "Skeleton3D", true, false)
	_check(skeletons.size() == 1 and (skeletons[0] as Skeleton3D).is_visible_in_tree(), "un esqueleto y visible (%d)" % skeletons.size())
	var shown := []
	var names := {}
	for mi: MeshInstance3D in view.find_children("*", "MeshInstance3D", true, false):
		if not mi.is_visible_in_tree():
			continue
		shown.append(str(mi.name).trim_prefix("pm0491_51_00_").trim_suffix("_mesh"))
		for s in mi.mesh.get_surface_count():
			var mat := mi.get_active_material(s) as ShaderMaterial
			_check(mat != null and mat.shader.resource_path.ends_with("pokemon_layered.gdshader"), "%s superficie %d usa el shader por capas" % [mi.name, s])
			if mat != null:
				names[mat.resource_name] = mat
				var albedo := mat.get_shader_parameter(&"albedo_texture") as Texture2D
				_check(albedo != null and albedo.resource_path.begins_with(FOLDER + "/textures/"), "%s usa la textura de su carpeta" % mi.name)
	shown.sort()
	_check(shown == ["body", "eye", "feeler", "foot_a", "head", "neck_a"], "se ven solo las mallas de HOME (%s)" % [shown])
	var used := names.keys()
	used.sort()
	_check(used == ["body_a", "body_b_00", "body_b_01", "r_eye"], "sus 4 materiales visibles (%s)" % [used])
	if names.has("r_eye"):
		var iris := (names["r_eye"] as ShaderMaterial).get_shader_parameter(&"layer1_color") as Color
		_check(iris.r > 2.0 * iris.g and iris.b > 2.0 * iris.g, "iris magenta, como en HOME (%s)" % iris)
	_check(view.find_children("Light*", "", true, false).is_empty(), "sin luz propia")
	_check(view.find_children("Fire*", "", true, false).is_empty(), "sin fuego")
	_check_chains(skeletons[0] as Skeleton3D)


## Las cadenas cuelgan de su hueso base (fix_scaled_chain.py): sin la corrección el modelo se rompe al animarse.
func _check_chains(skeleton: Skeleton3D) -> void:
	for pair in CHAINS:
		var parent := skeleton.get_bone_parent(skeleton.find_bone(pair[0]))
		_check(parent >= 0 and skeleton.get_bone_name(parent) == pair[1], "%s cuelga de %s (repetir fix_scaled_chain.py)" % pair)


## Shiny: cuerpo violeta, melena celeste y collar rosa pálido, como en HOME.
func _check_shiny_colors(view: Node3D) -> void:
	for mi: MeshInstance3D in view.find_children("*", "MeshInstance3D", true, false):
		if not mi.is_visible_in_tree():
			continue
		for s in mi.mesh.get_surface_count():
			var mat := mi.get_active_material(s) as ShaderMaterial
			var one := mat.get_shader_parameter(&"layer1_color") as Color
			match mat.resource_name:
				"body_a":
					var hair := mat.get_shader_parameter(&"layer2_color") as Color
					_check(one.b > one.r and one.r > one.g and one.b < 0.4, "cuerpo violeta oscuro (%s)" % one)
					_check(hair.b > hair.r and hair.g > hair.r, "melena celeste (%s)" % hair)
				"body_b_01":
					_check(one.r > one.b and one.b > one.g and one.g > 0.5, "collar rosa pálido (%s)" % one)


## La forma 51 en el nodo genérico: cambiar desde Darkrai y volver, con su modelo, sus roles y su shiny.
func _check_form() -> void:
	var view := (load("res://Source/Pokemon/PokemonView3D.cs") as Script).new() as Node3D
	view.set(&"LoadInBackground", false)
	root.add_child(view)
	view.call(&"ShowSpecies", "pm0491", 0)
	await process_frame
	_check(str(view.get(&"ModelPath")) == "res://Resources/Pokemon/3D/pm0491/pm0491.glb", "forma 0: modelo normal")
	view.set(&"Form", 51)
	await process_frame
	_check(str(view.get(&"ModelPath")) == FOLDER + "/pm0491_51.glb", "forma 51: modelo de la mega (%s)" % view.get(&"ModelPath"))
	_check("battlewait01" in str((view.get(&"Animations") as AnimationPlayer).current_animation), "en reposo usa battlewait01")
	_check(not bool(view.call(&"HasAction", "sleep")), "la mega no tiene sleep")
	_check(bool(view.call(&"PlayAction", "mega_appeal")), "tiene mega_appeal")
	view.set(&"Shiny", true)
	_check(bool(view.get(&"IsShinyApplied")), "shiny de la mega")
	_check_shiny_colors(view)
	view.set(&"Form", 0)
	await process_frame
	_check(str(view.get(&"ModelPath")) == "res://Resources/Pokemon/3D/pm0491/pm0491.glb", "vuelve al modelo normal")
	view.call(&"ShowSpecies", "pm0491", 51)
	view.call(&"ShowSpecies", "pm0487", 1)
	await process_frame
	_check("pm0487" in str(view.get(&"ModelPath")) and int(view.get(&"Form")) == 1, "de la mega a otra especie (%s)" % view.get(&"ModelPath"))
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
	_check("res://Resources/Pokemon/Img/pm0491/pm0491_51/pm0491_51.png" in art, "la tarjeta del equipo muestra pm0491_51.png")
	screen.queue_free()
	await process_frame


## Si no está en el equipo, carga una copia de la partida con él en el último puesto; si tampoco está en una caja, lo crea a partir
## de otro Pokémon.
func _ensure_in_party(partida: Node) -> void:
	for p in partida.call(&"GetPartySummary"):
		if str((p as Dictionary).get("uid", "")) == MEGA:
			return
	var json_path := TEST_DIR + "/partida.json"
	var error := str(partida.call(&"ConvertDatToJson", partida.call(&"GetDatPath"), json_path))
	_check(error.is_empty(), "copia de la partida (%s)" % error)
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(json_path))
	var party: Array = data["character"]["party"]
	var slot := party.size() - 1
	if str(party[slot].get("uid", "")) == str(partida.call(&"GetFollower")):
		slot = 0	# no quitar al seguidor
	var found := false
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
		mega.merge({"uid": MEGA, "species": "pm0491", "form": 51, "gender": "", "shiny": false, "level": 35, "exp": 53593, "hp": _max_hp(), "ability": "dreamland", "held_item": "darkranite", "nature": "timid", "nickname": "", "status": "",
			"moves": [{"id": "dark_void", "pp": 10, "pp_ups": 0}, {"id": "dark_pulse", "pp": 15, "pp_ups": 0}, {"id": "hypnosis", "pp": 20, "pp_ups": 0}, {"id": "dream_eater", "pp": 15, "pp_ups": 0}]}, true)
		party[slot] = mega
	# JSON.parse_string da decimales a los enteros (35.0) y la partida los exige enteros.
	var integers := RegEx.create_from_string("(-?\\d+)\\.0(?=[,\\s}\\]])")
	var file := FileAccess.open(json_path, FileAccess.WRITE)
	file.store_string(integers.sub(JSON.stringify(data, "  "), "$1", true))
	file.close()
	error = str(partida.call(&"ConvertJsonToDat", json_path, TEST_DIR + "/partida.dat"))
	_check(error.is_empty(), "copia con Mega-Darkrai en el equipo (%s)" % error)
	partida.call(&"SetSaveDirectory", TEST_DIR)
	partida.call(&"LoadOrCreate")
	print("  Mega-Darkrai no está en el equipo: se prueba con una copia de la partida")


## Borra la copia y vuelve a la partida real.
func _restore_save() -> void:
	var partida := root.get_node_or_null(^"Partida")
	if partida == null or _real_dir.is_empty() or str(partida.call(&"GetSaveDirectory")) == _real_dir:
		return
	partida.call(&"DeleteSaveFiles")
	DirAccess.remove_absolute(ProjectSettings.globalize_path(TEST_DIR))
	partida.call(&"SetSaveDirectory", _real_dir)
	partida.call(&"LoadOrCreate")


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
	_check(in_party, "Mega-Darkrai (%s) está en el equipo" % MEGA)
	for p in partida.call(&"GetPartySummary"):
		if str(p["uid"]) == MEGA:
			_check(int(p["hp"]) == _max_hp() and int(p["level"]) == 35, "nivel 35 con %d PS (%s)" % [_max_hp(), p["hp"]])
			_check(Array(p["moves"]) == ["dark_void", "dark_pulse", "hypnosis", "dream_eater"], "sus movimientos (%s)" % [p["moves"]])
	print("  seguidor guardado: ", original)
	_check(bool(partida.call(&"SetFollower", MEGA)), "Mega-Darkrai puede ser seguidor")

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
	_check(bool(follower.get(&"IsActive")), "Mega-Darkrai aparece")
	var view := follower.get(&"View") as Node3D
	_check(str(view.get(&"SpeciesId")) == "pm0491", "el modelo es pm0491 (%s)" % view.get(&"SpeciesId"))
	var anims := view.get(&"Animations") as AnimationPlayer
	var count := anims.get_animation_list().size() if anims else 0
	print("  clips en el modelo: ", count)
	_check(count == 44, "el glb trae todas las animaciones (%d)" % count)
	var missing: Array[String] = []
	for clip in ROLE_CLIPS:
		if str(view.call(&"FindClip", clip)).is_empty():
			missing.append(clip)
	_check(missing.is_empty(), "todos los clips de los roles existen (faltan %s)" % [missing])
	var walk_clip := str(view.call(&"FindClip", "walk01_loop"))
	_check(walk_clip.begins_with("pm0491_51_00_20030"), "camina flotando (%s)" % walk_clip)
	_check(anims.get_animation(walk_clip).loop_mode != Animation.LOOP_NONE, "walk en bucle")
	_check_model(view)
	_check(int(view.get(&"Form")) == 51, "en forma 51")
	_check(absf(anims.get_animation(str(view.call(&"FindClip", "turn_l090"))).length - 1.0) < 0.05, "turn_l090 dura 1 s (60 fps)")
	var cry := (follower.get_node(^"Cry") as AudioStreamPlayer).stream
	_check(cry != null and cry.resource_path.ends_with("/pm0491_51.ogg"), "usa su propio grito (%s)" % (cry.resource_path if cry else "ninguno"))
	var walk_speed := float(follower.get(&"WalkClipSpeed"))
	var run_speed := float(follower.get(&"RunClipSpeed"))
	print("  velocidad de clip: caminar %.2f m/s, correr %.2f m/s; reposo %d casillas, caminando %.1f" % [walk_speed, run_speed, int(follower.get(&"RestCellsBehind")), float(follower.get(&"WalkCellsBehind"))])
	print("  caja ", follower.get(&"BodyBoxSize"), ", pies ", (view as Node3D).position.y)
	_check(absf(walk_speed - 1.0) < 0.05 and absf(run_speed - 4.0) < 0.05, "1,0 y 4,0 m/s, como en la ficha")
	_check(walk_speed > 0.1 and run_speed > walk_speed, "velocidades de caminar y correr (root motion)")
	_check(int(follower.get(&"RestCellsBehind")) == 2 and is_equal_approx(float(follower.get(&"WalkCellsBehind")), 3.0), "2 casillas en reposo y 3 al andar (follower_reach.json)")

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
	print("  deriva máxima ", _max_drift)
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

	partida.call(&"SetFollower", original)
	_check(str(partida.call(&"GetFollower")) == original, "seguidor original restaurado (sin guardar)")
	world.queue_free()
	await process_frame
	await _check_form()
	await _check_menu()
	_finish()


func _finish() -> void:
	_restore_save()
	print("Mega-Darkrai seguidor: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
