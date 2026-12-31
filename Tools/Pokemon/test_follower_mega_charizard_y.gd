extends SceneTree
## Prueba: Mega-Charizard Y (pm0006 en forma 52, archivos pm0006_52) listo para el seguidor genérico (Source/Pokemon/Overworld/PokemonFollower3D.cs).
##   GODOT --headless --path . -s res://Tools/Pokemon/test_follower_mega_charizard_y.gd
## Parte de la partida real; si Mega-Charizard Y (uid c0006003) no está en el equipo, usa una copia en user://_test_mega_charizard_y con él
## en el último puesto del equipo (se borra al final; la partida del jugador no se toca). Lo pone de seguidor solo en memoria
## (SetFollower, sin guardar) y comprueba modelo, clips de cada rol, velocidad de caminar y que siga al jugador.

const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const MEGA := "c0006003"
const FOLDER := "res://Resources/Pokemon/3D/pm0006/pm0006_52"
const ROLE_CLIPS := [
	"battlewait01_loop", "turn_l090", "turn_r090", "walk01_loop", "run01_loop", "stepout01_start", "stepout01", "stepout01_end", "jumpup01_start", "jumpup01_loop", "jumpdown01_start", "jumpdown01_loop", "land02", "roar01", "attack01", "attack03_start", "attack03_loop", "attack03_end", "rangeattack01", "rangeattack02_start", "rangeattack02_loop", "rangeattack02_end", "damage01", "damage02", "stun01_start", "stun01_loop", "stun01_end", "down01_start", "down01_loop", "down01_end", "eye01", "turn_r000", "turnmove01_l090", "turnmove01_r090", "stepin01_start", "stepin01", "stepin01_end", "charge01_loop", "megaappeal01",
]
var _ok := 0
var _max_drift := 0.0
var _fail := 0
const TEST_DIR := "user://_test_mega_charizard_y"
var _real_dir := ""


func _initialize() -> void:
	_run.call_deferred()
	create_timer(120.0).timeout.connect(func():
		print("Mega-Charizard Y seguidor: tiempo agotado")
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


## Un solo esqueleto, todas las mallas visibles y con los materiales de la carpeta de la mega.
func _check_model(view: Node3D) -> void:
	var skeletons := view.find_children("*", "Skeleton3D", true, false)
	_check(skeletons.size() == 1 and (skeletons[0] as Skeleton3D).is_visible_in_tree(), "un esqueleto y visible (%d)" % skeletons.size())
	var meshes := 0
	var fires := 0
	for mi: MeshInstance3D in view.find_children("*", "MeshInstance3D", true, false):
		if mi.is_visible_in_tree():
			meshes += 1
		for s in mi.mesh.get_surface_count():
			var mat := mi.get_active_material(s) as ShaderMaterial
			if mat != null and mat.shader.resource_path.ends_with("pokemon_fire.gdshader"):
				fires += 1
				var tip := mat.get_shader_parameter(&"outer_color") as Color
				_check(tip.r > 2.0 * tip.g and tip.r > 2.0 * tip.b, "%s arde en rojo (%s)" % [mi.name, tip])
			_check(mat != null and mat.get_shader_parameter(&"layer_mask") != null, "%s superficie %d usa el shader por capas" % [mi.name, s])
			if mat != null:
				var albedo := mat.get_shader_parameter(&"albedo_texture") as Texture2D
				_check(albedo != null and albedo.resource_path.begins_with(FOLDER + "/textures/"), "%s usa la textura de su carpeta" % mi.name)
	_check(meshes == 3, "se ven cuerpo, ojos y la llama (%d)" % meshes)
	_check(fires == 1, "fuego solo en la cola (%d)" % fires)
	# El humo sale de la llama de la cola.
	var skeleton := skeletons[0] as Skeleton3D
	for pair in [["Fire0", "feeler_03"]]:
		var bone := skeleton.global_transform * skeleton.get_bone_global_pose(skeleton.find_bone(pair[1])).origin
		var effect := view.get_node_or_null(NodePath(pair[0])) as Node3D
		_check(effect != null and effect.global_position.distance_to(bone) < 0.8, "%s cerca de %s (a %.2f m)" % [pair[0], pair[1], effect.global_position.distance_to(bone) if effect else -1.0])


## La forma 52 en el nodo genérico: cambiar desde Charizard y volver, con su modelo, sus roles y su shiny.
func _check_form() -> void:
	var view := (load("res://Source/Pokemon/PokemonView3D.cs") as Script).new() as Node3D
	view.set(&"LoadInBackground", false)
	view.set(&"Gender", "female")
	root.add_child(view)
	view.call(&"ShowSpecies", "pm0006", 0)
	await process_frame
	_check(str(view.get(&"ModelPath")) == "res://Resources/Pokemon/3D/pm0006/pm0006.glb", "forma 0: modelo normal")
	view.set(&"Form", 52)
	await process_frame
	_check(str(view.get(&"ModelPath")) == FOLDER + "/pm0006_52.glb", "forma 52: modelo de la mega (%s)" % view.get(&"ModelPath"))
	_check("battlewait01" in str((view.get(&"Animations") as AnimationPlayer).current_animation), "en reposo usa battlewait01")
	_check(not bool(view.call(&"HasAction", "sleep")), "la mega no tiene sleep")
	_check(bool(view.call(&"PlayAction", "mega_appeal")), "tiene mega_appeal")
	view.set(&"Shiny", true)
	_check(bool(view.get(&"IsShinyApplied")), "shiny de la mega")
	view.set(&"Form", 0)
	await process_frame
	_check(str(view.get(&"ModelPath")) == "res://Resources/Pokemon/3D/pm0006/pm0006.glb", "vuelve al modelo normal")
	view.call(&"ShowSpecies", "pm0006", 52)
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
	_check("res://Resources/Pokemon/Img/pm0006/pm0006_52/pm0006_52.png" in art, "la tarjeta del equipo muestra pm0006_52.png")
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
	var slot := 0 if str(party[-1].get("uid", "")) == str(partida.call(&"GetFollower")) else party.size() - 1	# no quitar al seguidor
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
		mega.merge({"uid": MEGA, "species": "pm0006", "form": 52, "gender": "f", "shiny": false, "level": 35, "exp": 36435, "hp": 110, "ability": "drought", "held_item": "charizardite-y", "nature": "timid", "nickname": "", "status": "",
			"moves": [{"id": "flamethrower", "pp": 15, "pp_ups": 0}, {"id": "air_slash", "pp": 15, "pp_ups": 0}, {"id": "dragon_pulse", "pp": 10, "pp_ups": 0}, {"id": "solar_beam", "pp": 10, "pp_ups": 0}]}, true)
		party[slot] = mega
	# JSON.parse_string da decimales a los enteros (35.0) y la partida los exige enteros.
	var integers := RegEx.create_from_string("(-?\\d+)\\.0(?=[,\\s}\\]])")
	var file := FileAccess.open(json_path, FileAccess.WRITE)
	file.store_string(integers.sub(JSON.stringify(data, "  "), "$1", true))
	file.close()
	error = str(partida.call(&"ConvertJsonToDat", json_path, TEST_DIR + "/partida.dat"))
	_check(error.is_empty(), "copia con Mega-Charizard Y en el equipo (%s)" % error)
	partida.call(&"SetSaveDirectory", TEST_DIR)
	partida.call(&"LoadOrCreate")
	print("  Mega-Charizard Y no está en el equipo: se prueba con una copia de la partida")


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
	_check(in_party, "Mega-Charizard Y (%s) está en el equipo" % MEGA)
	print("  seguidor guardado: ", original)
	partida.call(&"SetSpeciesFlying", "pm0006", false)	# por tierra, elija lo que elija la partida (solo en memoria)
	_check(bool(partida.call(&"SetFollower", MEGA)), "Mega-Charizard Y puede ser seguidor")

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
	_check(bool(follower.get(&"IsActive")), "Mega-Charizard Y aparece")
	var view := follower.get(&"View") as Node3D
	_check(str(view.get(&"SpeciesId")) == "pm0006", "el modelo es pm0006 (%s)" % view.get(&"SpeciesId"))
	var anims := view.get(&"Animations") as AnimationPlayer
	var count := anims.get_animation_list().size() if anims else 0
	print("  clips en el modelo: ", count)
	_check(count == 78, "el glb trae todas las animaciones (%d)" % count)
	var missing: Array[String] = []
	for clip in ROLE_CLIPS:
		if str(view.call(&"FindClip", clip)).is_empty():
			missing.append(clip)
	_check(missing.is_empty(), "todos los clips de los roles existen (faltan %s)" % [missing])
	var walk_clip := str(view.call(&"FindClip", "walk01_loop"))
	_check(walk_clip.begins_with("pm0006_52_00_00030"), "camina por el suelo, no volando (%s)" % walk_clip)
	_check(anims.get_animation(walk_clip).loop_mode != Animation.LOOP_NONE, "walk en bucle")
	_check_model(view)
	_check(int(view.get(&"Form")) == 52, "en forma 52")
	_check(absf(anims.get_animation(str(view.call(&"FindClip", "turn_l090"))).length - 1.0) < 0.05, "turn_l090 dura 1 s (60 fps)")
	var cry := (follower.get_node(^"Cry") as AudioStreamPlayer).stream
	_check(cry != null and cry.resource_path.ends_with("/pm0006_52.ogg"), "usa su propio grito (%s)" % (cry.resource_path if cry else "ninguno"))
	var walk_speed := float(follower.get(&"WalkClipSpeed"))
	var run_speed := float(follower.get(&"RunClipSpeed"))
	print("  velocidad de clip: caminar %.2f m/s, correr %.2f m/s; reposo %d casillas, caminando %.1f" % [walk_speed, run_speed, int(follower.get(&"RestCellsBehind")), float(follower.get(&"WalkCellsBehind"))])
	_check(walk_speed > 0.1 and run_speed > walk_speed, "velocidades de caminar y correr (root motion)")
	_check(int(follower.get(&"RestCellsBehind")) >= 1, "distancia de reposo")

	var start := follower.global_position
	var seen := {}
	Input.action_press(&"move_right")
	var end := Time.get_ticks_msec() + 1500
	while Time.get_ticks_msec() < end:
		await process_frame
		seen[str(view.get(&"CurrentAction"))] = true
		_sample_drift(follower, view)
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
	print("Mega-Charizard Y seguidor: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
