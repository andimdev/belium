extends SceneTree
## Prueba del submenú de cajas (Scenes/GUI/sub_menu_boxes.tscn, Source/UI/Boxes/) abierto desde UIRoot, sin mapa.
##   GODOT --headless --path . -s res://Tools/Boxes/test_box_screen.gd
##   GODOT --path . -s res://Tools/Boxes/test_box_screen.gd -- --shots   (con ventana: además comprueba fotograma a
##   fotograma que no se ve el mapa al entrar y salir, y guarda capturas en res://Tools/Boxes/_shots/)
## Lee la partida real (autoload Partida) sin escribir nada.

const UI_ROOT := "res://Scenes/ui_root.tscn"
const SHOTS := "res://Tools/Boxes/_shots"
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
	await _key(KEY_RIGHT)
	_check(str(screen.call(&"GetCursorArea")) == "Box" and int(screen.call(&"GetCursorIndex")) == 0, "→ entra en la caja")
	_check(not bool(screen.call(&"IsPanelOpen")), "sobre una casilla vacía el panel se cierra")
	await create_timer(0.5).timeout
	await _shot("04_caja")
	for i in columns - 1:
		await _key(KEY_RIGHT)
	_check(int(screen.call(&"GetCursorIndex")) == columns - 1, "→ recorre la fila")
	for i in rows - 1:
		await _key(KEY_DOWN)
	_check(int(screen.call(&"GetCursorIndex")) == columns * rows - 1, "↓ recorre la columna")
	await _key(KEY_RIGHT)
	_check(str(screen.call(&"GetCursorArea")) == "Party", "→ desde la última columna vuelve al equipo")
	await _key(KEY_LEFT)
	await _key(KEY_DOWN)
	_check(str(screen.call(&"GetCursorArea")) == "Name", "↓ desde la última fila va al nombre")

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
	_check(not bool(screen.call(&"IsPanelOpen")), "y el panel sigue cerrado")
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


func _finish() -> void:
	print("Submenú de cajas: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
