extends SceneTree

## Prueba headless: con el menú del UIRoot abierto ningún jugador se mueve y el
## juego no se pausa (09-12-2026).
## Uso: godot --headless --path . --script res://Tools/Overworld/test_menu_lock.gd
## Sale con código 0 si todo pasa, 1 si algo falla.

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
const SERVICE := "res://Source/World/Movement/PlayerControlService.cs"

var _failures: Array[String] = []
var _started := 0


func _init() -> void:
	call_deferred(&"_run")


func _check(ok: bool, message: String) -> void:
	print(("OK   " if ok else "FAIL ") + message)
	if not ok:
		_failures.append(message)


func _frames(count: int) -> void:
	for i in count:
		await physics_frame
		await process_frame


func _wait_step_end(player: Node) -> void:
	for i in 120:
		await _frames(1)
		if not bool(player.get(&"IsStepping")):
			return


func _flat(a: Vector3, b: Vector3) -> float:
	return Vector2(a.x - b.x, a.z - b.z).length()


## Pulsa una dirección y prueba las cuatro hasta encontrar una libre.
func _try_walk(player: Node) -> float:
	# En cruz: un toque hacia el lado contrario al que mira solo gira (test_tap_turn.gd).
	player.call(&"SetFacing", &"down")
	for action: StringName in [&"move_down", &"move_left", &"move_up", &"move_right"]:
		var start: Vector3 = player.global_position
		Input.action_press(action)
		# Pulso corto: a 3.4 m/s una casilla dura ~18 frames y 20 encadenaban otra.
		await _frames(2)
		Input.action_release(action)
		await _wait_step_end(player)
		var moved := _flat(player.global_position, start)
		if moved > 0.01:
			return moved
	return 0.0


func _press_key(code: Key) -> void:
	for pressed: bool in [true, false]:
		var event := InputEventKey.new()
		event.keycode = code
		event.physical_keycode = code
		event.pressed = pressed
		Input.parse_input_event(event)
		await _frames(3)


func _run() -> void:
	var control := root.get_node_or_null("ControlJugador")
	_check(control != null, "autoload ControlJugador cargado")
	if control == null:
		# Con --script no siempre hay autoloads: se añade a mano para probar igual.
		control = (load(SERVICE) as CSharpScript).new()
		control.name = "ControlJugador"
		root.add_child(control)
	var map := (load(MAP) as PackedScene).instantiate() as Node3D
	root.add_child(map)
	await _frames(30)
	var player := map.get_node("World/Player3D")
	var ui := map.get_node("UIRoot")
	player.connect(&"GridStepStarted", func(_a: Vector3, _b: Vector3, _c: Vector3): _started += 1)
	_check(not bool(control.call(&"IsLocked")), "sin bloqueos al empezar")

	# 1) Con el menú abierto no se mueve.
	ui.call(&"_open_menu")
	_check(int(ui.call(&"get_interface_mode")) == 1, "menú abierto (InterfaceMode.MENU)")
	_check(bool(control.call(&"IsLockedBy", &"menu")), "motivo «menu» activo")
	_check(not bool(player.get(&"CanReadInput")), "Cynthia no lee el teclado")
	_check(not paused, "el árbol NO está en pausa")
	var start: Vector3 = player.global_position
	var s0 := _started
	for action: StringName in [&"move_down", &"move_left", &"move_up", &"move_right"]:
		Input.action_press(action)
		await _frames(20)
		Input.action_release(action)
	Input.action_press(&"run")
	Input.action_press(&"move_down")
	await _frames(40)
	Input.action_release(&"move_down")
	Input.action_release(&"run")
	_check(_started == s0, "ningún paso iniciado con el menú abierto (%d)" % (_started - s0))
	_check(_flat(player.global_position, start) < 0.001, "posición intacta con el menú abierto")

	# 2) Al cerrarlo vuelve a moverse.
	ui.call(&"_close_menu")
	_check(not bool(control.call(&"IsLocked")), "cerrar el menú suelta el bloqueo")
	var moved := await _try_walk(player)
	_check(absf(moved - 1.0) < 0.01, "tras cerrar el menú avanza una casilla (%.3f m)" % moved)

	# 3) Abrir el menú a mitad de paso: termina la casilla y se detiene.
	var dirs: Array[StringName] = [&"move_down", &"move_left", &"move_up", &"move_right"]
	var stopped_ok := false
	player.call(&"SetFacing", &"down")
	for action in dirs:
		var s1 := _started
		var from: Vector3 = player.global_position
		Input.action_press(action)
		await _frames(3)
		if _started == s1:
			Input.action_release(action)
			await _wait_step_end(player)
			continue
		ui.call(&"_open_menu")
		await _frames(90)  # sigue pulsada: no debe encadenar más pasos
		Input.action_release(action)
		await _wait_step_end(player)
		var d := _flat(player.global_position, from)
		_check(_started == s1 + 1, "a mitad de paso: no encadena otro paso (%d)" % (_started - s1))
		_check(absf(d - 1.0) < 0.01 or d < 0.01, "a mitad de paso: queda en una casilla (%.3f m)" % d)
		ui.call(&"_close_menu")
		stopped_ok = true
		break
	_check(stopped_ok, "se pudo probar el menú a mitad de paso")

	# 4) Motivos independientes: el menú no devuelve el control de una puerta,
	#    y el bloqueo de puerta (ControlEnabled) no lo suelta el menú.
	player.call(&"SetControlEnabled", false)
	ui.call(&"_open_menu")
	ui.call(&"_close_menu")
	_check(not bool(player.get(&"CanReadInput")), "cerrar el menú no anula SetControlEnabled(false)")
	player.call(&"SetControlEnabled", true)
	control.call(&"SetLocked", &"dialogue", true)
	ui.call(&"_open_menu")
	ui.call(&"_close_menu")
	_check(bool(control.call(&"IsLockedBy", &"dialogue")), "cerrar el menú no suelta otros motivos")
	control.call(&"SetLocked", &"dialogue", false)
	_check(bool(player.get(&"CanReadInput")), "sin motivos, Cynthia vuelve a controlarse")

	# Q (Mapa) aún no hace nada. E (Cajas) solo funciona con el menú abierto: abre el submenú y Cynthia no se mueve.
	for open: bool in [false, true]:
		if open:
			ui.call(&"_open_menu")
			await _frames(2)
		var mode := int(ui.call(&"get_interface_mode"))
		var at: Vector3 = player.global_position
		var steps := _started
		var focus := root.gui_get_focus_owner()
		for code: Key in [KEY_Q, KEY_E]:
			await _press_key(code)
		_check(int(ui.call(&"get_interface_mode")) == mode and mode == int(open) and _started == steps
			and player.global_position == at and (open or root.gui_get_focus_owner() == focus),
			"Q y E no mueven a nadie ni cambian de modo con el menú %s" % ("abierto" if open else "cerrado"))
		_check((ui.get_node_or_null(^"Interface/SubMenuBoxes") != null) == open,
			"E %s las cajas con el menú %s" % (["no abre", "cerrado"] if not open else ["abre", "abierto"]))
	ui.call(&"_close_menu")

	# 5) Al salir el UIRoot con el menú abierto no deja el bloqueo puesto.
	ui.call(&"_open_menu")
	map.queue_free()
	await _frames(2)
	_check(not bool(control.call(&"IsLocked")), "liberar el mapa con el menú abierto suelta el bloqueo")

	print("\nRESULTADO: ", "OK" if _failures.is_empty() else "FALLOS %s" % [_failures])
	quit(0 if _failures.is_empty() else 1)
