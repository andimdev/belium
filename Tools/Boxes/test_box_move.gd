extends "res://Tools/Boxes/test_box_screen.gd"
## Prueba del menú flotante, de Mover y del giro del modelo en el submenú de cajas (Source/UI/Boxes/BoxScreen.Moving.cs,
## Source/Save/PokemonStorage.cs).
##   GODOT --headless --path . -s res://Tools/Boxes/test_box_move.gd [-- --only uno|varios|giro|equipo1|buscar|azar --random 400]
##   GODOT --path . -s res://Tools/Boxes/test_box_move.gd -- --shots   (con ventana: además mide el giro y guarda
##   capturas en res://Tools/Boxes/_shots/)
## Trabaja con una partida inventada en user://BoxTest, hecha con los Pokémon de una copia de la real: equipo de 6 (el 5
## debilitado y el 6 un huevo), Caja 1 con huecos, Caja 2 llena y las demás vacías. Cada parte empieza con una nueva.

var screen: Control
var partida: Node
var _all_uids: Array = []


func _run() -> void:
	var map := Node.new()
	root.add_child(map)
	_ui = (load(UI_ROOT) as PackedScene).instantiate()
	map.add_child(_ui)
	_menu = _ui.get_node(^"Interface/Menu")
	await _frames(4)
	partida = root.get_node(^"Partida")
	_use_copy(partida)
	var args := OS.get_cmdline_user_args()
	var only := args[args.find("--only") + 1] if "--only" in args else ""
	for part: Array in [["uno", 6, [_check_menu, _check_one, _check_party]], ["varios", 3, [_check_group]],
			["giro", 6, [_check_rotation]], ["equipo1", 1, [_check_small_party]], ["buscar", 6, [_check_results]], ["azar", 6, [_check_random]]]:
		if not only.is_empty() and only != part[0]:
			continue
		print("— ", part[0])
		_build_save(part[1])
		await _open()
		for step: Callable in part[2]:
			await step.call()
		await _close()
	map.queue_free()
	await _frames(3)
	_finish()


func _build_save(party_size: int) -> void:
	var path := TEST_DIR + "/partida.json"
	var file: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(path))
	var c: Dictionary = file.character
	var pool: Array = (c.party as Array).duplicate()
	for box: Dictionary in c.boxes:
		pool.append_array((box.slots as Array).filter(func(p: Variant) -> bool: return p != null))
	pool = pool.filter(func(p: Dictionary) -> bool: return not p.is_egg)
	var make := func(n: int) -> Dictionary:
		var p: Dictionary = (pool[n % pool.size()] as Dictionary).duplicate(true)
		p.uid = "test%04d" % n
		p.hp = 20
		p.nickname = ["", "Ñandú Ágil", "Constantinop"][n % 3]
		return p
	c.party = []
	for i in party_size:
		c.party.append(make.call(i))
	if party_size == 6:
		c.party[4].hp = 0
		c.party[5].is_egg = true
	c.follower = c.party[0].uid
	for b in c.boxes.size():
		for s in 30:
			var filled: bool = b == 1 or b == 0 and s % 3 != 2
			c.boxes[b].slots[s] = make.call(100 + b * 30 + s) if filled else null
	var out := FileAccess.open(path, FileAccess.WRITE)
	out.store_string(JSON.stringify(_whole(file)))
	out.close()
	var error := str(partida.call(&"ConvertJsonToDat", path, TEST_DIR + "/partida.dat"))
	_check(error.is_empty(), "se crea la partida de prueba %s" % error)
	_check(str(partida.call(&"LoadOrCreate")) == "loaded", "y se carga")
	_all_uids = _every_uid(_saved())


## JSON de GDScript lee los enteros como decimales y el guardado no los admite.
func _whole(value: Variant) -> Variant:
	if value is float and value == floorf(value):
		return int(value)
	if value is Array:
		return value.map(_whole)
	if value is Dictionary:
		for key: Variant in value:
			value[key] = _whole(value[key])
	return value


func _open() -> void:
	_ui.call(&"_open_menu")
	await _frames(3)
	await _key(KEY_E)
	screen = _screen()
	await _frames(4)


func _close() -> void:
	_ui.call(&"_close_menu")
	await _frames(4)


func _every_uid(c: Dictionary) -> Array:
	return _uids(c.party + _flat(c, c.boxes.size()))


## El archivo tiene a todos una sola vez, y la pantalla enseña lo mismo que el archivo.
func _check_state(what: String) -> bool:
	var c := _saved()
	var before := _fail
	_check(_every_uid(c) == _all_uids, "%s: no falta ni se repite ninguno" % what)
	var shown: Array = []
	for i in 6:
		if not str(screen.call(&"GetPartyUid", i)).is_empty():
			shown.append(screen.call(&"GetPartyUid", i))
	_check(shown == c.party.map(func(p: Dictionary) -> String: return p.uid), "%s: el equipo guardado es el que se ve" % what)
	var box := int(screen.call(&"GetBoxIndex"))
	for i in 30:
		var p: Variant = c.boxes[box].slots[i]
		if str(screen.call(&"GetSlotUid", i)) != ("" if p == null else str(p.uid)):
			_check(false, "%s: la casilla %d es la guardada" % [what, i + 1])
	_check(c.party.any(func(p: Dictionary) -> bool: return not p.is_egg and int(p.hp) > 0), "%s: queda alguien que lucha" % what)
	_check(c.party.any(func(p: Dictionary) -> bool: return p.uid == c.follower), "%s: el seguidor está en el equipo" % what)
	return _fail == before


func _slot(i: int) -> String:
	return screen.call(&"GetSlotUid", i)


func _party_uid(i: int) -> String:
	return screen.call(&"GetPartyUid", i)


func _card_center(i: int) -> Vector2:
	return (screen.call(&"GetPartyCardRect", i) as Rect2).get_center()


func _press(point: Vector2, button := MOUSE_BUTTON_LEFT) -> void:
	await _mouse_to(point)
	for pressed: bool in [true, false]:
		var ev := InputEventMouseButton.new()
		ev.button_index = button
		ev.position = root.get_final_transform() * point
		ev.global_position = ev.position
		ev.pressed = pressed
		root.push_input(ev)
		await process_frame


## Abre el menú con clic derecho y elige Mover.
func _pick(point: Vector2) -> void:
	await _press(point, MOUSE_BUTTON_RIGHT)
	_check(bool(screen.call(&"IsMenuOpen")), "el clic derecho abre el menú")
	await _key(KEY_DOWN)
	await _key(KEY_ENTER)
	_check(bool(screen.call(&"IsHolding")), "Mover lo coge")


func _tip() -> String:
	return screen.call(&"GetTip")


func _check_menu() -> void:
	var menu: Control = screen.call(&"GetMenu")
	for point: Vector2 in [_card_center(0), _card_center(5), _slot_center(screen, 0), _slot_center(screen, 4), _slot_center(screen, 25), _slot_center(screen, 28)]:
		await _press(point, MOUSE_BUTTON_RIGHT)
		await create_timer(0.25).timeout
		_check(bool(screen.call(&"IsMenuOpen")), "clic derecho abre el menú")
		_check(menu.call(&"GetOptionIds") == ["data", "move", "take_item", "rename", "exit"], "Datos, Mover, Quitar objeto, Cambiar nombre, Salir")
		var rect := menu.get_global_rect()
		_check(not rect.has_point(point) and Rect2(Vector2.ZERO, screen.size).encloses(rect), "no tapa al Pokémon y cabe %s" % rect)
		_check(not rect.intersects(screen.call(&"GetPanelRect")), "ni pisa el panel derecho")
		await _key(KEY_Z)
		_check(not bool(screen.call(&"IsMenuOpen")) and _screen() != null, "Z cierra solo el menú")
	for code: Key in [KEY_ENTER, KEY_F]:
		await _key(code)
		_check(bool(screen.call(&"IsMenuOpen")), "Enter y F lo abren")
		await create_timer(0.25).timeout
		if code == KEY_F:
			await _shot("21_menu_caja")
		for id: String in ["data", "take_item", "rename"]:
			menu.emit_signal(&"OptionChosen", id)
			_check(bool(screen.call(&"IsMenuOpen")) and not bool(screen.call(&"IsHolding")), "%s aún no hace nada" % id)
		await _key(KEY_UP)
		await _key(KEY_ENTER)
		_check(not bool(screen.call(&"IsMenuOpen")) and _screen() != null, "Salir cierra el menú")
	await _press(_slot_center(screen, 2), MOUSE_BUTTON_RIGHT)
	_check(not bool(screen.call(&"IsMenuOpen")), "sobre una casilla vacía no hay menú")
	await _press(_slot_center(screen, 0), MOUSE_BUTTON_RIGHT)
	await _press(Vector2(6, 6))
	_check(not bool(screen.call(&"IsMenuOpen")), "un clic fuera lo cierra")


func _check_one() -> void:
	var held: Control = screen.call(&"GetHeldView")
	# Caja → casilla vacía.
	var a := _slot(0)
	await _pick(_slot_center(screen, 0))
	await _mouse_to(_slot_center(screen, 8))
	_check(_slot(0) == a, "mientras se mueve sigue en su sitio")
	await create_timer(0.4).timeout
	_check(held.visible and (held.get(&"Center") as Vector2).distance_to(held.get(&"Target")) < 1.0, "el PNG sigue al cursor")
	_check(str(screen.call(&"GetHints")) == "MOVER [Q] [E] CAMBIAR CAJA [ENTER] SOLTAR [Z] o [ESC] CANCELAR", "pie: %s" % screen.call(&"GetHints"))
	await _shot("22_moviendo_caja")
	await _press(_slot_center(screen, 8))
	_check(_slot(8) == a and _slot(0).is_empty() and not bool(screen.call(&"IsHolding")), "suelto en un hueco se queda")
	_check_state("a un hueco")
	# Cadena de intercambios y cancelar.
	var b := _slot(1)
	var c := _slot(3)
	await _pick(_slot_center(screen, 8))
	await _press(_slot_center(screen, 1))
	_check(_slot(1) == a and _slot(8) == b and bool(screen.call(&"IsHolding")), "sobre otro se intercambian y sigue el otro")
	_check_state("primer intercambio")
	await _press(_slot_center(screen, 3))
	_check(_slot(3) == b and _slot(8) == c and bool(screen.call(&"IsHolding")), "y otra vez")
	await _press(Vector2(6, 300), MOUSE_BUTTON_RIGHT)
	_check(not bool(screen.call(&"IsHolding")) and _slot(8) == c and _slot(3) == b and _screen() != null, "clic derecho cancela: vuelve al hueco de origen")
	_check_state("cadena cancelada")
	# A otra caja, con teclado.
	await _mouse_to(_slot_center(screen, 1))
	await _key(KEY_F)
	await _key(KEY_DOWN)
	await _key(KEY_F)
	await _key(KEY_E)
	await _key(KEY_E)
	_check(int(screen.call(&"GetBoxIndex")) == 2 and bool(screen.call(&"IsHolding")), "E cambia de caja con uno en la mano")
	for i in 6:
		await _key(KEY_DOWN)
		_check(str(screen.call(&"GetCursorArea")) != "Buttons", "los botones no se pueden elegir")
	await _click(_button_center(screen, 1))
	_check(not bool(screen.call(&"IsSortMenuOpen")), "Ordenar está apagado")
	await _mouse_to(_slot_center(screen, 0))
	await _key(KEY_ENTER)
	_check(_slot(0) == a, "y se suelta allí")
	_check_state("a otra caja")
	await _key(KEY_Q)
	await _key(KEY_Q)
	await _pick(_slot_center(screen, 3))
	await _key(KEY_ESCAPE)
	_check(not bool(screen.call(&"IsHolding")) and _screen() != null, "Esc cancela sin salir")


func _check_party() -> void:
	# Equipo → hueco: el puesto queda vacío en su sitio y el seguidor pasa al siguiente que puede.
	var first := _party_uid(0)
	var second := _party_uid(1)
	await _pick(_card_center(0))
	await create_timer(0.08).timeout
	await _shot("23_salto_equipo")
	await _mouse_to(_slot_center(screen, 2))
	await create_timer(0.35).timeout
	await _shot("24_equipo_a_caja")
	await _press(_slot_center(screen, 2))
	_check(_slot(2) == first and _party_uid(0).is_empty() and _party_uid(1) == second, "su puesto queda vacío en su sitio")
	_check(str(_saved().follower) == second, "el seguidor pasa al primero del equipo")
	_check_state("equipo a caja")
	await _shot("25_hueco_equipo")
	# Caja → ese puesto vacío, y equipo ↔ caja ocupada.
	await _pick(_slot_center(screen, 2))
	await _mouse_to(_card_center(0))
	_check(str(screen.call(&"GetCursorArea")) == "Party" and int(screen.call(&"GetCursorIndex")) == 0, "el cursor va al puesto vacío")
	await _press(_card_center(0))
	_check(_party_uid(0) == first and not bool(screen.call(&"IsHolding")), "y entra en él")
	var x := _slot(1) if not _slot(1).is_empty() else _slot(3)
	var at := 1 if x == _slot(1) else 3
	await _pick(_card_center(2))
	var third := _party_uid(2)
	await _press(_slot_center(screen, at))
	_check(_party_uid(2) == x and _slot(at) == third and bool(screen.call(&"IsHolding")), "equipo y caja se intercambian")
	await _press(_card_center(3))
	_check(_party_uid(3) == x and bool(screen.call(&"IsHolding")), "el nuevo va a otro puesto del equipo")
	await _key(KEY_Z)
	_check_state("equipo intercambiado")
	# Último capaz de luchar: fuera los tres sanos del medio.
	for i in [1, 2, 3]:
		await _pick(_card_center(i))
		await _press(_slot_center(screen, _free_slot()))
	_check_state("equipo casi vacío")
	var last := _party_uid(0)
	await _pick(_card_center(0))
	await _press(_slot_center(screen, _free_slot()))
	_check(_party_uid(0) == last and "luchar" in _tip() and bool(screen.call(&"IsHolding")), "no sale el último que puede luchar (%s)" % _tip())
	await _shot("26_aviso")
	await _key(KEY_Z)
	_check_state("último del equipo")
	# Cerrar compacta el equipo.
	await _close()
	await _open()
	_check(_party_uid(0) == last and not _party_uid(1).is_empty() and not _party_uid(2).is_empty() and _party_uid(3).is_empty(), "al cerrar suben los demás")


func _free_slot() -> int:
	for i in 30:
		if _slot(i).is_empty():
			return i
	return -1


func _select(from: int, to: int) -> void:
	if not bool(screen.call(&"IsMultiple")):
		await _click(_button_center(screen, 0))
	await _click(_slot_center(screen, from))
	await _mouse_to(_slot_center(screen, to))
	await _click(_slot_center(screen, to))


func _occupied(slots: Array) -> Array:
	return slots.map(func(i: int) -> String: return _slot(i)).filter(func(u: String) -> bool: return not u.is_empty())


func _check_group() -> void:
	var menu: Control = screen.call(&"GetMenu")
	var list: Control = screen.call(&"GetSelectionList")
	# El equipo tiene 3: caben otros tres.
	await _key(KEY_E)	# Caja 2, llena
	await _select(0, 14)
	_check(bool(screen.call(&"IsMenuOpen")) and bool(list.get(&"IsOpen")), "el menú se abre solo al terminar la selección")
	await create_timer(0.3).timeout
	await _shot("27_menu_seleccion")
	_check(menu.call(&"GetOptionIds") == ["data", "move", "take_item", "exit"], "con varios no sale Cambiar nombre")
	var rect := menu.get_global_rect()
	_check(Rect2(Vector2.ZERO, screen.size).encloses(rect) and not rect.intersects(screen.call(&"GetPanelRect")), "el menú encogido cabe y no pisa la lista")
	for id: String in ["move", "take_item", "exit", "data"]:
		await _key(KEY_DOWN)
		_check(str(menu.get(&"CurrentOption")) == id, "las flechas pasan a %s" % id)
	var option := str(menu.get(&"CurrentOption"))
	await _key(KEY_DOWN)
	_check(str(menu.get(&"CurrentOption")) != option, "las flechas recorren el menú")
	await _wheel((list.call(&"GetViewRect") as Rect2).get_center(), MOUSE_BUTTON_WHEEL_DOWN)
	_check(float(list.get(&"ScrollOffset")) > 0.0 and bool(screen.call(&"IsMenuOpen")), "y la rueda desplaza la lista")
	await _key(KEY_Z)
	_check(str(screen.call(&"GetSelectionState")) == "Done", "cerrar el menú conserva la selección")
	await _press(_slot_center(screen, 7), MOUSE_BUTTON_RIGHT)
	_check(bool(screen.call(&"IsMenuOpen")), "clic derecho lo reabre")
	await _key(KEY_Z)
	await _key(KEY_F)
	_check(bool(screen.call(&"IsMenuOpen")), "y F también")
	await _key(KEY_DOWN)
	await _key(KEY_ENTER)
	_check(int(screen.call(&"GetHeldCount")) == 9, "coge a los 9")
	await _press(_card_center(0))
	_check("solo caben 6" in _tip() and bool(screen.call(&"IsHolding")), "más de 6 no caben en el equipo")
	_check_state("grupo grande sobre el equipo")
	# Un área con un solo Pokémon es como elegirlo a él.
	await _key(KEY_Z)
	await _select(29, 29)
	_check("rename" in menu.call(&"GetOptionIds"), "con un solo Pokémon seleccionado sí sale")
	await create_timer(0.25).timeout
	await _shot("32_menu_seleccion_uno")
	_check(not bool(list.call(&"IsScrollBarVisible")), "con uno no hay barra de desplazamiento")
	await _key(KEY_Z)
	await _key(KEY_Z)
	await _select(0, 14)
	await _key(KEY_DOWN)
	await _key(KEY_ENTER)
	# Solapado consigo mismo: de las filas 1-3 (columnas 1-3) a una casilla en diagonal.
	await _key(KEY_Z)
	_check(not bool(screen.call(&"IsHolding")), "Z cancela el grupo")
	await _select(0, 14)
	var group := _occupied([0, 1, 2, 6, 7, 8, 12, 13, 14])
	var displaced := _occupied([9, 15, 19, 20, 21])
	await _key(KEY_DOWN)
	await _key(KEY_ENTER)
	_check(int(screen.call(&"GetHeldCount")) == 9, "área de 3×3")
	await _mouse_to(_slot_center(screen, 21))
	await create_timer(0.4).timeout
	await _shot("28_grupo_caja")
	await _press(_slot_center(screen, 21))
	_check(_occupied([7, 8, 9, 13, 14, 15, 19, 20, 21]) == group, "el grupo conserva su forma aunque se solape")
	_check(_occupied([0, 1, 2, 6, 12]) == displaced, "los que estaban pasan a las casillas libres, en orden")
	_check(not bool(screen.call(&"IsHolding")), "y termina")
	_check_state("grupo solapado")
	# No se sale de la caja.
	await _select(0, 7)
	await _key(KEY_DOWN)
	await _key(KEY_ENTER)
	await _mouse_to(_slot_center(screen, 0))
	_check(int(screen.call(&"GetCursorIndex")) == 7, "el grupo no se sale de la caja (%d)" % int(screen.call(&"GetCursorIndex")))
	await _key(KEY_Z)
	# Toda la caja a otra vacía.
	await _select(0, 29)
	await _key(KEY_DOWN)
	await _key(KEY_ENTER)
	for i in 2:
		await _key(KEY_E)
	await _key(KEY_ENTER)
	_check(range(30).all(func(i: int) -> bool: return not _slot(i).is_empty()), "los 30 cambian de caja")
	_check_state("30 a otra caja")
	# Al equipo: 3 en el equipo + 5 = rellena 3 huecos y reemplaza 2 desde el primero.
	var party := range(6).map(_party_uid)
	await _select(0, 4)
	group = _occupied([0, 1, 2, 3, 4])
	await _key(KEY_DOWN)
	await _key(KEY_ENTER)
	await _mouse_to(_card_center(4))
	_check(range(6).map(func(i: int) -> bool: return screen.call(&"IsPartySlotMarked", i)) == [true, true, false, true, true, true], "se marcan los puestos que ocupará")
	await create_timer(0.4).timeout
	await _shot("29_grupo_equipo")
	await _press(_card_center(4))
	_check(range(6).map(_party_uid) == [group[3], group[4], party[2], group[0], group[1], group[2]], "primero los huecos y luego desde el primero")
	_check(_occupied([0, 1, 2, 3, 4]) == [party[0], party[1]], "los reemplazados van a las casillas del grupo")
	_check_state("grupo al equipo con huecos")
	# Equipo lleno + 4: se reemplazan los 4 primeros.
	party = range(6).map(_party_uid)
	await _select(6, 9)
	group = _occupied([6, 7, 8, 9])
	await _key(KEY_DOWN)
	await _key(KEY_ENTER)
	await _mouse_to(_card_center(5))
	await _key(KEY_F)
	_check(range(6).map(_party_uid) == group + [party[4], party[5]], "equipo lleno: se reemplazan los 4 primeros")
	_check(_occupied([6, 7, 8, 9]) == party.slice(0, 4), "y van a la caja")
	_check_state("grupo al equipo lleno")
	await _click(_button_center(screen, 0))


## Girar no mueve el modelo de su sitio ni cambia su tamaño.
func _check_rotation() -> void:
	var stage: Control = screen.call(&"GetStage")
	var view: Node3D = stage.get(&"View")
	await _click(_slot_center(screen, 12))
	var shown := str((screen.call(&"GetPanel") as Control).get(&"ShownName"))
	await _mouse_to(_slot_center(screen, 16))
	await _mouse_to(_slot_center(screen, 17))
	_check(str((screen.call(&"GetPanel") as Control).get(&"ShownName")) == shown and int(screen.call(&"GetCursorIndex")) == 12, "fijado: cruzar otras casillas no cambia el Pokémon")
	await _mouse_to(_slot_center(screen, 12))
	var start := Time.get_ticks_msec()
	while (view.get(&"Model") == null or stage.modulate.a < 0.99) and Time.get_ticks_msec() - start < 15000:
		await process_frame
	var center := (screen.call(&"GetPanelModelRect") as Rect2).get_center()
	await _mouse_to(_slot_center(screen, 15))
	await _mouse_to(center)
	await create_timer(0.5).timeout
	_check(int(screen.call(&"GetCursorIndex")) == 12, "ni al estar en el panel")
	var turntable := view.get_parent() as Node3D
	var camera := root.get_viewport().get_camera_3d()
	camera = stage.find_children("*", "Camera3D", true, false)[0]
	var pose := camera.transform
	var yaw := turntable.rotation_degrees.y
	await _drag(center, Vector2(-700, 0))	# el botón sigue pulsado fuera del panel
	await create_timer(1.0).timeout
	_check(absf(turntable.rotation_degrees.y - yaw + 315.0) < 3.0 or absf(wrapf(turntable.rotation_degrees.y - yaw + 315.0, -180, 180)) < 3.0, "arrastrar gira aunque se salga del panel (%.0f°)" % (turntable.rotation_degrees.y - yaw))
	_check(camera.transform.is_equal_approx(pose) and turntable.position.is_zero_approx(), "sin mover la cámara ni el modelo")
	_check(str(view.get(&"CurrentAction")) == "wait", "sin rugir")
	yaw = turntable.rotation_degrees.y
	await _mouse_to(center + Vector2(60, 0))
	await create_timer(0.3).timeout
	_check(absf(turntable.rotation_degrees.y - yaw) < 0.5, "al soltar deja de girar")
	await _press(center)
	await _frames(3)
	_check(str(view.get(&"CurrentAction")) == "wait", "un clic no hace rugir")
	await _mouse_to(_slot_center(screen, 13))
	await create_timer(0.6).timeout
	_check(int(screen.call(&"GetCursorIndex")) == 13, "al volver a la caja se elige otra vez con el ratón")


func _drag(from: Vector2, by: Vector2) -> void:
	await _mouse_to(from)
	var steps := 20
	for i in range(-1, steps + 1):
		var ev: InputEventMouse
		if i < 0 or i == steps:
			var button := InputEventMouseButton.new()
			button.button_index = MOUSE_BUTTON_LEFT
			button.pressed = i < 0
			ev = button
		else:
			var motion := InputEventMouseMotion.new()
			motion.relative = root.get_final_transform().basis_xform(by / steps)
			motion.button_mask = MOUSE_BUTTON_MASK_LEFT
			ev = motion
		ev.position = root.get_final_transform() * (from + by * clampf((i + 1.0) / steps, 0, 1))
		ev.global_position = ev.position
		root.push_input(ev)
		await process_frame


## Uno en el equipo + 5 = equipo de 6.
func _check_small_party() -> void:
	var only := _party_uid(0)
	await _pick(_card_center(0))
	await _press(_slot_center(screen, 2))
	_check(_party_uid(0) == only and "luchar" in _tip(), "el único del equipo no puede salir")
	await _press(_slot_center(screen, 0))
	_check(_party_uid(0) != only and bool(screen.call(&"IsHolding")), "pero sí cambiarse por otro")
	await _press(_slot_center(screen, 0))
	_check(_party_uid(0) == only and bool(screen.call(&"IsHolding")), "y volver")
	await _key(KEY_Z)
	await _key(KEY_E)
	await _select(0, 4)
	var group := _occupied([0, 1, 2, 3, 4])
	await _key(KEY_DOWN)
	await _key(KEY_ENTER)
	await _press(_card_center(0))
	_check(range(6).map(_party_uid) == [only] + group, "1 + 5 = equipo de 6")
	_check_state("equipo de 1")
	await _click(_button_center(screen, 0))


## Busca un texto y deja la lista lista para elegir. Devuelve la lista.
func _search_for(text: String) -> Control:
	await _click(_button_center(screen, 2))
	var search: Control = screen.call(&"GetSearch")
	await _type(text)
	await _wait_search(search)
	return search.call(&"GetList")


## Tras elegir un resultado: su casilla, su modelo y el menú, sin nada elegido en él.
func _check_arrival(uid: String, what: String) -> void:
	var menu: Control = screen.call(&"GetMenu")
	_check(not bool((screen.call(&"GetSearch") as Control).get(&"IsOpen")), "%s: se cierra la búsqueda" % what)
	_check(str(screen.call(&"GetCursorArea")) == "Box" and _slot(int(screen.call(&"GetCursorIndex"))) == uid, "%s: el cursor queda sobre él" % what)
	_check(bool(screen.call(&"IsMenuOpen")) and str(menu.get(&"CurrentOption")) == "data", "%s: sale su menú, sin elegir nada" % what)
	_check("rename" in menu.call(&"GetOptionIds") and not bool(screen.call(&"IsMultiple")), "%s: es el menú de uno solo" % what)
	_check(bool(screen.call(&"IsPanelOpen")), "%s: y su modelo a la derecha" % what)


func _check_results() -> void:
	# Misma caja, con Enter, desde la selección múltiple.
	await _select(0, 7)
	await _key(KEY_Z)
	var list: Control = await _search_for("constantinop")
	var search: Control = screen.call(&"GetSearch")
	var count := int(list.get(&"Count"))
	_check(count > 10, "hay nombres repetidos (%d)" % count)
	await create_timer(0.3).timeout
	await _shot("33_buscar_elegir")
	await _key(KEY_DOWN)
	await _key(KEY_DOWN)
	await _key(KEY_UP)
	_check(int(list.get(&"Selected")) == 1, "↑ y ↓ eligen la fila")
	var uid := str(list.call(&"GetRowUid", 1))
	await _key(KEY_ENTER)
	_check(int(screen.call(&"GetBoxIndex")) == 0, "está en la caja que se veía")
	_check_arrival(uid, "misma caja")
	print("Ir a la misma caja, peor fotograma: %.0f ms" % await _worst_frame(0.8))
	await _shot("34_resultado_menu")
	await _key(KEY_Z)
	await _mouse_to(_slot_center(screen, 29))
	_check(not bool(search.get(&"IsOpen")) and _slot(int(screen.call(&"GetCursorIndex"))) == uid, "cerrar el menú deja el cursor sobre él")
	# El último de la lista, en otra caja; moverlo al equipo.
	list = await _search_for("constantinop")
	for i in count:
		await _key(KEY_DOWN)
	await create_timer(0.4).timeout
	_check(int(list.get(&"Selected")) == count - 1 and (list.get_global_rect().grow(1.0)).encloses(list.call(&"GetRowRect", count - 1)), "el último se ve entero")
	uid = str(list.call(&"GetRowUid", count - 1))
	await _key(KEY_ENTER)
	print("Ir a otra caja, peor fotograma: %.0f ms" % await _worst_frame(0.8))
	_check(int(screen.call(&"GetBoxIndex")) == 1, "cambia a su caja")
	_check_arrival(uid, "otra caja")
	await _key(KEY_DOWN)
	await _key(KEY_ENTER)
	_check(bool(screen.call(&"IsHolding")), "Mover lo coge desde ahí")
	await _press(_card_center(1))
	await _key(KEY_Z)
	_check(_party_uid(1) == uid, "y llega al equipo")
	_check_state("resultado al equipo")
	# Con el ratón, izquierdo y derecho; moverlo a otra caja.
	for button: MouseButton in [MOUSE_BUTTON_LEFT, MOUSE_BUTTON_RIGHT]:
		list = await _search_for("ágil")
		await create_timer(0.3).timeout
		var point := (list.call(&"GetRowRect", 3) as Rect2).get_center()
		await _mouse_to(point)
		_check(int(list.get(&"Selected")) == 3, "el ratón resalta la fila")
		uid = str(list.call(&"GetRowUid", 3))
		await _press(point, button)
		_check_arrival(uid, "ratón")
		await _double_press(point)
		_check(bool(screen.call(&"IsMenuOpen")) and not bool(screen.call(&"IsHolding")), "un doble clic no elige ni cierra el menú")
		await _key(KEY_DOWN)
		await _key(KEY_ENTER)
		for i in 3:
			await _key(KEY_E)
		await _press(_slot_center(screen, 4 if button == MOUSE_BUTTON_LEFT else 5))
		_check(_slot(4 if button == MOUSE_BUTTON_LEFT else 5) == uid, "y se mueve a otra caja")
		_check_state("resultado a otra caja")
	# Enter antes de que termine de buscar usa lo que se acaba de escribir.
	list = await _search_for("constantinop")
	await _clear_field(search)
	await _type("ágil")
	await _key(KEY_ENTER)
	_check("gil" in str(screen.call(&"GetSlotName", int(screen.call(&"GetCursorIndex")))), "Enter sin esperar elige según lo escrito")
	await _key(KEY_Z)
	# Huevo guardado en una caja.
	await _pick(_card_center(5))
	await _press(_slot_center(screen, _free_slot()))
	list = await _search_for("huevo")
	_check(int(list.get(&"Count")) == 1, "encuentra el huevo")
	uid = str(list.call(&"GetRowUid", 0))
	await _key(KEY_ENTER)
	_check_arrival(uid, "huevo")
	await _key(KEY_Z)
	# Esc y sin resultados.
	var cursor := int(screen.call(&"GetCursorIndex"))
	list = await _search_for("zzz")
	await _key(KEY_ENTER)
	_check(bool(search.get(&"IsOpen")), "sin resultados Enter no hace nada")
	await _key(KEY_ESCAPE)
	_check(not bool(search.get(&"IsOpen")) and not bool(screen.call(&"IsMenuOpen")) and str(screen.call(&"GetCursorArea")) == "Buttons", "Esc cierra sin mover el cursor")
	_check(cursor >= 0 and _check_state("tras buscar"), "todo sigue en su sitio")


func _worst_frame(seconds: float) -> float:
	var worst := 0
	var last := Time.get_ticks_usec()
	var end := last + int(seconds * 1000000.0)
	while last < end:
		await process_frame
		var now := Time.get_ticks_usec()
		worst = maxi(worst, now - last)
		last = now
	return worst / 1000.0


func _double_press(point: Vector2) -> void:
	for pressed: bool in [true, false]:
		var ev := InputEventMouseButton.new()
		ev.button_index = MOUSE_BUTTON_LEFT
		ev.double_click = pressed
		ev.position = root.get_final_transform() * point
		ev.global_position = ev.position
		ev.pressed = pressed
		root.push_input(ev)
		await process_frame


## Muchos movimientos al azar, con cancelaciones, cambios de caja y cierres a medias.
func _check_random() -> void:
	var args := OS.get_cmdline_user_args()
	var count := int(args[args.find("--random") + 1]) if "--random" in args else 60
	var random := RandomNumberGenerator.new()
	random.seed = 20261227
	var done := {}
	for n in count:
		var kind := random.randi() % 10
		if kind < 3 and bool(screen.call(&"IsHolding")) == false:
			await _select(random.randi() % 30, random.randi() % 30)
			if screen.call(&"IsMenuOpen"):
				await _key(KEY_DOWN)
				await _key(KEY_ENTER)
			elif not bool(screen.call(&"IsHolding")):
				await _key(KEY_Z)
		elif not bool(screen.call(&"IsHolding")):
			var filled := range(30).filter(func(i: int) -> bool: return not _slot(i).is_empty())
			while filled.is_empty():
				await _key(KEY_E)
				filled = range(30).filter(func(i: int) -> bool: return not _slot(i).is_empty())
			var from := _card_center(random.randi() % 6) if kind < 6 else _slot_center(screen, filled[random.randi() % filled.size()])
			await _press(from, MOUSE_BUTTON_RIGHT)
			if screen.call(&"IsMenuOpen"):
				await _key(KEY_DOWN)
				await _key(KEY_ENTER)
		if random.randi() % 3 == 0:
			for i in random.randi() % 3 + 1:
				await _key(KEY_E if random.randi() % 2 == 0 else KEY_Q)
		var step := random.randi() % 12
		var name := "nada"
		if bool(screen.call(&"IsHolding")):
			var uids := _saved()
			if step == 0:
				name = "cancelar"
				await _key(KEY_Z)
			elif step == 1:
				name = "cerrar a medias"
				await _close()
				await _open()
			else:
				name = "%s a %s" % ["varios" if int(screen.call(&"GetHeldCount")) > 1 else "uno", "equipo" if step < 6 else "caja"]
				await _press(_card_center(random.randi() % 6) if step < 6 else _slot_center(screen, random.randi() % 30))
				if JSON.stringify(uids) == JSON.stringify(_saved()):
					name += " (sin cambios)"
			if step < 2:
				_check(JSON.stringify(uids) == JSON.stringify(_saved()), "%s no cambia nada" % name)
		done[name] = int(done.get(name, 0)) + 1
		if not _check_state("azar %d (%s)" % [n, name]):
			break
		if n % 20 == 0:
			_check(str(partida.call(&"VerifyDat", TEST_DIR + "/partida.dat")).is_empty(), "azar %d: el .dat se lee" % n)
	print("Al azar: ", done)
	_check(str(partida.call(&"LoadOrCreate")) == "loaded" and _every_uid(_saved()) == _all_uids, "la partida carga al final con todos")
