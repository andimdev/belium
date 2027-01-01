extends SceneTree

## Prueba de «Opciones» en el menú de inicio (Scripts/load_new_play.gd): abre el mismo submenú que el mapa, vuelve al menú y cambia el
## renderizador sin tocar la partida. Trabaja con una copia de la partida en user://TitleOptionsTest y deja user://opciones.cfg y
## user://motor_grafico.cfg como estaban. Lo último que prueba es el reinicio: el juego se cierra solo y aquí se anula (_finalize).
## Uso: GODOT --headless --path . -s res://Tools/Options/test_title_options.gd
## Capturas (con ventana, no headless), en Tools/Options/_shots:
##   GODOT --path . -s res://Tools/Options/test_title_options.gd -- --shots
## Sale con 0 si todo pasa, 1 si algo falla.

const MENU := "res://Scenes/Interface/load_new_play.tscn"
const TEST_DIR := "user://TitleOptionsTest"
const SHOTS := "res://Tools/Options/_shots"
const SETTINGS: Array[String] = ["user://opciones.cfg", "user://motor_grafico.cfg"]

var _failures: Array[String] = []
var _real_dir: String
var _settings := {}
var _expects_restart := false
var _partida: Node
var _menu: Control
var _current: String
var _other: String


func _init() -> void:
	_run.call_deferred()


func _check(ok: bool, message: String) -> void:
	print(("OK   " if ok else "FAIL ") + message)
	if not ok:
		_failures.append(message)


func _frames(count: int) -> void:
	for i in count:
		await process_frame


func _press_key(code: Key, times := 1) -> void:
	for i in times:
		for pressed: bool in [true, false]:
			var event := InputEventKey.new()
			event.keycode = code
			event.physical_keycode = code
			event.pressed = pressed
			Input.parse_input_event(event)
			await _frames(2)


func _move_mouse(at: Vector2) -> void:
	var event := InputEventMouseMotion.new()
	event.position = at
	event.global_position = at
	root.push_input(event, true)
	await _frames(2)


func _click(at: Vector2) -> void:
	await _move_mouse(at)
	for pressed: bool in [true, false]:
		var event := InputEventMouseButton.new()
		event.button_index = MOUSE_BUTTON_LEFT
		event.pressed = pressed
		event.position = at
		event.global_position = at
		root.push_input(event, true)
		await _frames(2)


func _button(id: String) -> Button:
	return _menu.get_node("MenuCenter/Menu/%sButton" % id) as Button


func _screen() -> Control:
	return _menu.get_node_or_null(^"SubMenuOptions") as Control


func _value(id: String) -> String:
	return _screen().call(&"GetValue", id)


func _dialogue() -> Node:
	return _menu.get_node(^"DialogueRunner")


func _open_with_keys() -> void:
	while not _button("Options").has_focus():
		await _press_key(KEY_DOWN)
	await _press_key(KEY_ENTER)
	await _frames(3)


func _select(id: String) -> void:
	for i in 20:
		if _screen().call(&"GetSelected") == id:
			return
		await _press_key(KEY_DOWN)


## Cambia el renderizador y espera a que la pregunta esté escrita.
func _ask_renderer() -> void:
	await _select("renderer")
	await _press_key(KEY_RIGHT)
	_check(_dialogue().call(&"is_active") and _screen().call(&"IsAsking") and _value("renderer") == _other, "al cambiar el renderizador se pregunta")
	await _press_key(KEY_F)	# completa el texto
	await _frames(2)


func _saved_options() -> Dictionary:
	var json := TEST_DIR + "/leida.json"
	_partida.call(&"ConvertDatToJson", TEST_DIR + "/partida.dat", json)
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(json))
	DirAccess.remove_absolute(ProjectSettings.globalize_path(json))
	return data["options"]


func _run() -> void:
	_partida = root.get_node(^"Partida")
	_current = RenderingServer.get_current_rendering_method()
	_other = "forward_plus" if _current == "gl_compatibility" else "gl_compatibility"
	for path in SETTINGS:
		_settings[path] = FileAccess.get_file_as_bytes(path) if FileAccess.file_exists(path) else null
	_real_dir = _partida.call(&"GetSaveDirectory")
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(TEST_DIR))
	DirAccess.copy_absolute(_real_dir.path_join("partida.dat"), ProjectSettings.globalize_path(TEST_DIR + "/partida.dat"))
	_partida.call(&"SetSaveDirectory", TEST_DIR)
	_check(_partida.call(&"LoadOrCreate") == "loaded", "la copia de la partida se carga")
	_partida.call(&"SetOption", "text_speed", "normal")
	_partida.call(&"SaveOptions")
	root.get_node(^"Graficos").call(&"SetQuality", "high")
	if FileAccess.file_exists(SETTINGS[1]):
		DirAccess.remove_absolute(ProjectSettings.globalize_path(SETTINGS[1]))
	root.size = Vector2i(1080, 720)
	_menu = (load(MENU) as PackedScene).instantiate()
	root.add_child(_menu)
	current_scene = _menu
	await _frames(5)

	if "--shots" in OS.get_cmdline_user_args():
		await _take_shots()
		_restore()
		quit(0)
		return
	await _test_open_and_close()
	await _test_mouse()
	await _test_renderer_question()
	_test_new_game()
	await _test_renderer_restart()	# el juego se está cerrando: sigue en _finalize


func _test_open_and_close() -> void:
	_check(_button("Continue").has_focus(), "el menú empieza en Continuar")
	await _open_with_keys()
	_check(_screen() != null and _screen().visible, "Enter en Opciones abre el submenú")
	_check(not (_menu.get_node(^"MenuCenter") as Control).visible, "y el menú se esconde")
	await _move_mouse(Vector2(540, 480))
	_check(root.gui_get_focus_owner() == null, "los botones escondidos no atienden al ratón")
	await _select("text_speed")
	await _press_key(KEY_RIGHT)
	_check(_value("text_speed") == "fast", "las opciones se cambian como en el mapa")
	await _press_key(KEY_ESCAPE)
	_check(_screen() == null and (_menu.get_node(^"MenuCenter") as Control).visible, "Esc vuelve al menú de inicio")
	_check(_button("Options").has_focus(), "con Opciones elegido")
	_check(_saved_options()["text_speed"] == "fast", "y lo cambiado queda en la partida guardada")
	await _press_key(KEY_UP)
	_check(_button("NewGame").has_focus(), "el menú sigue funcionando")


func _test_mouse() -> void:
	await _click(_button("Options").get_global_rect().get_center())
	await _frames(3)
	_check(_screen() != null, "también se abre con un clic")
	await _click((_screen().call(&"GetList").call(&"GetValueRect", "quality", 0) as Rect2).get_center())
	await _press_key(KEY_Z)
	_check(_screen() != null and not _screen().call(&"IsDropdownOpen"), "Z cierra primero la lista de calidades")
	await _click((_screen().call(&"GetList").call(&"GetValueRect", "quality", 0) as Rect2).get_center())
	await _click((_screen().call(&"GetDropdownItemRect", 0) as Rect2).get_center())
	_check(_value("quality") == "low" and is_equal_approx(root.scaling_3d_scale, 0.75), "la calidad se aplica al momento")
	await _press_key(KEY_Z)
	_check(_screen() == null and FileAccess.get_file_as_string(SETTINGS[0]).contains("low"), "y se guarda en el equipo al salir")


func _test_renderer_question() -> void:
	await _open_with_keys()
	await _ask_renderer()
	var panel := _menu.get_node(^"DialoguePanel") as Control
	_check(panel.visible and panel.get_index() > _screen().get_index(), "la pregunta sale encima de las Opciones")
	_check(not (panel.get(&"_full_dialogue_text") as String).contains("partida"), "sin hablar de guardar la partida")
	await _press_key(KEY_DOWN)
	await _press_key(KEY_ENTER)
	_check(not _dialogue().call(&"is_active") and not _screen().call(&"IsAsking") and _value("renderer") == _current, "«No» deja el renderizador que había")
	await _press_key(KEY_Z)
	_check(_screen() == null and _button("Options").has_focus(), "y se puede volver al menú")


func _test_new_game() -> void:
	_check(_partida.call(&"StartNewGameFromSeed") and _partida.call(&"GetOption", "text_speed") == "fast", "una partida nueva conserva las opciones elegidas")
	_partida.call(&"LoadOrCreate")


func _test_renderer_restart() -> void:
	var before := FileAccess.get_md5(TEST_DIR + "/partida.dat")
	await _open_with_keys()
	await _ask_renderer()
	await _press_key(KEY_F)
	await create_timer(1.1).timeout
	_check((_screen().call(&"GetDescription") as String).begins_with("Reiniciando"), "«Sí» avisa de que se reinicia")
	_check(FileAccess.get_md5(TEST_DIR + "/partida.dat") == before, "sin tocar la partida")
	_check(not FileAccess.file_exists(SETTINGS[1]), "el renderizador nuevo no se guarda hasta que el juego funciona con él")
	_restore()
	_expects_restart = true


## Deja la partida y los ajustes como estaban.
func _restore() -> void:
	_partida.call(&"DeleteSaveFiles")
	DirAccess.remove_absolute(ProjectSettings.globalize_path(TEST_DIR))
	for path in SETTINGS:
		if _settings[path] != null:
			FileAccess.open(path, FileAccess.WRITE).store_buffer(_settings[path])
		elif FileAccess.file_exists(path):
			DirAccess.remove_absolute(ProjectSettings.globalize_path(path))
	_partida.call(&"SetSaveDirectory", _real_dir)
	_partida.call(&"LoadOrCreate")


func _finalize() -> void:
	if _expects_restart:
		_check(OS.is_restart_on_exit_set(), "«Sí» cierra el juego para volver a abrirlo")
		var arguments := " ".join(OS.get_restart_on_exit_arguments())
		_check(arguments.ends_with("--rendering-method %s -- --motor=%s" % [_other, _other]), "con el renderizador elegido: %s" % arguments)
		OS.set_restart_on_exit(false)
	print("\nRESULTADO: ", "OK" if _failures.is_empty() else "FALLOS %s" % [_failures])
	quit(0 if _failures.is_empty() else 1)


func _take_shots() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(SHOTS))
	FileAccess.open(SHOTS + "/.gdignore", FileAccess.WRITE)
	await _shot("inicio_menu")
	await _open_with_keys()
	await create_timer(0.4).timeout
	await _shot("inicio_opciones")
	await _ask_renderer()
	await create_timer(0.3).timeout
	await _shot("inicio_pregunta")


func _shot(shot_name: String) -> void:
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png("%s/%s.png" % [SHOTS, shot_name])
