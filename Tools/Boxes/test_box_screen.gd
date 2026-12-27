extends SceneTree
## Prueba del submenú de cajas (Scenes/GUI/sub_menu_boxes.tscn, Source/UI/Boxes/) abierto desde UIRoot, sin mapa.
##   GODOT --headless --path . -s res://Tools/Boxes/test_box_screen.gd
##   GODOT --path . -s res://Tools/Boxes/test_box_screen.gd -- --shots   (con ventana: además comprueba fotograma a
##   fotograma que no se ve el mapa al entrar y salir, y guarda capturas en res://Tools/Boxes/_shots/)
## Lee la partida real (autoload Partida y su espejo partida.json) sin tocarla: trabaja con
## una copia en user://BoxTest, que borra al terminar (Ordenar guarda en disco).

const UI_ROOT := "res://Scenes/ui_root.tscn"
const SHOTS := "res://Tools/Boxes/_shots"
const TEST_DIR := "user://BoxTest"
const ICON_SIZE := 60.0	# BoxLayout.PokemonIconSize
## Hace de mapa: un verde que no sale en ningún menú.
const MAP_COLOR := Color(0, 1, 0)

var _ok := 0
var _fail := 0
var _shots := false
var _ui: CanvasLayer
var _menu: Control
var _watching := false
var _frames_watched := 0
var _map_frames := 0
var _real_dir := ""
var _names := {}


func _initialize() -> void:
	_shots = "--shots" in OS.get_cmdline_user_args() and DisplayServer.get_name() != "headless"
	_run.call_deferred()
	create_timer(180.0).timeout.connect(func() -> void:
		print("Submenú de cajas: tiempo agotado (la prueba no terminó)")
		quit(2))


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _frames(count: int) -> void:
	for i in count:
		await process_frame


func _shot(file_name: String) -> void:
	if not _shots:
		return
	await RenderingServer.frame_post_draw
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(SHOTS))
	root.get_texture().get_image().save_png("%s/%s.png" % [SHOTS, file_name])


## Mira cada fotograma dibujado: si aparece el color del mapa, los menús lo han dejado ver.
func _watch_frame() -> void:
	if not _watching:
		return
	_frames_watched += 1
	var img := root.get_texture().get_image()
	for y in range(4, img.get_height(), 24):
		for x in range(4, img.get_width(), 24):
			var c := img.get_pixel(x, y)
			if c.g > 0.9 and c.r < 0.15 and c.b < 0.15:
				_map_frames += 1
				return


func _key(code: Key, echo := false) -> void:
	for pressed: bool in [true, false]:
		var ev := InputEventKey.new()
		ev.keycode = code
		ev.physical_keycode = code
		ev.pressed = pressed
		ev.echo = echo and pressed
		root.push_input(ev)
		await process_frame


func _mouse_to(global_point: Vector2) -> void:
	var ev := InputEventMouseMotion.new()
	ev.position = root.get_final_transform() * global_point
	ev.global_position = ev.position
	ev.relative = Vector2(8, 0)
	root.push_input(ev)
	await _frames(2)


func _click(global_point: Vector2) -> void:
	await _mouse_to(global_point)
	for pressed: bool in [true, false]:
		var ev := InputEventMouseButton.new()
		ev.button_index = MOUSE_BUTTON_LEFT
		ev.position = root.get_final_transform() * global_point
		ev.global_position = ev.position
		ev.pressed = pressed
		root.push_input(ev)
		await process_frame


func _screen() -> Control:
	return _ui.get_node_or_null(^"Interface/SubMenuBoxes") as Control


func _run() -> void:
	var map := Node.new()
	root.add_child(map)
	var ground := ColorRect.new()
	ground.color = MAP_COLOR
	ground.set_anchors_preset(Control.PRESET_FULL_RECT)
	map.add_child(ground)
	_ui = (load(UI_ROOT) as PackedScene).instantiate()
	map.add_child(_ui)
	_menu = _ui.get_node(^"Interface/Menu")
	await _frames(4)
	if _shots:
		RenderingServer.frame_post_draw.connect(_watch_frame)

	var partida := root.get_node_or_null(^"Partida")
	_use_copy(partida)
	var party: Array = partida.call(&"GetPartySummary") if partida else []
	_check(not party.is_empty(), "la partida tiene equipo")

	# Solo con E y solo con el menú abierto.
	await _key(KEY_E)
	_check(_screen() == null, "E con el menú cerrado no abre las cajas")
	_ui.call(&"_open_menu")
	await _frames(3)
	await _click((_menu.get_node(^"BoxesCard") as Control).get_global_rect().get_center())
	_check(_screen() == null, "un clic en la tarjeta no abre las cajas")
	await _key(KEY_Q)
	_check(_screen() == null and _menu.visible, "Q sigue sin hacer nada")
	await _key(KEY_E, true)
	_check(_screen() == null, "la repetición de E no abre las cajas")

	# Precarga: con el menú abierto, los modelos del equipo llegan a la caché.
	var preloader: Node = _ui.get(&"_party_preloader")
	var start := Time.get_ticks_msec()
	while not bool(preloader.get(&"IsReady")) and Time.get_ticks_msec() - start < 60000:
		await process_frame
	print("Precarga: %d modelos en %d ms" % [int(preloader.get(&"HeldCount")), Time.get_ticks_msec() - start])
	_check(bool(preloader.get(&"IsReady")) and int(preloader.get(&"HeldCount")) > 0, "el menú precarga los modelos")

	_watching = true
	await _key(KEY_E)
	var screen := _screen()
	_check(screen != null and screen.visible, "E en el menú abre las cajas")
	if screen == null:
		_finish()
		return
	await _frames(4)
	_check(not _menu.visible, "el menú queda oculto debajo")
	_check(int(screen.call(&"GetShownCount")) == mini(party.size(), 6), "muestra todo el equipo")
	_check(str(screen.call(&"GetCursorArea")) == "Party" and bool(screen.call(&"IsPanelOpen")),
		"empieza sobre el primer Pokémon con el panel abierto")
	var stage: Control = screen.call(&"GetStage")
	var view: Node = stage.get(&"View")
	start = Time.get_ticks_msec()
	while stage.modulate.a < 0.99 and Time.get_ticks_msec() - start < 10000:
		await process_frame
	print("Primer modelo visible %d ms después" % (Time.get_ticks_msec() - start))
	_check(view.get(&"Model") != null and stage.modulate.a > 0.99, "se ve el modelo 3D")
	await _shot("01_equipo")

	# Teclado: equipo.
	await _key(KEY_DOWN)
	_check(int(screen.call(&"GetCursorIndex")) == mini(1, party.size() - 1), "↓ pasa al segundo del equipo")
	await create_timer(1.2).timeout
	await _shot("02_equipo_segundo")
	await _key(KEY_UP)
	await _key(KEY_UP)
	_check(int(screen.call(&"GetCursorIndex")) == party.size() - 1, "↑ desde el primero da la vuelta al último")
	await create_timer(1.2).timeout
	await _shot("03_equipo_ultimo")
	await _key(KEY_DOWN)

	# Todos los modelos se ven del mismo alto y centrados (en headless no hay mallas posadas que medir).
	if DisplayServer.get_name() != "headless":
		for i in mini(party.size(), 6):
			start = Time.get_ticks_msec()
			await create_timer(0.15).timeout
			while stage.modulate.a < 0.99 and Time.get_ticks_msec() - start < 10000:
				await process_frame
			var slot := int(screen.call(&"GetCursorIndex"))
			var rect: Rect2 = stage.get(&"ModelRect")
			var target := float(stage.get(&"FixedHeight"))
			print("Modelo %d: alto %d px, centro vertical %d de %d" % [slot + 1, rect.size.y, rect.get_center().y, stage.size.y])
			_check(absf(rect.size.y - target) <= target * 0.05, "el modelo %d mide lo mismo que los demás" % (slot + 1))
			_check(absf(rect.get_center().y - stage.size.y * 0.5) < 4.0, "el modelo %d está centrado" % (slot + 1))
			await _shot("07_modelo_%d" % (slot + 1))
			await _key(KEY_DOWN)

	# Caja: el panel se cierra.
	var columns := int(screen.call(&"GetColumns"))
	var rows := int(screen.call(&"GetRows"))
	_check(columns == 6 and rows == 5, "caja de 6×5")
	_check(columns * rows == int(screen.call(&"GetSavedSlots")), "la partida guarda las mismas casillas que se ven")
	await _key(KEY_RIGHT)
	_check(str(screen.call(&"GetCursorArea")) == "Box" and int(screen.call(&"GetCursorIndex")) == 0, "→ entra en la caja")
	_check_panel(screen, 0)
	await create_timer(0.5).timeout
	await _shot("04_caja")
	await _check_box_pokemon(screen)
	for i in columns - 1:
		await _key(KEY_RIGHT)
	_check(int(screen.call(&"GetCursorIndex")) == columns - 1, "→ recorre la fila")
	for i in rows - 1:
		await _key(KEY_DOWN)
	_check(int(screen.call(&"GetCursorIndex")) == columns * rows - 1, "↓ recorre la columna")
	_check_panel(screen, columns * rows - 1)
	await _key(KEY_RIGHT)
	_check(str(screen.call(&"GetCursorArea")) == "Party", "→ desde la última columna vuelve al equipo")
	await _key(KEY_LEFT)
	await _key(KEY_DOWN)
	_check(str(screen.call(&"GetCursorArea")) == "Buttons", "↓ desde la última fila va a los botones")
	await _key(KEY_DOWN)
	_check(str(screen.call(&"GetCursorArea")) == "Name", "↓ desde los botones va al nombre")

	# Cambio de caja.
	var count := int(screen.call(&"GetBoxCount"))
	_check(count == int(partida.call(&"GetUnlockedBoxes")), "solo las cajas abiertas (%d)" % count)
	await _key(KEY_LEFT)
	_check(int(screen.call(&"GetBoxIndex")) == count - 1, "← en el nombre va a la última caja")
	await create_timer(0.5).timeout
	await _shot("05_ultima_caja")
	await _key(KEY_RIGHT)
	await _click((screen.call(&"GetArrowRect", 1) as Rect2).get_center())
	_check(int(screen.call(&"GetBoxIndex")) == 1, "clic en la flecha pasa a la caja 2")
	await _key(KEY_E)
	await _key(KEY_Q)
	await _key(KEY_Q)
	_check(int(screen.call(&"GetBoxIndex")) == 0, "Q y E cambian de caja")
	for i in count:
		await _key(KEY_E)
		if i in [1, 4, 8, 11]:
			await create_timer(0.5).timeout
			await _shot("06_caja_%02d" % (int(screen.call(&"GetBoxIndex")) + 1))
	_check(int(screen.call(&"GetBoxIndex")) == 0, "tras la última vuelve a la primera")

	# Ratón.
	await _mouse_to((screen.call(&"GetSlotRect", 14) as Rect2).get_center())
	_check(str(screen.call(&"GetCursorArea")) == "Box" and int(screen.call(&"GetCursorIndex")) == 14, "el ratón elige una casilla")
	_check_panel(screen, 14)
	await _mouse_to((screen.call(&"GetPartyCardRect", 0) as Rect2).get_center())
	_check(bool(screen.call(&"IsPanelOpen")), "el ratón sobre un Pokémon del equipo abre el panel")
	var panel: Rect2 = screen.call(&"GetPanelRect")
	_check(not panel.intersects(screen.call(&"GetGridRect")) and panel.end.x <= screen.size.x, "el panel no tapa la caja y cabe")
	var model_card: Rect2 = screen.call(&"GetPanelModelRect")
	var info_card: Rect2 = screen.call(&"GetPanelInfoRect")
	_check(absf(model_card.end.y - (screen.call(&"GetGridRect") as Rect2).end.y) < 1.0, "la tarjeta del modelo acaba donde la caja")
	_check(absf(info_card.end.y - (screen.call(&"GetPartyCardRect", 5) as Rect2).end.y) < 1.0, "la ficha acaba donde el equipo")
	_check(info_card.position.y > model_card.end.y and info_card.size.y >= 83.0, "la ficha va debajo del modelo y tiene sitio")
	_check((screen.call(&"GetPartyCardRect", 0) as Rect2).position.x >= 0.0, "el equipo cabe")

	await _check_box_models(screen)
	await _check_buttons(screen)
	await _check_selection(screen)
	await _check_search(screen)
	await _check_sorting(screen)

	# Volver.
	await _key(KEY_Z)
	_check(_menu.visible and _screen() == null, "Z vuelve al menú y borra el submenú")
	await _frames(3)
	_check(not is_instance_valid(view), "se libera el modelo 3D")
	await _key(KEY_E)
	await _key(KEY_ESCAPE)
	_check(_menu.visible and _screen() == null, "Esc justo al abrir también vuelve al menú")
	await _frames(4)
	_check(_menu.visible, "y el menú no se oculta después")
	for i in 5:
		await _key(KEY_E)
		await _frames(4)
		await _key(KEY_Z)
		await _frames(2)
	_watching = false
	if _shots:
		print("Fotogramas revisados: %d, con el mapa a la vista: %d" % [_frames_watched, _map_frames])
		_check(_frames_watched > 0 and _map_frames == 0, "nunca se ve el mapa entre el menú y las cajas")

	_ui.call(&"_close_menu")
	await _frames(3)
	_check(int(preloader.get(&"HeldCount")) == 0, "al cerrar el menú se sueltan los modelos")
	_ui.call(&"_open_menu")
	await _key(KEY_E)
	_ui.call(&"_close_menu")
	await _frames(4)
	_check(_screen() == null and not _menu.visible, "cerrar el menú con las cajas abiertas lo cierra todo")
	map.queue_free()
	await _frames(3)
	_finish()


## La partida de la prueba es una copia: nada de lo que se haga aquí llega a la real.
func _use_copy(partida: Node) -> void:
	_real_dir = partida.call(&"GetSaveDirectory")
	partida.call(&"SetSaveDirectory", TEST_DIR)
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(TEST_DIR))
	DirAccess.copy_absolute(_real_dir.path_join("partida.dat"), ProjectSettings.globalize_path(TEST_DIR + "/partida.dat"))
	partida.call(&"ConvertDatToJson", TEST_DIR + "/partida.dat", TEST_DIR + "/partida.json")
	_check(str(partida.call(&"LoadOrCreate")) == "loaded", "se carga la copia de la partida")


func _saved() -> Dictionary:
	return (JSON.parse_string(FileAccess.get_file_as_string(TEST_DIR + "/partida.json")) as Dictionary).character


## Compara los Pokémon dibujados en la caja abierta con los de partida.json, casilla por casilla.
func _check_box_pokemon(screen: Control) -> void:
	var boxes: Array = _saved().boxes
	for box in int(screen.call(&"GetBoxCount")):
		while int(screen.call(&"GetPendingIcons")) > 0:
			await process_frame
		await _frames(2)
		var slots: Array = boxes[box].slots
		_check(slots.size() == int(screen.call(&"GetSavedSlots")), "la caja %d tiene en partida.json las casillas que se ven" % (box + 1))
		slots.resize(mini(slots.size(), int(screen.call(&"GetSavedSlots"))))
		var drawn := 0
		for i in slots.size():
			var saved: Variant = slots[i]
			if saved == null:
				if screen.call(&"IsSlotOccupied", i):
					_check(false, "caja %d, casilla %d vacía" % [box + 1, i + 1])
				continue
			drawn += 1
			if bool(saved.is_egg):
				_check(str(screen.call(&"GetSlotIconPath", i)).is_empty() and screen.call(&"IsSlotEgg", i), "el huevo sale como su Poké Ball")
				continue
			var where := "caja %d, casilla %d (%s)" % [box + 1, i + 1, saved.species]
			var png := str(screen.call(&"GetSlotIconPath", i)).get_file()
			var form_ok := int(saved.form) == 0 or png.begins_with("%s_%d" % [saved.species, int(saved.form)]) \
				or png.begins_with("%s_origin" % saved.species)
			_check(bool(screen.call(&"IsSlotOccupied", i)) and png.begins_with(saved.species) and form_ok
				and ("shiny" in png) == bool(saved.shiny), "%s con su PNG (%s)" % [where, png])
			if saved.gender in ["f", "m"]:
				_check(not ("_m" if saved.gender == "f" else "_f") in png.get_basename().trim_prefix(saved.species), "%s con su sexo (%s)" % [where, png])
			var icon: Rect2 = screen.call(&"GetSlotIconRect", i)
			_check(is_equal_approx(maxf(icon.size.x, icon.size.y), ICON_SIZE), "%s mide %d px" % [where, ICON_SIZE])
			_check((screen.call(&"GetSlotRect", i) as Rect2).encloses(icon), "%s no se sale de su casilla" % where)
			_check(icon.get_center().distance_to((screen.call(&"GetSlotRect", i) as Rect2).get_center()) < 0.6, "%s centrado" % where)
		if drawn > 0:
			print("%s: %d Pokémon" % [boxes[box].name, drawn])
		await _key(KEY_E)
	_check(int(screen.call(&"GetBoxIndex")) == 0, "vuelve a la primera caja")
	await create_timer(0.5).timeout
	await _shot("08_caja_pokemon")


## El panel de la derecha acompaña al cursor: abierto con el Pokémon de la casilla, cerrado si está vacía.
func _check_panel(screen: Control, slot: int) -> void:
	var occupied: bool = screen.call(&"IsSlotOccupied", slot)
	_check(bool(screen.call(&"IsPanelOpen")) == occupied, "casilla %d: el panel se abre solo si hay un Pokémon" % (slot + 1))
	if occupied and not screen.call(&"IsSlotEgg", slot):
		_check(str((screen.call(&"GetPanel") as Control).get(&"ShownName")) == str(screen.call(&"GetSlotName", slot)), "casilla %d: con su ficha" % (slot + 1))


## Modelo 3D de los Pokémon de la caja: espera a que pare el cursor, nunca se ve el anterior y no se acumulan.
func _check_box_models(screen: Control) -> void:
	var panel: Control = screen.call(&"GetPanel")
	var stage: Control = screen.call(&"GetStage")
	var view: Node = stage.get(&"View")
	var filled: Array[int] = []
	var shiny := -1
	for i in 30:
		if screen.call(&"IsSlotOccupied", i) and not screen.call(&"IsSlotEgg", i):
			filled.append(i)
			if shiny < 0 and screen.call(&"IsSlotShiny", i):
				shiny = i
	if filled.size() < 3:
		return
	await _mouse_to(_slot_center(screen, filled[0]))
	await create_timer(0.4).timeout
	for i in filled.slice(1, 9):
		await _mouse_to(_slot_center(screen, i))
		_check(view.get(&"Model") == null, "casilla %d: no se ve el modelo anterior" % (i + 1))
	_check(int(panel.get(&"HeldModels")) <= 4, "al pasar rápido no se piden todos los modelos")
	var stops := filled.slice(0, 6)
	if shiny >= 0 and shiny not in stops:
		stops.append(shiny)
	for i: int in stops:
		await _mouse_to(_slot_center(screen, i))
		_check_panel(screen, i)
		var start := Time.get_ticks_msec()
		await create_timer(0.2).timeout
		while stage.modulate.a < 0.99 and Time.get_ticks_msec() - start < 10000:
			await process_frame
		_check(view.get(&"Model") != null and stage.modulate.a > 0.99, "casilla %d: sale su modelo" % (i + 1))
		_check(str(view.get(&"SpeciesId")) == str(screen.call(&"GetSlotIconPath", i)).get_file().substr(0, 6), "casilla %d: es el suyo" % (i + 1))
		var icon: Rect2 = panel.get(&"ShinyRect")
		var card: Rect2 = panel.get(&"ModelRect")
		if screen.call(&"IsSlotShiny", i):
			_check(card.encloses(icon) and icon.get_center().x > card.size.x * 0.8 and icon.get_center().y < card.size.y * 0.15, "casilla %d: shiny arriba a la derecha" % (i + 1))
			await _shot("15_panel_shiny")
		else:
			_check(not icon.has_area(), "casilla %d: sin icono de shiny" % (i + 1))
			await _shot("14_panel_caja")
		_check(int(panel.get(&"HeldModels")) <= 4, "se retienen 4 modelos como mucho")


func _type(text: String) -> void:
	for c in text:
		for pressed: bool in [true, false]:
			var ev := InputEventKey.new()
			ev.unicode = c.unicode_at(0) if pressed else 0
			ev.keycode = OS.find_keycode_from_string(c.to_upper())
			ev.physical_keycode = ev.keycode
			ev.pressed = pressed
			root.push_input(ev)
			await process_frame


func _wait_search(search: Control) -> void:
	await _frames(2)
	while bool(search.get(&"IsWaiting")):
		await process_frame
	await _frames(2)


func _check_search(screen: Control) -> void:
	var search: Control = screen.call(&"GetSearch")
	var list: Control = search.call(&"GetList")
	await _mouse_to(_button_center(screen, 2))
	await _key(KEY_F)
	_check(bool(search.get(&"IsOpen")), "F en Buscar abre la búsqueda")
	await _key(KEY_F, true)
	await _frames(3)
	_check(str(search.get(&"Text")).is_empty(), "la F que la abrió no se escribe")
	_check(str(screen.call(&"GetHints")) == "ELEGIR [ESC] CERRAR", "el pie enseña las teclas de la búsqueda (%s)" % screen.call(&"GetHints"))
	await create_timer(0.3).timeout
	var field: Rect2 = search.call(&"GetFieldRect")
	_check(absf(field.get_center().x - screen.size.x * 0.5) < 2.0, "el campo está centrado")
	await _shot("16_buscar_vacio")
	var box := int(screen.call(&"GetBoxIndex"))
	await _type("zqefwasd")
	_check(str(search.get(&"Text")) == "zqefwasd" and _screen() != null and int(screen.call(&"GetBoxIndex")) == box
		and int(screen.call(&"GetCursorIndex")) == 2, "Z, Q, E, F y WASD solo escriben")
	_check(bool(search.get(&"IsWaiting")) and int(list.get(&"Count")) == 0, "aún no ha buscado")
	var start := Time.get_ticks_msec()
	await _wait_search(search)
	_check(Time.get_ticks_msec() - start >= 200, "espera a que se deje de escribir")
	_check("zqefwasd" in str(search.get(&"Message")), "dice que no hay resultados")
	await _shot("17_buscar_nada")

	var saved := _saved()
	for text: String in ["a", "GAR", "í", "ñ", "huevo"]:
		await _clear_field(search)
		await _type(text)
		await _wait_search(search)
		var plain := _plain(text)
		var expected: Array[String] = []
		for i in int(screen.call(&"GetBoxCount")):
			for p: Variant in saved.boxes[i].slots:
				if p == null:
					continue
				var species: String = "" if p.is_egg else _plain(_species_name(p, int(p.form)))
				var shown: String = "huevo" if p.is_egg else (_plain(p.nickname) if not str(p.nickname).is_empty() else species)
				if plain in shown or plain in species:
					expected.append(shown)
		var found: Array[String] = []
		for i in int(list.get(&"Count")):
			found.append(_plain(list.call(&"GetRowName", i)))
		expected.sort()
		found.sort()
		_check(found == expected, "«%s» encuentra %d (esperados %d)" % [text, found.size(), expected.size()])
		print("Buscar «%s»: %d" % [text, found.size()])
		if text == "a" and found.size() > 8:
			var size := list.size
			await create_timer(0.5).timeout
			await _shot("18_buscar")
			_check(str(screen.call(&"GetHints")) == "ELEGIR [ENTER] OPCIONES [ESC] CERRAR", "con resultados, el pie enseña Enter (%s)" % screen.call(&"GetHints"))
			_check(int(list.get(&"Selected")) == 0, "empieza en el primero")
			for i in 8:
				await _key(KEY_DOWN)
			_check(int(list.get(&"Selected")) == 8 and float(list.get(&"ScrollOffset")) > 0.0, "↓ recorre los resultados y los desplaza")
			_check(str(search.get(&"Text")) == text, "sin quitar el foco del campo")
			await _wheel((search.call(&"GetListRect") as Rect2).get_center(), MOUSE_BUTTON_WHEEL_DOWN)
			for i in found.size():
				await _key(KEY_PAGEDOWN)
			_check(is_equal_approx(float(list.get(&"ScrollOffset")), float(list.get(&"MaxScroll"))) and list.size == size, "llega al final sin cambiar de tamaño")
			await create_timer(0.5).timeout
			await _shot("19_buscar_final")
	await _clear_field(search)
	await _wait_search(search)
	_check(str(search.get(&"Message")).begins_with("Escribe"), "con el campo vacío lo dice")
	await _click(Vector2(5, 300))
	_check(bool(search.get(&"IsOpen")) and _screen() != null, "un clic fuera no llega a las cajas")
	await _key(KEY_ESCAPE)
	_check(not bool(search.get(&"IsOpen")) and _screen() != null and str(screen.call(&"GetCursorArea")) == "Buttons", "Esc cierra solo la búsqueda")
	await _key(KEY_UP)
	_check(str(screen.call(&"GetCursorArea")) == "Box", "y las teclas vuelven a mover el cursor")


func _clear_field(search: Control) -> void:
	for i in str(search.get(&"Text")).length():
		await _key(KEY_BACKSPACE)


## Nombre de la especie en su json; una forma con json propio (las megas) tiene el suyo.
func _species_name(p: Dictionary, form: int) -> String:
	var key := "%s/%d" % [p.species, form]
	if not _names.has(key):
		var base := "res://Resources/Pokemon/species/%s" % p.species
		var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(base + ".json"))
		var text := str(data.display_name)
		if form > 0:
			var own := "%s_%d.json" % [base, form]
			if FileAccess.file_exists(own):
				text = str((JSON.parse_string(FileAccess.get_file_as_string(own)) as Dictionary).get("display_name", text))
		_names[key] = text
	return _names[key]


func _slot_center(screen: Control, slot: int) -> Vector2:
	return (screen.call(&"GetSlotRect", slot) as Rect2).get_center()


func _button_center(screen: Control, button: int) -> Vector2:
	return (screen.call(&"GetButtonRect", button) as Rect2).get_center()


## Tres botones debajo de la caja: caben, no se pisan y cada uno responde.
func _check_buttons(screen: Control) -> void:
	var grid: Rect2 = screen.call(&"GetGridRect")
	var before := grid.position.x - 1.0
	for i in 3:
		var rect: Rect2 = screen.call(&"GetButtonRect", i)
		_check(rect.position.x > before and rect.position.y > grid.end.y and rect.end.x <= grid.end.x + 1.0, "el botón %d está debajo de la caja" % i)
		_check(rect.end.y <= (screen.call(&"GetPartyCardRect", 5) as Rect2).end.y + 1.0, "el botón %d no baja más que el equipo" % i)
		before = rect.end.x
		await _mouse_to(rect.get_center())
		_check(str(screen.call(&"GetCursorArea")) == "Buttons" and int(screen.call(&"GetCursorIndex")) == i, "el ratón elige el botón %d" % i)
	_check(not bool(screen.call(&"IsMultiple")), "la selección simple es la de por defecto")
	await _click(_slot_center(screen, 0))
	await _key(KEY_ENTER)
	_check(str(screen.call(&"GetSelectionState")) == "None", "en selección simple no se crea ningún área")
	_check(bool(screen.call(&"IsMenuOpen")) == bool(screen.call(&"IsSlotOccupied", 0)), "Enter abre el menú si hay un Pokémon")
	if screen.call(&"IsMenuOpen"):
		await _key(KEY_Z)


func _check_selection(screen: Control) -> void:
	var list: Control = screen.call(&"GetSelectionList")
	# Teclado: botón, Enter y un área de 3×2.
	for i in 5:
		await _key(KEY_DOWN)
	_check(str(screen.call(&"GetCursorArea")) == "Buttons" and int(screen.call(&"GetCursorIndex")) == 0, "↓ llega al botón de selección")
	await _key(KEY_ENTER)
	_check(bool(screen.call(&"IsMultiple")), "Enter en el botón activa la selección múltiple")
	await _mouse_to(_slot_center(screen, 7))
	await _key(KEY_ENTER)
	_check(str(screen.call(&"GetSelectionState")) == "Selecting" and screen.call(&"GetSelectionCells") == Rect2i(1, 1, 1, 1), "Enter empieza el área en su casilla")
	await _key(KEY_RIGHT)
	_check(screen.call(&"GetSelectionCells") == Rect2i(1, 1, 2, 1), "una flecha la extiende una casilla")
	await _key(KEY_RIGHT)
	await _key(KEY_DOWN)
	_check(screen.call(&"GetSelectionCells") == Rect2i(1, 1, 3, 2), "el área crece como cuadrícula")
	_check(not bool(list.get(&"IsOpen")), "la lista no sale hasta terminar")
	_check(str(screen.call(&"GetHints")) == "EXTENDER [ENTER] TERMINAR [Z] o [ESC] CANCELAR", "el pie enseña las teclas del área (%s)" % screen.call(&"GetHints"))
	await create_timer(0.3).timeout
	await _shot("09_area")
	for i in 7:
		await _key(KEY_LEFT)
	_check(screen.call(&"GetSelectionCells") == Rect2i(0, 1, 2, 2) and str(screen.call(&"GetCursorArea")) == "Box", "crece hacia el otro lado y no sale de la caja")
	await _key(KEY_E)
	_check(int(screen.call(&"GetBoxIndex")) == 0, "con el área a medias no se cambia de caja")
	await _mouse_to((screen.call(&"GetPartyCardRect", 0) as Rect2).get_center())
	_check(str(screen.call(&"GetCursorArea")) == "Box", "ni se va el cursor al equipo")
	await _key(KEY_ENTER)
	_check(str(screen.call(&"GetSelectionState")) == "Done" and bool(list.get(&"IsOpen")), "otro Enter la termina y sale la lista")
	_check(bool(screen.call(&"IsMenuOpen")), "y se abre el menú")
	_check_list(screen, list, [6, 7, 12, 13])
	await _key(KEY_Z)
	_check(not bool(screen.call(&"IsMenuOpen")) and str(screen.call(&"GetSelectionState")) == "Done", "Z cierra el menú y la selección sigue")
	await _key(KEY_Z)
	_check(str(screen.call(&"GetSelectionState")) == "None" and not bool(list.get(&"IsOpen")) and _screen() != null, "Z quita la selección sin salir")
	await _key(KEY_ENTER)
	await _key(KEY_ESCAPE)
	_check(str(screen.call(&"GetSelectionState")) == "None" and _screen() != null, "Esc cancela un área a medias")

	# Ratón: clic, mover, clic. Soltar el botón no la termina.
	await _click(_slot_center(screen, 0))
	_check(str(screen.call(&"GetSelectionState")) == "Selecting", "un clic empieza el área y soltar no la termina")
	await _mouse_to(_slot_center(screen, 16))
	_check(screen.call(&"GetSelectionCells") == Rect2i(0, 0, 5, 3), "el ratón la extiende por casillas")
	await _mouse_to(_slot_center(screen, 29))
	await _click(_slot_center(screen, 29))
	_check(str(screen.call(&"GetSelectionState")) == "Done", "otro clic la termina")
	await _key(KEY_ESCAPE)
	var all: Array = range(30)
	var panel: Rect2 = screen.call(&"GetPanelRect")
	var count := _check_list(screen, list, all)
	await create_timer(0.4).timeout
	var view: Rect2 = list.call(&"GetViewRect")
	_check(list.get_global_rect().is_equal_approx(panel) and panel.encloses(view), "la lista ocupa el panel derecho sin crecer")
	await _shot("10_lista")
	if count > 10:
		_check((list.call(&"GetRowRect", count - 1) as Rect2).position.y > view.end.y, "lo que no cabe queda oculto")
		await _mouse_to(_slot_center(screen, 5))
		await _key(KEY_RIGHT)
		_check(str(screen.call(&"GetCursorArea")) == "List", "→ entra en la lista")
		for i in count:
			await _key(KEY_DOWN)
		await _frames(2)
		_check(view.grow(1.0).encloses(list.call(&"GetRowRect", count - 1)), "↓ la desplaza hasta el último")
		await _shot("11_lista_final")
		await _key(KEY_LEFT)
		_check(str(screen.call(&"GetCursorArea")) == "Box", "← vuelve a la caja")
		var offset := float(list.get(&"ScrollOffset"))
		await _wheel(view.get_center(), MOUSE_BUTTON_WHEEL_UP)
		_check(float(list.get(&"ScrollOffset")) < offset, "la rueda desplaza la lista")
	await _mouse_to((screen.call(&"GetPartyCardRect", 0) as Rect2).get_center())
	_check(bool(screen.call(&"IsPanelOpen")) and not bool(list.get(&"IsOpen")), "sobre el equipo se ve su modelo")
	await _mouse_to(_slot_center(screen, 3))
	_check(bool(list.get(&"IsOpen")), "y al volver a la caja, la lista")
	await _key(KEY_E)
	_check(str(screen.call(&"GetSelectionState")) == "None", "cambiar de caja quita la selección")
	await _key(KEY_Q)
	await _click(_button_center(screen, 0))
	_check(not bool(screen.call(&"IsMultiple")), "el botón vuelve a la selección simple")


## La lista tiene los Pokémon de esas casillas, en orden. Devuelve cuántos.
func _check_list(screen: Control, list: Control, slots: Array) -> int:
	var expected: Array[String] = []
	for slot: int in slots:
		if screen.call(&"IsSlotOccupied", slot):
			expected.append("Huevo" if screen.call(&"IsSlotEgg", slot) else str(screen.call(&"GetSlotName", slot)))
	var shown: Array[String] = []
	for i in int(list.get(&"RowCount")):
		shown.append(str(list.call(&"GetRowName", i)))
	_check(shown == expected, "la lista tiene los %d Pokémon del área (%s)" % [expected.size(), shown])
	return shown.size()


func _wheel(point: Vector2, button: MouseButton) -> void:
	await _mouse_to(point)
	for i in 4:
		for pressed: bool in [true, false]:
			var ev := InputEventMouseButton.new()
			ev.button_index = button
			ev.factor = 1.0
			ev.position = root.get_final_transform() * point
			ev.global_position = ev.position
			ev.pressed = pressed
			root.push_input(ev)
	await _frames(3)


func _check_sorting(screen: Control) -> void:
	await _click(_button_center(screen, 1))
	_check(bool(screen.call(&"IsSortMenuOpen")), "un clic en Ordenar abre el menú")
	await create_timer(0.3).timeout
	await _shot("12_ordenar")
	var menu: Rect2 = screen.call(&"GetSortMenuRect")
	_check(menu.end.y <= (screen.call(&"GetButtonRect", 1) as Rect2).position.y, "el menú flota encima del botón")
	await _key(KEY_Z)
	_check(not bool(screen.call(&"IsSortMenuOpen")) and _screen() != null, "Z cierra solo el menú")
	await _click(_button_center(screen, 1))
	await _click(Vector2(6, 6))
	_check(not bool(screen.call(&"IsSortMenuOpen")), "un clic fuera lo cierra")
	var open := int(screen.call(&"GetBoxCount"))
	for option in [1, 0]:
		var before := _saved()
		await _mouse_to(_button_center(screen, 1))
		await _key(KEY_ENTER)
		for i in option:
			await _key(KEY_DOWN)
		await _key(KEY_ENTER)
		_check(not bool(screen.call(&"IsSortMenuOpen")) and int(screen.call(&"GetBoxIndex")) == 0, "elegir cierra el menú y enseña la primera caja")
		await create_timer(0.4).timeout
		await _shot("13_orden_%d" % option)
		var after := _saved()
		var old := _flat(before, open)
		var now := _flat(after, open)
		_check(now.size() == old.size() and _uids(now) == _uids(old), "ordenar no pierde ni duplica ninguno de los %d" % old.size())
		var content := func(list: Array) -> Array:
			var texts := list.map(func(p: Dictionary) -> String: return JSON.stringify(p))
			texts.sort()
			return texts
		_check(content.call(now) == content.call(old), "ni cambia sus datos")
		var compact := true
		for i in open * 30:
			compact = compact and (after.boxes[i / 30].slots[i % 30] != null) == (i < now.size())
		_check(compact, "van seguidos desde la primera casilla")
		var same := true
		for i in range(open, after.boxes.size()):
			same = same and JSON.stringify(before.boxes[i]) == JSON.stringify(after.boxes[i])
		_check(same, "las cajas cerradas no cambian")
		_check(JSON.stringify(before.party) == JSON.stringify(after.party) and JSON.stringify(before.daycare) == JSON.stringify(after.daycare), "ni el equipo ni la guardería")
		# Orden esperado, con el sitio anterior como último desempate. La ñ va tras la n.
		var place := {}
		for i in old.size():
			place[old[i].uid] = i
		var key := func(p: Dictionary) -> Array:
			var species := _plain(_species_name(p, 0).to_lower().replace("ñ", "n~")) if option == 1 and not p.is_egg else ""
			return [int(p.is_egg), species, 0 if p.is_egg else int(str(p.species).substr(2)), 0 if p.is_egg else int(p.form), place[p.uid]]
		var wrong := 0
		for i in range(1, now.size()):
			if not key.call(now[i - 1]) < key.call(now[i]):
				wrong += 1
		_check(wrong == 0, "quedan en su orden (opción %d, %d mal)" % [option, wrong])
		if option == 1:
			for p: Dictionary in now:
				if not str(p.nickname).is_empty() and _plain(p.nickname)[0] != _plain(_species_name(p, 0))[0]:
					print("Por nombre, «%s» va como %s" % [p.nickname, _species_name(p, 0)])
					break
		for i in 30:
			var saved: Variant = after.boxes[0].slots[i]
			if saved != null and not saved.is_egg and not str(screen.call(&"GetSlotIconPath", i)).get_file().begins_with(saved.species):
				_check(false, "la pantalla enseña el orden guardado (casilla %d)" % (i + 1))


func _flat(character: Dictionary, open: int) -> Array:
	var all: Array = []
	for i in open:
		all.append_array((character.boxes[i].slots as Array).filter(func(p: Variant) -> bool: return p != null))
	return all


func _uids(list: Array) -> Array:
	var uids := list.map(func(p: Dictionary) -> String: return p.uid)
	uids.sort()
	return uids


## En minúsculas y sin tildes, como ordena el juego.
func _plain(text: String) -> String:
	text = text.to_lower()
	for pair: String in ["áa", "ée", "íi", "óo", "úu", "üu", "ñn"]:
		text = text.replace(pair[0], pair[1])
	return text


func _finish() -> void:
	var partida := root.get_node_or_null(^"Partida")
	if partida != null and not _real_dir.is_empty():
		partida.call(&"DeleteSaveFiles")
		DirAccess.remove_absolute(ProjectSettings.globalize_path(TEST_DIR))
		partida.call(&"SetSaveDirectory", _real_dir)
	print("Submenú de cajas: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
