extends SceneTree
## Prueba: Piplup (pm0393, macho) listo para el seguidor genérico (Source/Pokemon/Overworld/PokemonFollower3D.cs).
##   GODOT --headless --path . -s res://Tools/Pokemon/test_follower_piplup.gd
## Parte de la partida real; si Piplup (uid c0393001) no está en el equipo, usa una copia en user://_test_piplup con él
## en el último puesto del equipo (se borra al final; la partida del jugador no se toca). Lo pone de seguidor solo en memoria
## (SetFollower, sin guardar) y comprueba modelo, clips de cada rol, velocidad de caminar y que siga al jugador.

const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const PIPLUP := "c0393001"
const FOLDER := "res://Resources/Pokemon/3D/pm0393"
const MAX_HP := 92	# base 53, IV 31, EV 0, nivel 35 (PokemonStatCalculator)
const UV_CAPE := Vector2(0.1, 0.75)	# en la textura de body_a
const UV_BODY := Vector2(0.5, 0.3)
const UV_BEAK := Vector2(0.5, 0.68)
const UV_SPOT := Vector2(0.43, 0.19)
const ROLE_CLIPS := [
	"defaultwait01_loop", "battlewait01_loop", "defaultidle01", "defaultidle02", "turn_l090", "turn_r090", "walk01_loop", "run01_loop", "stepout01_start", "stepout01", "stepout01_end", "jumpup01_start", "jumpup01_loop", "jumpdown01_start", "jumpdown01_loop", "land02", "rest01_start", "rest01_loop", "rest01_end", "sleep01_start", "sleep01_loop", "sleep01_end", "eat01_start", "eat01_loop", "eat01_end", "roar01", "refresh01", "attack01", "attack02", "rangeattack01", "rangeattack02_start", "rangeattack02_loop", "rangeattack02_end", "damage01", "damage02", "stun01_start", "stun01_loop", "stun01_end", "down01_start", "down01_loop", "down01_end", "glad01", "notice01", "hate01", "eye01", "mouth01",
]
var _ok := 0
var _max_drift := 0.0
const TEST_DIR := "user://_test_piplup"
var _real_dir := ""
var _fail := 0


func _initialize() -> void:
	_run.call_deferred()
	create_timer(120.0).timeout.connect(func():
		print("Piplup seguidor: tiempo agotado")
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


## Si no está en el equipo, carga una copia de la partida con él en el último puesto; si tampoco está en una caja, lo crea a partir
## de otro Pokémon.
func _ensure_in_party(partida: Node) -> void:
	for p in partida.call(&"GetPartySummary"):
		if str((p as Dictionary).get("uid", "")) == PIPLUP:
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
			if slots[i] is Dictionary and str(slots[i].get("uid", "")) == PIPLUP:
				var last: Variant = party[slot]
				party[slot] = slots[i]
				slots[i] = last
				found = true
	if not found:
		var piplup: Dictionary = (party[slot] as Dictionary).duplicate(true)
		piplup.merge({"uid": PIPLUP, "species": "pm0393", "form": 0, "gender": "m", "shiny": false, "level": 35, "exp": 36435, "hp": MAX_HP, "ability": "torrent", "held_item": "", "nature": "jolly", "nickname": "", "status": "",
			"moves": [{"id": "bubble_beam", "pp": 20, "pp_ups": 0}, {"id": "peck", "pp": 35, "pp_ups": 0}, {"id": "brine", "pp": 10, "pp_ups": 0}, {"id": "water_sport", "pp": 15, "pp_ups": 0}]}, true)
		party[slot] = piplup
	# JSON.parse_string da decimales a los enteros (35.0) y la partida los exige enteros.
	var integers := RegEx.create_from_string("(-?\\d+)\\.0(?=[,\\s}\\]])")
	var file := FileAccess.open(json_path, FileAccess.WRITE)
	file.store_string(integers.sub(JSON.stringify(data, "  "), "$1", true))
	file.close()
	error = str(partida.call(&"ConvertJsonToDat", json_path, TEST_DIR + "/partida.dat"))
	_check(error.is_empty(), "copia con Piplup en el equipo (%s)" % error)
	partida.call(&"SetSaveDirectory", TEST_DIR)
	partida.call(&"LoadOrCreate")
	print("  Piplup no está en el equipo: se prueba con una copia de la partida")


## Cuánto se alejan los huesos del cuerpo del hueso cintura en un clip, frente a la pose de reposo (1 = igual; Docs/pokemon_3d.md, Inherit Scale).
func _stretch(view: Node3D, clip: String) -> float:
	var anims := view.get(&"Animations") as AnimationPlayer
	var skeleton := view.find_children("*", "Skeleton3D", true, false)[0] as Skeleton3D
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


## Borra la copia y vuelve a la partida real.
func _restore_save() -> void:
	var partida := root.get_node_or_null(^"Partida")
	if partida == null or _real_dir.is_empty() or str(partida.call(&"GetSaveDirectory")) == _real_dir:
		return
	partida.call(&"DeleteSaveFiles")
	DirAccess.remove_absolute(ProjectSettings.globalize_path(TEST_DIR))
	partida.call(&"SetSaveDirectory", _real_dir)
	partida.call(&"LoadOrCreate")


## Un esqueleto y dos mallas visibles (cuerpo y ojos), con sus 4 materiales; sin fuego.
func _check_materials(view: Node3D) -> void:
	var meshes := 0
	var names := {}
	for mi: MeshInstance3D in view.find_children("*", "MeshInstance3D", true, false):
		if mi.is_visible_in_tree():
			meshes += 1
		for s in mi.mesh.get_surface_count():
			var mat := mi.get_active_material(s) as ShaderMaterial
			_check(mat != null and mat.shader.resource_path.ends_with("pokemon_layered.gdshader"), "%s superficie %d usa el shader por capas" % [mi.name, s])
			if mat != null:
				names[mat.resource_name] = mat
				_check((mat.get_shader_parameter(&"albedo_texture") as Texture2D).resource_path.begins_with(FOLDER + "/textures/"), "%s usa la textura de su carpeta" % mat.resource_name)
	_check(meshes == 2, "se ven cuerpo y ojos (%d)" % meshes)
	_check(names.size() == 4, "sus 4 materiales (%s)" % [names.keys()])


## Color medio de la textura alrededor de una UV.
func _texture_color(mat: ShaderMaterial, uv: Vector2) -> Color:
	var img := (mat.get_shader_parameter(&"albedo_texture") as Texture2D).get_image()
	img.decompress()
	return img.get_pixel(int(img.get_width() * uv.x), int(img.get_height() * uv.y))


## Azul, celeste, blanco y amarillo en la textura, normal y shiny, como en HOME; el iris azul marino y la pupila negra.
func _check_colors() -> void:
	var view := (load("res://Source/Pokemon/PokemonView3D.cs") as Script).new() as Node3D
	view.set(&"LoadInBackground", false)
	root.add_child(view)
	for shiny: bool in [false, true]:
		view.set(&"Shiny", shiny)
		view.call(&"ShowSpecies", "pm0393", 0)
		await process_frame
		_check(bool(view.get(&"IsShinyApplied")) == shiny, "shiny %s aplicado" % shiny)
		for mi: MeshInstance3D in view.find_children("*", "MeshInstance3D", true, false):
			for s in mi.mesh.get_surface_count():
				var mat := mi.get_active_material(s) as ShaderMaterial
				if mat.resource_name.ends_with("_eye"):
					var iris := mat.get_shader_parameter(&"layer1_color") as Color
					var pupil := mat.get_shader_parameter(&"layer2_color") as Color
					_check(iris.b > 1.5 * iris.g and iris.g > iris.r and iris.v < 0.5, "%s: iris azul marino (%s)" % [mat.resource_name, iris])
					_check(pupil.v < 0.1, "%s: pupila negra (%s)" % [mat.resource_name, pupil])
				elif mat.resource_name == "body_a":
					var cape := _texture_color(mat, UV_CAPE)
					var body := _texture_color(mat, UV_BODY)
					var beak := _texture_color(mat, UV_BEAK)
					var spot := _texture_color(mat, UV_SPOT)
					if shiny:
						_check(cape.b > cape.g and cape.g > 2.0 * cape.r, "capa turquesa (%s)" % cape)
						_check(body.g > body.b and body.b > body.r, "cuerpo verde agua (%s)" % body)
						_check(beak.r > beak.g and beak.g > 2.0 * beak.b, "pico limón (%s)" % beak)
					else:
						_check(cape.b > 1.5 * cape.g and cape.g > 1.3 * cape.r, "capa azul (%s)" % cape)
						_check(body.b > body.g and body.g > 1.3 * body.r, "cuerpo celeste (%s)" % body)
						_check(beak.r > 1.1 * beak.g and beak.g > 1.5 * beak.b, "pico amarillo (%s)" % beak)
					_check(spot.v > 0.7 and spot.s < 0.06, "círculos del pecho blancos (%s)" % spot)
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
		if str((p as Dictionary).get("uid", "")) == PIPLUP:
			in_party = true
	_check(in_party, "Piplup (%s) está en el equipo" % PIPLUP)
	for p in partida.call(&"GetPartySummary"):
		if str(p["uid"]) == PIPLUP:
			_check(int(p["hp"]) == MAX_HP and int(p["level"]) == 35, "nivel 35 con %d PS (%s)" % [MAX_HP, p["hp"]])
			_check(Array(p["moves"]) == ["bubble_beam", "peck", "brine", "water_sport"], "sus movimientos (%s)" % [p["moves"]])
	print("  seguidor guardado: ", original)
	_check(bool(partida.call(&"SetFollower", PIPLUP)), "Piplup puede ser seguidor")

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
	_check(bool(follower.get(&"IsActive")), "Piplup aparece")
	var view := follower.get(&"View") as Node3D
	_check(str(view.get(&"SpeciesId")) == "pm0393", "el modelo es pm0393 (%s)" % view.get(&"SpeciesId"))
	var anims := view.get(&"Animations") as AnimationPlayer
	var count := anims.get_animation_list().size() if anims else 0
	print("  clips en el modelo: ", count)
	_check(count == 83, "el glb trae todas las animaciones (%d)" % count)
	_check_materials(view)
	var missing: Array[String] = []
	for clip in ROLE_CLIPS:
		if str(view.call(&"FindClip", clip)).is_empty():
			missing.append(clip)
	var swims: Array[String] = []	# el glb trae otro juego 10xxx (nadando) con los mismos nombres
	for clip in ROLE_CLIPS:
		if not str(view.call(&"FindClip", clip)).begins_with("pm0393_00_00_0"):
			swims.append(clip)
	_check(swims.is_empty(), "ningún rol usa un clip de nadar 10xxx (%s)" % [swims])
	_check(missing.is_empty(), "todos los clips de los roles existen (faltan %s)" % [missing])
	var walk_clip := str(view.call(&"FindClip", "walk01_loop"))
	_check(walk_clip.begins_with("pm0393_00_00_00030"), "una variante, juego 00xxx (%s)" % walk_clip)
	for clip in ["sleep01_start", "sleep01_loop", "sleep01_end", "defaultwait01_loop"]:
		_check(_stretch(view, str(view.call(&"FindClip", clip))) < 1.35, "%s: ningún hueso se estira" % clip)
	_check(anims.get_animation(walk_clip).loop_mode != Animation.LOOP_NONE, "walk en bucle")
	var walk_speed := float(follower.get(&"WalkClipSpeed"))
	var run_speed := float(follower.get(&"RunClipSpeed"))
	print("  velocidad de clip: caminar %.2f m/s, correr %.2f m/s; reposo %d casillas, caminando %.1f" % [walk_speed, run_speed, int(follower.get(&"RestCellsBehind")), float(follower.get(&"WalkCellsBehind"))])
	print("  caja ", follower.get(&"BodyBoxSize"))
	_check(absf(walk_speed - 0.46) < 0.03 and absf(run_speed - 2.30) < 0.1, "0,46 y 2,30 m/s, como en la ficha")
	_check(absf(anims.get_animation(str(view.call(&"FindClip", "turn_l090"))).length - 1.0) < 0.05, "turn_l090 dura 1 s (60 fps)")
	var cry := (follower.get_node(^"Cry") as AudioStreamPlayer).stream
	_check(cry != null and cry.resource_path.ends_with("/pm0393.ogg"), "usa su grito (%s)" % (cry.resource_path if cry else "ninguno"))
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

	await _check_colors()
	partida.call(&"SetFollower", original)
	_check(str(partida.call(&"GetFollower")) == original, "seguidor original restaurado (sin guardar)")
	world.queue_free()
	await process_frame
	_finish()


func _finish() -> void:
	_restore_save()
	print("Piplup seguidor: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
