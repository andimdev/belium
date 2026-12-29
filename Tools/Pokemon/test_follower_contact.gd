extends SceneTree
## Prueba: ningún Pokémon seguidor toca a Cynthia y todos van a la distancia de follower_reach.json (Docs/pokemon_3d.md, «Distancia del
## seguidor»). Mide en cada fotograma la distancia real entre la malla, con su animación, y Cynthia (un cilindro de 0,35 m):
##   GODOT --headless --fixed-fps 60 --path . -s res://Tools/Pokemon/test_follower_contact.gd [-- --part 0/8] [--only pm0009] [--out <archivo.json>] [--cells <archivo.json>]
## En línea recta caminando y corriendo, en esquinas a ambos lados, al parar (también con el Pokémon aún en la esquina), al rugir y al dar
## la vuelta hacia él (toque y tecla mantenida). Con --fixed-fps el tiempo es simulado: va más rápido que el real y sale siempre igual.
## --cells usa otras casillas ({"pm0009": [reposo, andar]}) para comparar. Trabaja con copias de la partida en user://_test_contact_N, que borra.
## Las filas _flying se prueban volando.
## Con todos tarda unos 4 minutos: lanzar las 8 partes a la vez (40 s).

const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const Measure := preload("res://Tools/Pokemon/measure_follower_reach.gd")
const PLAYER_RADIUS := 0.35
const PLAYER_HEIGHT := 1.6	# lo que pasa por encima de su cabeza (alas) no la toca
## Al dar la vuelta con la tecla mantenida Cynthia pasa por donde está el Pokémon: solo se mide. Las esquinas se miden y su tope es CORNER_MIN.
const LIMITS := {"reposo": 0.10, "rugir": -0.20, "andar": 0.80, "correr": 0.80, "parar": 0.0, "toque": 0.05}
const CORNER_MIN := {"esquina_andar": 0.0, "esquina_correr": 0.0, "parar_esquina": -0.2}	# al pararse en una esquina, un roce de unos fotogramas

var _ok := 0
var _fail := 0
var _player: Node3D
var _follower: Node3D
var _parts := []
var _row := {}
var _stage := ""


func _initialize() -> void:
	_run.call_deferred(OS.get_cmdline_user_args())


func _arg(args: PackedStringArray, key: String, fallback: String) -> String:
	return args[args.find(key) + 1] if key in args else fallback


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _run(args: PackedStringArray) -> void:
	var part := _arg(args, "--part", "0/1").split("/")
	var only := _arg(args, "--only", "")
	var other: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(_arg(args, "--cells", ""))) if "--cells" in args else {}
	var keys: Array = (JSON.parse_string(FileAccess.get_file_as_string("res://Resources/Pokemon/3D/follower_reach.json")) as Dictionary).keys()
	keys = keys.filter(func(k): return only == "" or k in only.split(","))
	var mine := []
	for i in keys.size():
		if i % int(part[1]) == int(part[0]):
			mine.append(keys[i])
	var partida := root.get_node(^"Partida")
	var real_dir := str(partida.call(&"GetSaveDirectory"))
	var folder := "user://_test_contact_%s" % str(OS.get_process_id())
	var result := {}
	for start in range(0, mine.size(), 6):
		var six := mine.slice(start, start + 6)
		_make_party(partida, real_dir, folder, six)
		await _world(partida, six, other, result)
	partida.call(&"SetSaveDirectory", folder)
	partida.call(&"DeleteSaveFiles")
	DirAccess.remove_absolute(ProjectSettings.globalize_path(folder))
	if "--out" in args:
		var file := FileAccess.open(_arg(args, "--out", ""), FileAccess.WRITE)
		file.store_string(JSON.stringify(result, " "))
		file.close()
	print("Contacto con el jugador: %d Pokémon, %d correctas, %d fallos" % [result.size(), _ok, _fail])
	quit(0 if _fail == 0 and result.size() == mine.size() else 1)


## Copia de la partida con esos Pokémon en el equipo.
func _make_party(partida: Node, real_dir: String, folder: String, keys: Array) -> void:
	var json := folder + "/partida.json"
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(folder))
	partida.call(&"SetSaveDirectory", real_dir)
	var error := str(partida.call(&"ConvertDatToJson", partida.call(&"GetDatPath"), json))
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(json))
	var model: Dictionary = data["character"]["party"][0]
	var party := []
	for i in keys.size():
		var bits: PackedStringArray = str(keys[i]).trim_suffix("_flying").trim_suffix("_female").split("_")
		var pokemon := model.duplicate(true)
		pokemon.merge({"uid": "test%04d" % i, "species": bits[0], "form": int(bits[1]) if bits.size() > 1 else 0, "shiny": false,
			"gender": "f" if "_female" in keys[i] else "m", "hp": 30, "held_item": ""}, true)
		party.append(pokemon)
	data["character"]["party"] = party
	data["character"]["follower"] = "test0000"
	var integers := RegEx.create_from_string("(-?\\d+)\\.0(?=[,\\s}\\]])")	# JSON da decimales a los enteros
	var file := FileAccess.open(json, FileAccess.WRITE)
	file.store_string(integers.sub(JSON.stringify(data, "  "), "$1", true))
	file.close()
	error += str(partida.call(&"ConvertJsonToDat", json, folder + "/partida.dat"))
	_check(error.is_empty(), "copia de la partida (%s)" % error)
	partida.call(&"SetSaveDirectory", folder)
	partida.call(&"LoadOrCreate")


func _world(partida: Node, keys: Array, other: Dictionary, result: Dictionary) -> void:
	for i in keys.size():
		partida.call(&"SetFollower", "test%04d" % i)
		partida.call(&"SetSpeciesFlying", str(keys[i]).get_slice("_", 0), str(keys[i]).ends_with("_flying"))
		var world := Node3D.new()
		root.add_child(world)
		var camera := Camera3D.new()
		world.add_child(camera)
		camera.position = Vector3(0, 8, 8)
		camera.look_at(Vector3.ZERO)
		_player = (load(PLAYER_SCENE) as PackedScene).instantiate() as Node3D
		world.add_child(_player)
		await process_frame
		_follower = _player.get_node(^"PokemonFollower") as Node3D
		var limit := Time.get_ticks_msec() + 20000	# el modelo carga en tiempo real, no simulado
		while Time.get_ticks_msec() < limit and (not bool(_follower.get(&"IsActive")) or bool(_follower.get(&"IsSummoning"))):
			await process_frame
		_check(bool(_follower.get(&"IsActive")), "%s sale" % keys[i])
		if bool(_follower.get(&"IsActive")):
			if other.has(keys[i]):
				_follower.set(&"_restCells", int(other[keys[i]][0]))
				_follower.set(&"_walkCells", float(other[keys[i]][1]))
				_player.call(&"SetFacing", &"down")
				_follower.call(&"ResetTrail")
			await _measure(keys[i])
			result[keys[i]] = _row
		world.free()
		await process_frame


func _measure(key: String) -> void:
	_parts = Measure._parts(_follower.get(&"View"))
	_row = {"casillas": [_follower.get(&"RestCellsBehind"), _follower.get(&"WalkCellsBehind")]}
	await _still("reposo", 60)
	_follower.call(&"Roar")
	await process_frame
	for n in 900:
		if str(_follower.get(&"CurrentAction")) != "roar":
			break
		await _tick("rugir")
	await _still("", 30)
	for pace in ["andar", "correr"]:
		if pace == "correr":
			Input.action_press(&"run")
		await _go(&"move_right", 90, "")	# arranca, gira y toma su distancia
		await _go(&"move_right", 90, pace)
		for turn in [&"move_up", &"move_right", &"move_down", &"move_right"]:	# a la izquierda y a la derecha
			await _go(turn, 150 if pace == "andar" else 100, "esquina_" + pace)
		await _go(&"move_right", 0, "")
		await _still("parar", 90)
		# Parar una, dos y tres casillas después de la esquina: el Pokémon queda antes de ella o en ella.
		for steps in [1, 2, 3]:
			var turn := &"move_up" if steps % 2 == 1 else &"move_down"
			await _go(&"move_right", 100, "")
			await _steps(turn, steps)
			await _still("parar_esquina", 100)
		await _go(&"move_right", 120, "")
		Input.action_release(&"run")
		await _still("", 90)
	await _tap(&"move_left")
	await _still("toque", 40)
	await _go(&"move_right", 90, "")
	await _still("", 90)
	await _go(&"move_left", 150, "vuelta")
	await _still("", 60)
	var line := "%s %s/%s " % [key, _row["casillas"][0], _row["casillas"][1]]
	for stage in _row:
		if stage != "casillas":
			line += "  %s %.2f%s" % [stage, _row[stage][0], " (%d fot.)" % _row[stage][1] if _row[stage][1] > 0 else ""]
	print(line)
	for stage in LIMITS:
		_check(_row[stage][0] >= LIMITS[stage], "%s, %s: a %.2f m de Cynthia" % [key, stage, _row[stage][0]])
	for stage in CORNER_MIN:
		_check(_row[stage][0] >= CORNER_MIN[stage], "%s, %s: a %.2f m de Cynthia" % [key, stage, _row[stage][0]])
	_check(_row["parar_esquina"][1] <= 15, "%s: la roza %d fotogramas al pararse en una esquina" % [key, _row["parar_esquina"][1]])


func _go(action: StringName, frames: int, stage: String) -> void:
	Input.action_press(action)
	for n in frames:
		await _tick(stage)
	Input.action_release(action)


## Pasos contados: suelta la tecla en cuanto empieza el último.
func _steps(action: StringName, count: int) -> void:
	var done := [0]
	var on_step := func(_a, _b, _c): done[0] += 1
	_player.connect(&"GridStepStarted", on_step)
	while bool(_player.get(&"IsStepping")):
		await _tick("")
	done[0] = 0
	Input.action_press(action)
	for n in 300:
		if done[0] >= count:
			break
		await _tick("parar_esquina")
	Input.action_release(action)
	_player.disconnect(&"GridStepStarted", on_step)


func _tap(action: StringName) -> void:
	Input.action_press(action)
	await _tick("toque")
	await _tick("toque")
	Input.action_release(action)


func _still(stage: String, frames: int) -> void:
	for n in 60:	# a que termine el paso en curso y el Pokémon llegue a su sitio
		if not bool(_player.get(&"IsStepping")):
			break
		await _tick(stage)
	for n in frames:
		await _tick(stage)


## Un fotograma: hueco mínimo entre la malla y Cynthia, y cuántos fotogramas la toca.
func _tick(stage: String) -> void:
	await process_frame
	if stage.is_empty():
		return
	var at: Vector3 = _player.call(&"GetVisualPosition")
	var best := INF
	for points in Measure._points(_parts):
		for p in points:
			if p.y - at.y < PLAYER_HEIGHT:
				best = minf(best, Vector2(p.x - at.x, p.z - at.z).length_squared())
	var gap := sqrt(best) - PLAYER_RADIUS
	var seen: Array = _row.get(stage, [INF, 0])
	_row[stage] = [minf(seen[0], gap), seen[1] + (1 if gap < 0.0 else 0)]
