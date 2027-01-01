extends SceneTree

## «Pokémon voladores» de las Opciones con el seguidor en el mapa (Docs/seguidor_volador.md): con «Siempre» despega al salir del menú y
## ya no pregunta; con «Definir individualmente» vuelve a lo elegido para su línea. Trabaja con una copia de la partida, que borra.
## Uso: GODOT --headless --fixed-fps 60 --path . -s res://Tools/Options/test_flight_option.gd
## Sale con 0 si todo pasa, 1 si algo falla.

const Party := preload("res://Tools/Pokemon/flight_party.gd")
const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
const FOLDER := "user://_test_flight_option"
const SPECIES := "pm0396"

var _failures: Array[String] = []
var _partida: Node
var _ui: Node
var _follower: Node3D


func _initialize() -> void:
	_run.call_deferred()


func _check(ok: bool, message: String) -> void:
	print(("OK   " if ok else "FAIL ") + message)
	if not ok:
		_failures.append(message)


func _wait(condition: Callable, seconds: float) -> bool:
	for i in int(seconds * 60.0):
		if condition.call():
			return true
		await physics_frame
	return false


func _choose(value: String) -> void:
	_ui.call(&"_open_menu")
	_ui.call(&"_on_menu_option_activated", &"options")
	for i in 4:
		await process_frame
	_partida.call(&"SetOption", "flying_pokemon", value)
	for i in 30:
		await physics_frame
	_check(not _follower.get(&"IsChangingFlight"), "dentro de las Opciones el seguidor no se mueve")
	_ui.call(&"_close_menu")


func _settled() -> bool:
	return not _follower.get(&"IsChangingFlight")


func _run() -> void:
	var map_path := MAP
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--map="):
			map_path = arg.trim_prefix("--map=")
	_partida = root.get_node(^"Partida")
	var real_dir := str(_partida.call(&"GetSaveDirectory"))
	_check(str(Party.make(_partida, FOLDER, [SPECIES])).is_empty(), "copia de la partida con %s" % SPECIES)
	_partida.call(&"SetOption", "flying_pokemon", "individual")
	var map := (load(map_path) as PackedScene).instantiate()
	root.add_child(map)
	current_scene = map
	_ui = map.get_node(^"UIRoot")
	await _wait(func() -> bool: return get_first_node_in_group(&"pokemon_follower") != null, 5.0)
	_follower = get_first_node_in_group(&"pokemon_follower")
	# El modelo se carga en segundo plano, en tiempo real: los segundos simulados pasan mucho antes.
	var limit := Time.get_ticks_msec() + 30000
	while Time.get_ticks_msec() < limit and not (_follower.get(&"IsActive") and _follower.get(&"CanChooseFlight") and not _follower.get(&"IsSummoning")):
		await physics_frame
	var ready: bool = _follower.get(&"IsActive") and _follower.get(&"CanChooseFlight")
	_check(ready, "el seguidor está en el mapa")
	await _wait(func() -> bool: return false, 2.0)
	_check(not _follower.get(&"IsFlying"), "empieza caminando")

	await _choose("always")
	_check(await _wait(func() -> bool: return _follower.get(&"IsChangingFlight"), 3.0), "«Siempre»: despega al salir del menú")
	await _wait(_settled, 6.0)
	_check(_follower.get(&"IsFlying") and float(_follower.get(&"FlightHeight")) > 0.3, "y se queda volando (%.2f m)" % _follower.get(&"FlightHeight"))
	_check((_partida.call(&"GetFlyingLines") as PackedStringArray).is_empty(), "sin apuntar su línea como elegida")
	var asked := [false]
	_follower.connect(&"FlightQuestionRequested", func(_name: String, _fly: bool) -> void: asked[0] = true)
	_follower.set(&"_askAfterRoar", true)
	await _wait(func() -> bool: return false, 1.0)
	_check(not asked[0] and not _follower.get(&"_askAfterRoar"), "tras el rugido no pregunta")

	await _choose("individual")
	_check(await _wait(func() -> bool: return _follower.get(&"IsChangingFlight"), 3.0), "«Definir individualmente»: baja al salir del menú")
	await _wait(_settled, 6.0)
	_check(not _follower.get(&"IsFlying") and absf(_follower.get(&"FlightHeight")) < 0.02, "y vuelve a caminar")
	_follower.set(&"_askAfterRoar", true)
	await _wait(func() -> bool: return asked[0], 2.0)
	_check(asked[0], "tras el rugido vuelve a preguntar")

	map.queue_free()
	await process_frame
	Party.restore(_partida, FOLDER, real_dir)
	print("\nRESULTADO: ", "OK" if _failures.is_empty() else "FALLOS %s" % [_failures])
	quit(0 if _failures.is_empty() else 1)
