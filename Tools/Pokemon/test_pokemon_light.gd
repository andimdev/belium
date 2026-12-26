extends SceneTree
## Prueba de la luz de los Pokémon (visual.light → Source/Pokemon/Appearance/PokemonLight3D.cs).
##   GODOT --headless --path . -s res://Tools/Pokemon/test_pokemon_light.gd
## Con un GlbLayerController y un reloj como los del mapa: se enciende y se apaga con las luces, con su fundido; is_uniform
## false parpadea y true queda fija; calla en la Poké Ball; un Pokémon sin visual.light no tiene luz; tampoco los menús.

const TEST_SPECIES := "res://Resources/Pokemon/species/_test_light.json"
var _ok := 0
var _fail := 0


func _initialize() -> void:
	_run.call_deferred()
	create_timer(90.0).timeout.connect(func():
		_delete_test_species()
		print("Luz: tiempo agotado")
		quit(2))


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _light(view: Node) -> Node3D:
	for n in view.get_children():
		if n.name.begins_with("Light") and not n.is_queued_for_deletion():
			return n as Node3D
	return null


func _view(species: String) -> Node3D:
	var view := (load("res://Source/Pokemon/PokemonView3D.cs") as Script).new() as Node3D
	view.set(&"LoadInBackground", false)
	root.add_child(view)
	view.call(&"ShowSpecies", species, 0)
	return view


## Radio de la luz a ras de suelo: la esfera está en alto.
func _ground_reach(omni: OmniLight3D, view: Node3D) -> float:
	var height := omni.global_position.y - view.global_position.y
	return sqrt(maxf(omni.omni_range * omni.omni_range - height * height, 0.0))


func _flat(v: Vector3) -> float:
	return Vector2(v.x, v.z).length()


func _frames(n: int) -> void:
	for i in n:
		await process_frame


## Energía mínima, máxima y luz del mapa durante unos segundos.
func _sample(light: Node3D, seconds: float) -> Vector2:
	var range_seen := Vector2(INF, -INF)
	var end := Time.get_ticks_msec() + int(seconds * 1000.0)
	while Time.get_ticks_msec() < end:
		await process_frame
		var e := float(light.get(&"CurrentEnergy"))
		range_seen = Vector2(minf(range_seen.x, e), maxf(range_seen.y, e))
	return range_seen


func _run() -> void:
	# Sin mapa: apagada.
	var view := _view("pm0004")
	await _frames(3)
	var light := _light(view)
	_check(light != null, "Charmander tiene luz")
	if light == null:
		_finish()
		return
	_check(not bool(light.get(&"IsLit")), "sin luces de mapa no alumbra")

	# Un mapa: reloj y controlador como los de Hojaverde.
	var map := Node3D.new()
	var clock := TimeOfDay.new()
	clock.name = "Clock"
	clock.game_time_enabled = false
	clock.system_sync = false
	map.add_child(clock)
	clock.current_time = 12.0
	var house := Node3D.new()
	map.add_child(house)
	var map_light := OmniLight3D.new()
	house.add_child(map_light)
	var controller := GlbLayerController.new()
	controller.automatic_window_lights = true
	controller.time_of_day_path = NodePath("../../Clock")
	controller.night_light_paths = [NodePath("..")] as Array[NodePath]
	controller.target = house
	house.add_child(controller)
	root.add_child(map)
	await create_timer(0.8).timeout
	_check(not controller.is_layer_enabled("night_lights") and not bool(light.get(&"IsLit")), "de día, apagada")

	clock.current_time = 17.99
	await _frames(3)
	_check(not bool(light.get(&"IsLit")), "a las 17:59, apagada")
	clock.current_time = 18.0
	await _frames(3)
	_check(map_light.is_visible_in_tree() and bool(light.get(&"IsLit")), "a las 18:00 se enciende a la vez que el mapa")
	_check(float(light.get(&"CurrentEnergy")) < 0.3, "empieza con un fundido")
	await create_timer(1.5).timeout
	var omni := light.get_node(^"Omni") as OmniLight3D
	var reach := _ground_reach(omni, view)
	_check(absf(reach - 2.0) < 0.5, "llega a sus metros en el suelo (%.2f)" % reach)
	_check(light.find_children("*", "Light3D", true, false).size() == 1, "es una sola luz")
	_check(_flat(omni.global_position - view.global_position) < 0.01, "sin jugador, sale del Pokémon")
	# Siguiendo a alguien: sigue saliendo del Pokémon, pero alcanza también por delante del jugador.
	var leader := Node3D.new()
	root.add_child(leader)
	view.set(&"LightFocus", leader)
	for case in [[2.0, 2.0], [2.0, 3.0], [3.5, 2.0], [3.5, 3.0], [7.0, 3.0], [12.0, 4.0], [12.0, 6.0]]:
		light.set(&"_area", case[0])
		leader.global_position = Vector3(0, 0, case[1])
		await _frames(2)
		var ahead := omni.global_position.z
		var label := "área %.1f m, jugador a %.0f m" % case
		var front := ahead + _ground_reach(omni, view) - float(case[1])
		print("  %s: foco a %.2f m del Pokémon, llega %.2f m por delante del jugador, altura %.2f" % [label, ahead, front, omni.global_position.y])
		_check(ahead < case[1] * 0.3, label + ": sale del Pokémon")
		_check(front > case[0] * 0.2, label + ": alumbra por delante del jugador")
	light.set(&"_area", 2.0)
	leader.queue_free()
	await _frames(3)
	_check(_flat(omni.global_position - view.global_position) < 0.01, "si se va el jugador, vuelve al Pokémon")
	_check(is_zero_approx((view.get_node(^"Fire0/Glow") as OmniLight3D).light_energy), "sustituye a la luz tenue de la llama")
	var seen := await _sample(light, 3.0)
	print("  is_uniform false: energía %.2f a %.2f" % [seen.x, seen.y])
	_check(seen.y > seen.x * 1.25, "is_uniform false: la intensidad varía")

	var body := (view.get(&"Model") as Node).find_children("*", "MeshInstance3D", true, false)[0] as MeshInstance3D
	body.material_overlay = StandardMaterial3D.new()
	await _frames(2)
	_check(not bool(light.get(&"IsLit")), "en la Poké Ball no alumbra")
	body.material_overlay = null
	await create_timer(0.8).timeout
	_check(bool(light.get(&"IsLit")), "fuera, vuelve a alumbrar")

	clock.current_time = 7.0
	await _frames(3)
	_check(bool(light.get(&"IsLit")), "a las 07:00 empieza a apagarse con el fundido del mapa")
	await create_timer(1.5).timeout
	_check(not map_light.is_visible_in_tree() and not bool(light.get(&"IsLit")), "queda apagada como el mapa")
	_check((view.get_node(^"Fire0/Glow") as OmniLight3D).light_energy > 0.0, "de día la llama conserva su luz tenue")

	# is_uniform true en un Pokémon sin fuego: Bulbasaur con una luz azul, en un json de prueba que se borra al final.
	clock.current_time = 22.0
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string("res://Resources/Pokemon/species/pm0001.json"))
	data["visual"]["model"] = "res://Resources/Pokemon/3D/pm0001/pm0001.glb"
	data["visual"]["light"] = {"emits_light": true, "area_m": 3, "strength": "high", "colors": ["blue"], "is_uniform": true}
	var file := FileAccess.open(TEST_SPECIES, FileAccess.WRITE)
	file.store_string(JSON.stringify(data))
	file.close()
	view.call(&"ShowSpecies", TEST_SPECIES.get_file().get_basename(), 0)
	await create_timer(2.0).timeout
	light = _light(view)
	_check(light != null and bool(light.get(&"IsLit")), "un Pokémon sin fuego también alumbra")
	if light != null:
		omni = light.get_node(^"Omni") as OmniLight3D
		seen = await _sample(light, 2.0)
		_check(is_equal_approx(seen.x, seen.y), "is_uniform true: intensidad fija (%.3f a %.3f)" % [seen.x, seen.y])
		_check(absf(_ground_reach(omni, view) - 3.0) < 0.01, "is_uniform true: área fija")
		_check(omni.light_color.b > omni.light_color.r, "del color del json")
		_check(_flat(omni.global_position - view.global_position) < 0.01, "sale del Pokémon")

	view.call(&"ShowSpecies", "pm0001", 0)
	await _frames(3)
	_check(_light(view) == null, "un Pokémon sin visual.light no tiene luz")
	view.call(&"ShowSpecies", "pm0005", 0)
	await create_timer(1.0).timeout
	light = _light(view)
	_check(light != null and bool(light.get(&"IsLit")), "Charmeleon alumbra")

	var stage_view := (load("res://Source/Pokemon/PokemonView3D.cs") as Script).new() as Node3D
	stage_view.set(&"LoadInBackground", false)
	stage_view.set(&"EmitsMapLight", false)
	root.add_child(stage_view)
	stage_view.call(&"ShowSpecies", "pm0004", 0)
	await _frames(3)
	_check(_light(stage_view) == null, "en los menús no hay luz")

	view.queue_free()
	stage_view.queue_free()
	map.queue_free()
	await process_frame
	_finish()


func _delete_test_species() -> void:
	if FileAccess.file_exists(TEST_SPECIES):
		DirAccess.remove_absolute(ProjectSettings.globalize_path(TEST_SPECIES))


func _finish() -> void:
	_delete_test_species()
	print("Luz: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
