extends SceneTree

## Prueba headless del clima y las estaciones (autoload Clima, Source/Weather) sobre el mapa principal. Trabaja en
## user://WeatherTest_v1 y la borra al terminar: no toca user://Saved.
## Uso: GODOT --headless --path . --fixed-fps 30 -s res://Tools/Weather/test_weather_v1.gd [-- <mapa>]
## Sale con 0 si todo pasa, 1 si algo falla. Las capturas se hacen con capture_weather.gd.
##  1) calendario: fecha de la partida, hora única con Sky3D, medianoche, estación y tramos
##  2) teclas: estaciones I J K L, climas F2-F7 y 1-7, condiciones de cada clima y Mayús para saltárselas
##  3) estación de los modelos: variante de los árboles y capa de nieve en todas las zonas cargadas
##  4) pronóstico de 7 días, boletín, eventos de historia, clima de combate y temperatura
##  5) guardar y volver a cargar: misma fecha y mismos frentes
##  6) rayos: nunca dos en menos de un segundo
##  7) luces y luciérnagas: horario de cada estación
##  8) cambio de viento: dura entre 2,5 y 5 s y nada se mueve más deprisa que con el viento más fuerte de los dos
##  9) al salir del mapa el cielo queda como en la escena

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
const TEST_DIR := "user://WeatherTest_v1"

var _failures := 0
var _clima: Node
var _partida: Node
var _map: Node
var _seasons_heard: Array[String] = []


func _init() -> void:
	_run.call_deferred()


func _check(ok: bool, message: String) -> void:
	print(("OK   " if ok else "FAIL ") + message)
	if not ok:
		_failures += 1


func _frames(count: int) -> void:
	for i in count:
		await process_frame


func _status() -> Dictionary:
	return _clima.call(&"GetStatus")


func _press(key: Key, shift := false) -> void:
	for pressed: bool in [true, false]:
		var event := InputEventKey.new()
		event.physical_keycode = key
		event.keycode = key
		event.shift_pressed = shift
		event.pressed = pressed
		Input.parse_input_event(event)
		await _frames(1)
	await _frames(1)


func _open_map(path: String) -> void:
	_map = (load(path) as PackedScene).instantiate()
	root.add_child(_map)
	current_scene = _map
	await _frames(20)


func _close_map() -> void:
	_map.queue_free()
	await _frames(3)


func _run() -> void:
	_clima = root.get_node_or_null(^"Clima")
	_partida = root.get_node_or_null(^"Partida")
	_check(_clima != null and _partida != null, "existen los autoloads Clima y Partida")
	if _clima == null or _partida == null:
		quit(1)
		return
	_partida.call(&"SetSaveDirectory", TEST_DIR)
	_partida.call(&"DeleteSaveFiles")
	_partida.call(&"LoadOrCreate")
	_clima.connect(&"SeasonChanged", func(season: String) -> void: _seasons_heard.append(season))
	_check(_status().is_empty(), "sin mapa no hay estado")

	var args := OS.get_cmdline_user_args()
	var map_path := args[0] if not args.is_empty() else MAP
	await _open_map(map_path)
	await _test_calendar()
	await _test_keys()
	await _test_models()
	await _test_forecast()
	await _test_night_hours()
	await _test_wind_change()
	await _test_save(map_path)
	await _test_lightning()
	await _test_restore()

	_partida.call(&"DeleteSaveFiles")
	DirAccess.remove_absolute(ProjectSettings.globalize_path(TEST_DIR))
	print("CLIMA_V1: %s" % ("todo correcto" if _failures == 0 else "%d fallos" % _failures))
	quit(0 if _failures == 0 else 1)


func _tod() -> Node:
	return _map.get_node(^"Sky/TimeOfDay")


func _test_calendar() -> void:
	var s := _status()
	_check(s["season"] == "spring" and s["day"] == 1 and s["hour"] == 8, "la partida nueva empieza en primavera, día 1, 08:00")
	_check(s["weekday_name"] == "Lunes", "el primer día es lunes")
	_check(absf(_tod().get(&"current_time") - _clima.call(&"GetHour")) < 0.02, "Sky3D y el calendario tienen la misma hora")
	_tod().set(&"current_time", 23.999)
	# El calendario sigue el tiempo real, no el de los fotogramas.
	var start := Time.get_ticks_msec()
	while Time.get_ticks_msec() - start < 600:
		await process_frame
	s = _status()
	_check(s["day"] == 2 and s["hour"] == 0, "a medianoche empieza el día 2 (%s, %02d:%02d)" % [s["day"], s["hour"], s["minute"]])
	_check(s["weekday_name"] == "Martes", "y es martes")
	for slot: Array in [[5.0, "morning"], [11.0, "day"], [17.5, "dusk"], [21.0, "night"], [4.0, "night"]]:
		_tod().set(&"current_time", slot[0])
		await _frames(4)
		_check(_status()["slot"] == slot[1], "a las %.1f es %s" % slot)


func _test_keys() -> void:
	for pair: Array in [[KEY_J, "autumn"], [KEY_K, "winter"], [KEY_I, "summer"], [KEY_L, "spring"]]:
		await _press(pair[0])
		_check(_status()["season"] == pair[1], "tecla %s: %s" % [OS.get_keycode_string(pair[0]), pair[1]])
	_check(_seasons_heard.has("winter"), "la señal SeasonChanged avisa")
	_tod().set(&"current_time", 12.0)
	await _frames(4)
	# Estación en la que se prueba, tecla, clima esperado.
	var cases := [
		[KEY_L, KEY_F2, "clear"], [KEY_L, KEY_F3, "cloudy"], [KEY_L, KEY_F4, "showers"], [KEY_J, KEY_F5, "rain"],
		[KEY_I, KEY_F6, "heavy_rain"], [KEY_I, KEY_F7, "storm"], [KEY_I, KEY_1, "thunderstorm"], [KEY_K, KEY_2, "fog"],
		[KEY_J, KEY_3, "hail"], [KEY_K, KEY_4, "snow"], [KEY_L, KEY_6, "windy"],
	]
	for case: Array in cases:
		await _press(case[0])
		await _press(case[1])
		_check(_status()["weather"] == case[2], "tecla %s: %s" % [OS.get_keycode_string(case[1]), case[2]])
	var refused := [
		[KEY_K, KEY_F5, "rain"], [KEY_I, KEY_4, "snow"], [KEY_J, KEY_2, "fog"], [KEY_L, KEY_3, "hail"], [KEY_J, KEY_F7, "storm"],
		[KEY_K, KEY_5, "blizzard"], [KEY_I, KEY_6, "windy"], [KEY_L, KEY_7, "sandstorm"],
	]
	for case: Array in refused:
		await _press(case[0])
		await _press(KEY_F2)
		await _press(case[1])
		_check(_status()["weather"] == "clear", "%s se rechaza en %s" % [case[2], _status()["season"]])
		await _press(case[1], true)
		_check(_status()["weather"] == case[2], "%s se fuerza con Mayús" % case[2])
	await _press(KEY_L)
	await _press(KEY_F3)
	await _press(KEY_6)
	_check(_status()["weather"] == "cloudy" and _status()["windy"], "ventoso se combina con nublado")
	await _press(KEY_9)
	_check(_status()["slot"] == "dusk", "la tecla 9 salta al tramo siguiente")
	_tod().set(&"current_time", 12.0)
	await _frames(4)


func _visible_layer(controller: Node, layer: String) -> int:
	var count := 0
	for node: Node3D in controller.call(&"get_layer_nodes", layer):
		count += int(node.visible)
	return count


func _test_models() -> void:
	var zones: Array[Node] = get_nodes_in_group(&"glb_layers")
	_check(zones.size() >= 3, "hay controladores de capas cargados (%d)" % zones.size())
	for pair: Array in [[KEY_J, "autumn", false], [KEY_L, "spring", false], [KEY_K, "default", true], [KEY_I, "default", false]]:
		await _press(pair[0])
		await _frames(2)
		var wrong_season := 0
		for controller: Node in get_nodes_in_group(&"glb_layers"):
			if (controller.get(&"variant_groups") as Dictionary).has("season"):
				wrong_season += int(controller.call(&"get_variant", "season") != pair[1])
		_check(wrong_season == 0, "todos los árboles en variante %s" % pair[1])
		_check_snow(true, pair[2])
	# Las casas tienen nieve todo el invierno, nieve o no, y en las demás estaciones solo mientras nieva (forzada).
	for step: Array in [[KEY_K, KEY_F2, false, true, true], [KEY_K, KEY_4, false, true, true], [KEY_K, KEY_2, false, true, true],
			[KEY_K, KEY_5, true, true, true], [KEY_I, KEY_4, true, false, true], [KEY_I, KEY_F2, false, false, false],
			[KEY_J, KEY_4, true, false, true], [KEY_J, KEY_F2, false, false, false], [KEY_L, KEY_4, true, false, true],
			[KEY_L, KEY_F2, false, false, false]]:
		await _press(step[0])
		await _press(step[1], step[2])
		await _frames(120)
		_check_snow(true, step[3])
		_check_snow(false, step[4])
	await _press(KEY_K)
	_check(is_equal_approx(_clima.call(&"GetSnowCover", "leaftown"), 0.4), "nieve de Hojaverde: 0,40")
	_check(is_equal_approx(_clima.call(&"GetSnowCover", "sandgem_town"), 0.15), "nieve de Pueblo Arena: 0,15")


## Todas las capas de nieve de los árboles, o las de las casas, están como se espera y con el material de su modelo.
func _check_snow(trees: bool, expected: bool) -> void:
	var layers := 0
	var wrong := 0
	for controller: Node in get_nodes_in_group(&"glb_layers"):
		for node: Node3D in controller.call(&"get_layer_nodes", "snow"):
			var override: Material = node.get(&"material_override")
			var material: Material = override
			if material == null:
				material = (node as MeshInstance3D).get_active_material(0) if node is MeshInstance3D \
						else (node as MultiMeshInstance3D).multimesh.mesh.surface_get_material(0)
			var is_tree := material is ShaderMaterial
			if is_tree != trees:
				continue
			layers += 1
			wrong += int(node.visible != expected)
			if not is_tree:
				wrong += int(override != null or (expected and (node as GeometryInstance3D).transparency > 0.0))
	_check(layers > 0 and wrong == 0, "%d capas de nieve de %s %s" % [layers, "árboles" if trees else "casas", "visibles" if expected else "ocultas"])


func _test_forecast() -> void:
	await _press(KEY_I)
	await _press(KEY_0)
	var news: Array = _clima.call(&"GetForecastNews")
	_check(news.size() >= 10 and news.size() % 5 == 0, "el boletín da 5 días por zona (%d entradas)" % news.size())
	_check(news == _clima.call(&"GetForecastNews"), "verlo dos veces da lo mismo")
	var id: String = _clima.call(&"StartStoryWeather", "thunderstorm", PackedStringArray(), 0.0, 0)
	await create_timer(0.3).timeout
	_check(id != "" and _status()["weather"] == "thunderstorm", "un evento de historia manda sobre el pronóstico")
	_check(_clima.call(&"GetBattleWeather")["weather"] == "rain", "en combate la tormenta es lluvia")
	_check(_clima.call(&"EndStoryWeather", id), "el evento se puede terminar")
	await _press(KEY_K)
	for level in 3:
		await _press(KEY_2)
		var accuracy: float = _clima.call(&"GetBattleWeather")["accuracy"]
		_check(is_equal_approx(accuracy, 0.9 - 0.1 * level), "la niebla %d deja la precisión en %.1f" % [level + 1, accuracy])
	var cold: int = _status()["temperature"]
	await _press(KEY_I)
	var warm: int = _status()["temperature"]
	_check(warm > cold + 15, "a la misma hora el verano (%d °C) es más cálido que el invierno (%d °C)" % [warm, cold])
	await _press(KEY_0)


func _fronts() -> String:
	var path: String = _partida.call(&"GetJsonPath")
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(path))
	return JSON.stringify(data["world"]["weather"])


func _test_save(map_path: String) -> void:
	await _press(KEY_J)
	_tod().set(&"current_time", 14.5)
	await _frames(5)
	_check(_partida.call(&"SaveFromMap", _map), "la partida se guarda")
	var before := _status()
	var saved := _fronts()
	_check(saved.contains("planned_until"), "el pronóstico está en el archivo")
	await _close_map()
	_check(_status().is_empty(), "al cerrar el mapa se detiene")
	_partida.call(&"LoadOrCreate")
	await _open_map(map_path)
	var after := _status()
	_check(after["season"] == "autumn" and after["day"] == before["day"] and after["hour"] == 14, "vuelve a otoño, mismo día, 14:3x")
	_check(after["weather"] == before["weather"], "y con el mismo clima (%s)" % after["weather"])
	_partida.call(&"SaveFromMap", _map)
	_check(_fronts() == saved, "cargar no cambia el pronóstico")


func _test_lightning() -> void:
	var light := _map.get_node(^"Weather/Lightning") as DirectionalLight3D
	await _press(KEY_I)
	await _press(KEY_1)
	var flashes := 0
	var shortest := INF
	var last := -INF
	var brightest := 0.0
	var time := 0.0
	var was_on := false
	while time < 45.0:
		await process_frame
		time += root.get_process_delta_time()
		brightest = maxf(brightest, light.light_energy if light.visible else 0.0)
		if light.visible and not was_on:
			flashes += 1
			shortest = minf(shortest, time - last)
			last = time
		was_on = light.visible
	_check(flashes >= 2, "la tormenta eléctrica tiene rayos (%d en 45 s)" % flashes)
	_check(shortest > 1.0, "nunca más de uno por segundo (el menor intervalo fue %.1f s)" % shortest)
	_clima.call(&"SetSoftFlashes", true)
	time = 0.0
	var softest := 0.0
	while time < 25.0:
		await process_frame
		time += root.get_process_delta_time()
		softest = maxf(softest, light.light_energy if light.visible and time > 2.0 else 0.0)
	_check(softest < 0.25 * maxf(brightest, 0.4), "la opción de destellos suaves los baja (%.2f frente a %.2f)" % [softest, brightest])
	_clima.call(&"SetSoftFlashes", false)


func _lights_at(hour: float) -> int:
	_tod().set(&"current_time", hour)
	await _frames(4)
	var on := 0
	var total := 0
	for controller: Node in get_nodes_in_group(&"glb_layers"):
		if controller.get(&"automatic_window_lights"):
			total += 1
			on += int(controller.call(&"is_layer_enabled", "night_lights"))
	return -1 if total == 0 else (1 if on == total else (0 if on == 0 else 2))


func _test_night_hours() -> void:
	var fireflies := _map.find_child("Fireflies", true, false)
	# Tecla, luces encendidas y apagadas, luciérnagas desde y hasta (vacío = no hay).
	for season: Array in [
		[KEY_L, 20.0, 9.0, 21.0, 6.5], [KEY_I, 19.75, 8.75, 20.75, 5.0 + 40.0 / 60.0],
		[KEY_J, 20.5, 9.5, 22.0, 7.0 + 50.0 / 60.0], [KEY_K, 19.25, 8.5],
	]:
		await _press(season[0])
		await _press(KEY_F2)
		await _frames(180)  # si la estación empezó con lluvia, las luciérnagas esperan a que termine de irse
		var seen: Array[int] = []
		for hour: float in [season[1] - 0.05, season[1] + 0.02, season[2] - 0.05, season[2] + 0.02]:
			seen.append(await _lights_at(hour))
		_check(seen == [0, 1, 1, 0], "%s: luces de %.2f a %.2f" % [_status()["season_name"], season[1], season[2]])
		if fireflies == null:
			continue
		if season.size() == 3:
			_check(fireflies.get(&"Sheltered"), "sin luciérnagas")
		else:
			_check(not fireflies.get(&"Sheltered") and is_equal_approx(fireflies.get(&"StartHour"), season[3]) and is_equal_approx(fireflies.get(&"EndHour"), season[4]),
				"luciérnagas de %.2f a %.2f" % [season[3], season[4]])


func _test_wind_change() -> void:
	var wind := root.get_node(^"Viento")
	_map.process_mode = Node.PROCESS_MODE_DISABLED	# que Clima no cambie el viento a mitad de la prueba
	_clima.process_mode = Node.PROCESS_MODE_DISABLED
	for change: Array in [[0.0, 2.0], [2.0, 0.0]]:
		wind.call(&"set_level", change[0], true)
		wind.set(&"line_cycles", 5000.0)	# como tras horas de juego: aquí es donde se aceleraba
		await _frames(2)
		var limits := {}
		for level: float in change:
			wind.call(&"set_level", level, true)
			for key: StringName in [&"line_speed", &"speed"]:
				limits[key] = maxf(limits.get(key, 0.0), wind.call(&"get_value", key))
			limits[&"cycles"] = maxf(limits.get(&"cycles", 0.0), 1.0 / wind.call(&"get_value", &"line_lifetime"))
		wind.call(&"set_level", change[0], true)
		wind.call(&"set_level", change[1])
		var elapsed := 0.0
		var settled := -1.0
		var too_fast := 0
		while elapsed < 7.0:
			var before: Array = [wind.get(&"line_offset"), wind.get(&"wind_time"), wind.get(&"line_cycles")]
			await process_frame
			var delta := root.get_process_delta_time()
			elapsed += delta
			too_fast += int((wind.get(&"line_offset") - before[0]).length() > limits[&"line_speed"] * delta * 1.02 + 0.001)
			too_fast += int(wind.get(&"wind_time") - before[1] > limits[&"speed"] * delta * 1.02 + 0.001)
			too_fast += int(wind.get(&"line_cycles") - before[2] > limits[&"cycles"] * delta * 1.02 + 0.001)
			if settled < 0.0 and absf(wind.call(&"get_level") - change[1]) < 0.04:
				settled = elapsed
		_check(settled > 2.5 and settled < 5.0, "el viento pasa de %.0f a %.0f en %.1f s" % [change[0], change[1], settled])
		_check(too_fast == 0, "sin acelerones por el camino")
	_clima.process_mode = Node.PROCESS_MODE_INHERIT
	_map.process_mode = Node.PROCESS_MODE_INHERIT


func _test_restore() -> void:
	var environment := (_map.get_node(^"Sky") as WorldEnvironment).environment
	var during := environment.background_energy_multiplier
	await _close_map()
	_check(environment.background_energy_multiplier > during, "al salir, el cielo recupera su luz (%.2f → %.2f)" % [
		during, environment.background_energy_multiplier])
