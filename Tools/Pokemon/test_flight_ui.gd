extends SceneTree
## Prueba de la pregunta del seguidor volador en el mapa y con las teclas de verdad (Docs/seguidor_volador.md):
##   GODOT --headless --path . -s res://Tools/Pokemon/test_flight_ui.gd
## Enter y F, los dos textos, el orden de las opciones, mote con marcas de formato, Cynthia quieta y luego libre, el menú que no se abre, el
## que no puede elegir y el menú abierto justo al acabar el rugido. Trabaja con una copia de la partida, que borra.

const Party := preload("res://Tools/Pokemon/flight_party.gd")
const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
const FLY := "¿Quieres que %s empiece a seguirte volando?"
const WALK := "¿Quieres que %s empiece a seguirte caminando?"
const NICKNAME := "Al_a *d'"

var _ok := 0
var _fail := 0
var _ui: Node
var _player: Node3D
var _follower: Node3D
var _runner: Node
var _partida: Node


func _initialize() -> void:
	_run.call_deferred()
	create_timer(170.0).timeout.connect(func():
		print("Pregunta en el mapa: tiempo agotado")
		quit(2))


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _frames(count: int) -> void:
	for i in count:
		await physics_frame
		await process_frame


func _press(code: Key) -> void:
	for pressed: bool in [true, false]:
		var event := InputEventKey.new()
		event.keycode = code
		event.physical_keycode = code
		event.pressed = pressed
		Input.parse_input_event(event)
		await _frames(3)


func _until(condition: Callable, seconds := 20.0) -> bool:
	var limit := Time.get_ticks_msec() + int(seconds * 1000.0)
	while Time.get_ticks_msec() < limit:
		if condition.call():
			return true
		await process_frame
	return condition.call()


func _mode() -> int:
	return int(_ui.call(&"get_interface_mode"))


func _locked(reason := &"") -> bool:
	var control := root.get_node(^"ControlJugador")
	return bool(control.call(&"IsLocked")) if reason == &"" else bool(control.call(&"IsLockedBy", reason))


## Textos a la vista bajo el UIRoot.
func _shown() -> PackedStringArray:
	var texts := PackedStringArray()
	for node in _ui.find_children("*", "Control", true, false):
		if not (node as Control).is_visible_in_tree():
			continue
		if node is RichTextLabel:
			texts.append((node as RichTextLabel).get_parsed_text())
		elif node is Label or node is Button:
			texts.append(str(node.get(&"text")))
	return texts


func _follow(uid: String) -> void:
	_partida.call(&"SetFollower", uid)
	await _until(func(): return str(_follower.get(&"FollowerUid")) == uid and bool(_follower.get(&"IsActive")) \
		and not bool(_follower.get(&"IsSummoning")) and str(_follower.get(&"CurrentAction")) == "wait")
	await _frames(30)
	_look_at_follower()


func _look_at_follower() -> void:
	for facing: StringName in [&"down", &"up", &"left", &"right"]:
		_player.call(&"SetFacing", facing)
		if (_player.call(&"GetFacingVector") as Vector3).dot(_follower.global_position - _player.global_position) > 0.3:
			return


func _ask(key: Key, expected: String) -> void:
	_look_at_follower()
	await _press(key)
	_check(str(_follower.get(&"CurrentAction")) == "roar", "ruge")
	_check(_mode() == 0, "la tecla no abre el menú")
	var asked := await _until(func(): return _mode() == 2)
	_check(asked, "se abre el diálogo")
	await _until(func(): return "Sí" in _shown() or "Sí" in "\n".join(_shown()))
	var text := "\n".join(_shown())
	_check(expected in text, "texto exacto «%s»: %s" % [expected, _shown()])
	_check(text.find("Sí") >= 0 and text.find("No", text.find("Sí")) > text.find("Sí"), "opciones Sí y No, en ese orden")
	_check(_locked(&"dialogue"), "Cynthia quieta")
	await _until(func(): return not bool((_runner.get(&"_panel") as Node).call(&"is_revealing_dialogue")))
	await _frames(5)


func _run() -> void:
	_partida = root.get_node(^"Partida")
	var real_dir := str(_partida.call(&"GetSaveDirectory"))
	var folder := "user://_test_flight_ui"
	_check(str(Party.make(_partida, folder, ["pm0398", "pm0448", "pm0006"])).is_empty(), "copia de la partida")
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(folder + "/partida.json"))
	data["character"]["party"][2]["nickname"] = NICKNAME
	_check(str(Party.write(_partida, folder, data)).is_empty(), "mote")
	var map := (load(MAP) as PackedScene).instantiate() as Node3D
	root.add_child(map)
	current_scene = map
	await _frames(30)
	_ui = map.get_node(^"UIRoot")
	_runner = _ui.get(&"_dialogue_runner")
	_player = map.get_node(^"World/Player3D") as Node3D
	_follower = _player.get_node(^"PokemonFollower") as Node3D

	# Enter, «No»; F, «Sí».
	await _follow("test0000")
	await _ask(KEY_ENTER, FLY % "Staraptor")
	await _press(KEY_DOWN)
	await _press(KEY_ENTER)
	await _until(func(): return _mode() == 0)
	await _frames(10)
	_check(not bool(_follower.get(&"IsFlying")) and not _locked(), "«No»: sigue en tierra y Cynthia libre")
	await create_timer(0.5).timeout
	await _ask(KEY_F, FLY % "Staraptor")
	await _press(KEY_ENTER)	# «Sí» es la primera opción
	_check(await _until(func(): return bool(_follower.get(&"IsChangingFlight")), 3.0), "Enter sobre «Sí»: despega")
	_check(_locked(), "Cynthia espera a que despegue")
	await _press(KEY_ENTER)
	_check(_mode() == 0, "mientras despega la tecla no abre el menú")
	await _until(func(): return not bool(_follower.get(&"IsChangingFlight")))
	await _frames(5)
	_check(bool(_follower.get(&"IsFlying")) and not _locked() and _mode() == 0, "volando y Cynthia libre")
	_check(bool(_partida.call(&"IsSpeciesFlying", "pm0396")), "toda su línea")
	_check(not bool((_partida.call(&"GetFlyingLines") as Array).is_empty()), "apuntado en la partida")
	_check(not FileAccess.get_file_as_string(folder + "/partida.json").contains("\"flying_lines\": [\n"), "sin guardar todavía")

	await create_timer(0.5).timeout
	await _ask(KEY_ENTER, WALK % "Staraptor")
	await _press(KEY_ENTER)
	_check(await _until(func(): return not bool(_follower.get(&"IsFlying")) and not bool(_follower.get(&"IsChangingFlight"))), "vuelve a tierra")
	await _frames(5)
	_check(not _locked(), "Cynthia libre")

	# El menú sigue abriéndose si no mira al Pokémon.
	_player.call(&"SetFacing", {&"down": &"up", &"up": &"down", &"left": &"right", &"right": &"left"}[_player.get(&"FacingDirection")])
	await _press(KEY_ENTER)
	_check(_mode() == 1, "de espaldas, Enter abre el menú")
	_ui.call(&"_close_menu")
	await _frames(10)

	# Quien solo camina: ruge y nada más.
	await _follow("test0001")
	await _press(KEY_ENTER)
	_check(str(_follower.get(&"CurrentAction")) == "roar", "Lucario ruge")
	await _until(func(): return str(_follower.get(&"CurrentAction")) == "wait")
	await _frames(20)
	_check(_mode() == 0 and not _locked(), "y no pregunta")

	# Mote con marcas de formato, y menú abierto antes de que acabe el rugido.
	await _follow("test0002")
	await _ask(KEY_F, FLY % NICKNAME)
	await _press(KEY_ESCAPE)	# cerrar sin elegir es «No»
	await _until(func(): return _mode() == 0)
	await create_timer(0.5).timeout
	_look_at_follower()
	await _press(KEY_F)
	_ui.call(&"_open_menu")
	await _until(func(): return str(_follower.get(&"CurrentAction")) == "wait")
	await _frames(20)
	_check(_mode() == 1 and not bool(_follower.get(&"IsFlightQuestionOpen")), "con el menú abierto no pregunta")
	_ui.call(&"_close_menu")
	await _frames(20)
	_check(_mode() == 0 and not _locked(), "al cerrarlo tampoco, y Cynthia libre")

	map.queue_free()
	await _frames(5)
	_check(not _locked(), "sin bloqueos al cerrar el mapa")
	Party.restore(_partida, folder, real_dir)
	print("Pregunta en el mapa: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
