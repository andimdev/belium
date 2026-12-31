extends SceneTree
## Prueba: descanso y sueño del Pokémon seguidor (Docs/pokemon_3d.md, «Descanso y sueño del seguidor»).
##   GODOT --headless --fixed-fps 60 --path . -s res://Tools/Pokemon/test_follower_rest.gd [-- --only pm0390 | --map]
## Con los tiempos del juego (15 s y 2 min, simulados): idle_1 o idle_2 cada 15 s, dormir a los 2 min, levantarse deprisa al andar, al
## hablarle y con las especies a las que les faltan animaciones. --map: en el mapa principal, con el menú de verdad abierto.
## Trabaja con una copia de la partida en user://_test_rest_N, que borra.

const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
const Contact := preload("res://Tools/Pokemon/test_follower_contact.gd")
## Especie → [tiene idle, tiene sleep]
const CASES := {"pm0390": [true, true], "pm0396": [true, true], "pm0397": [true, true], "pm0398": [true, true], "pm0399": [false, true], "pm0400": [false, true], "pm0401": [true, true], "pm0402": [true, true], "pm0403": [true, true], "pm0404": [true, true], "pm0405": [true, true], "pm0147": [true, true], "pm0148": [true, true], "pm0149": [true, true], "pm0150": [true, true], "pm0442": [true, true], "pm0350": [true, true], "pm0407": [false, true], "pm0009_51": [false, false], "pm0149_51": [false, false], "pm0150_51": [false, false], "pm0150_52": [false, false]}

var _ok := 0
var _fail := 0
var _player: Node3D
var _follower: Node3D
var _view: Node3D
var _clock := 0.0
var _events := []	# [segundo, rol] cada vez que empieza un rol
var _last := ""


func _initialize() -> void:
	_run.call_deferred(OS.get_cmdline_user_args())


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _run(args: PackedStringArray) -> void:
	var partida := root.get_node(^"Partida")
	var real_dir := str(partida.call(&"GetSaveDirectory"))
	var folder := "user://_test_rest_%d" % OS.get_process_id()
	var keys: Array = CASES.keys()
	if "--only" in args:
		keys = [args[args.find("--only") + 1]]
	if "--map" in args:
		keys = ["pm0390"]
	for i in keys.size():
		if i % 6 == 0:	# en el equipo caben 6
			var helper := Contact.new()
			helper.call(&"_make_party", partida, real_dir, folder, keys.slice(i, i + 6))
			_check(int(helper.get(&"_fail")) == 0, "copia de la partida")
			helper.free()
		_check(bool(partida.call(&"SetFollower", "test%04d" % (i % 6))), "%s es el seguidor" % keys[i])
		if "--map" in args:
			await _with_menu()
		else:
			await _species(keys[i], CASES[keys[i]][0], CASES[keys[i]][1])
	partida.call(&"SetSaveDirectory", folder)
	partida.call(&"DeleteSaveFiles")
	DirAccess.remove_absolute(ProjectSettings.globalize_path(folder))
	print("Descanso del seguidor: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)


func _tick() -> void:
	await process_frame
	_clock += root.get_process_delta_time()
	var action := str(_follower.get(&"CurrentAction"))
	if action != _last:
		_last = action
		_events.append([_clock, action])


func _wait(seconds: float) -> void:
	var until := _clock + seconds
	while _clock < until:
		await _tick()


## Espera a que salga y pone a cero la cuenta con un paso.
func _bind(player: Node3D) -> bool:
	_player = player
	_follower = player.get_node(^"PokemonFollower") as Node3D
	var limit := Time.get_ticks_msec() + 25000	# el modelo carga en tiempo real
	while Time.get_ticks_msec() < limit and (not bool(_follower.get(&"IsActive")) or bool(_follower.get(&"IsSummoning"))):
		await process_frame
	_check(bool(_follower.get(&"IsActive")), "sale de la Poké Ball")
	_view = _follower.get(&"View") as Node3D
	return bool(_follower.get(&"IsActive"))


func _go(action: StringName, seconds: float) -> void:
	Input.action_press(action)
	await _wait(seconds)
	Input.action_release(action)


func _restart() -> void:
	await _wait(3.0)
	_clock = float(_follower.get(&"InactiveSeconds"))
	_events.clear()


func _roles(names: Array) -> Array:
	return _events.filter(func(e): return e[1] in names)


func _species(key: String, idle: bool, sleep: bool) -> void:
	print(key)
	var world := Node3D.new()
	root.add_child(world)
	var camera := Camera3D.new()
	world.add_child(camera)
	camera.position = Vector3(0, 8, 8)
	camera.look_at(Vector3.ZERO)
	var player := (load(PLAYER_SCENE) as PackedScene).instantiate() as Node3D
	world.add_child(player)
	await process_frame
	if await _bind(player):
		await _go(&"move_right", 1.5)
		await _restart()
		await _until_asleep(idle, sleep)
		await _wake(sleep)
		if sleep:
			await _talk_asleep()
	world.free()
	await process_frame


func _until_asleep(idle: bool, sleep: bool) -> void:
	await _wait(140.0)
	var idles := _roles(["idle_1", "idle_2"])
	print("  ", _events.map(func(e): return "%.1f %s" % e))
	if idle:
		_check(idles.size() == 7, "7 idle antes de dormir (%d)" % idles.size())
		for i in idles.size():
			_check(absf(idles[i][0] - 15.0 * (i + 1)) < 0.1, "idle a los %d s (%.2f)" % [15 * (i + 1), idles[i][0]])
	else:
		_check(idles.is_empty(), "sin animaciones de idle no hace ninguna")
	var sleeps := _roles(["sleep"])
	if sleep:
		_check(sleeps.size() == 1 and absf(sleeps[0][0] - 120.0) < 0.1, "se duerme a los 2 min, una vez (%s)" % [sleeps])
		_check(str(_view.get(&"CurrentActionPhase")) == "Loop", "queda en el loop de sleep (%s)" % _view.get(&"CurrentActionPhase"))
		await _wait(120.0)
		_check(_last == "sleep" and str(_view.get(&"CurrentActionPhase")) == "Loop", "sigue dormido 2 min después")
	else:
		_check(sleeps.is_empty(), "sin sleep no se duerme")
	if not idle and not sleep:
		_check(_events.is_empty(), "siempre en wait (%s)" % [_events])


func _wake(sleep: bool) -> void:
	var from := _follower.global_position
	var start := _clock
	var up := -1.0
	var end_seen := false
	var slid := 0.0
	Input.action_press(&"move_right")
	while _clock < start + 4.0:
		await _tick()
		if str(_follower.get(&"CurrentAction")) == "sleep":
			end_seen = end_seen or bool(_follower.get(&"IsWakingUp"))
			slid = maxf(slid, _follower.global_position.distance_to(from))
		elif up < 0.0:
			up = _clock - start
	Input.action_release(&"move_right")
	if sleep:
		_check(end_seen, "al andar hace el end de sleep")
		_check(up > 0.3 and up < 0.85, "se levanta deprisa (%.2f s)" % up)
		_check(slid < 0.01, "no se desliza dormido (%.3f m)" % slid)
	_check(_follower.global_position.distance_to(from) > 5.0, "vuelve a seguir al jugador")
	_check(_last in ["walk", "run"], "caminando (%s)" % _last)
	_check(absf(float(_follower.get(&"CurrentCellsBehind")) - float(_follower.get(&"WalkCellsBehind"))) < 0.1, "recupera su distancia al andar (%.2f)" % float(_follower.get(&"CurrentCellsBehind")))
	await _wait(3.0)
	_check(_last == "wait", "en reposo otra vez (%s)" % _last)


## Enter o F mirando al Pokémon dormido: se levanta y entonces ruge; no hay que esperar otros 2 minutos de golpe.
func _talk_asleep() -> void:
	await _wait(125.0)
	_check(_last == "sleep", "dormido antes de hablarle")
	_player.call(&"SetFacing", &"left")
	await _wait(0.2)
	_check(_last == "sleep", "girar en el sitio no lo despierta")
	_events.clear()
	_check(bool(_follower.call(&"TryInteract")), "atiende a Enter/F dormido")
	await _wait(0.1)
	_check(bool(_follower.get(&"IsWakingUp")), "se levanta")
	await _wait(8.0)
	_check(not _roles(["roar"]).is_empty(), "ruge al levantarse (%s)" % [_events])
	_check(_last == "wait", "y se queda despierto (%s)" % _last)


func _with_menu() -> void:
	print("mapa, con el menú abierto")
	var map := (load(MAP) as PackedScene).instantiate() as Node3D
	root.add_child(map)
	for i in 30:
		await process_frame
	if await _bind(map.get_node(^"World/Player3D") as Node3D):
		var ui := map.get_node(^"UIRoot")
		await _wait(1.0)
		ui.call(&"_open_menu")
		_clock = float(_follower.get(&"InactiveSeconds"))
		_events.clear()
		await _wait(125.0)
		print("  ", _events.map(func(e): return "%.1f %s" % e))
		_check(int(ui.call(&"get_interface_mode")) == 1, "el menú sigue abierto")
		_check(_roles(["idle_1", "idle_2"]).size() == 7, "idle con el menú abierto")
		_check(_last == "sleep", "se duerme con el menú abierto (%s)" % _last)
		ui.call(&"_close_menu")
		await _wait(1.0)
		_check(_last == "sleep", "cerrar el menú no lo despierta")
		for action: StringName in [&"move_down", &"move_left", &"move_up", &"move_right"]:
			await _go(action, 0.6)
		await _wait(0.8)
		_check(_last != "sleep", "se despierta al andar (%s)" % _last)
	map.free()
	await process_frame
