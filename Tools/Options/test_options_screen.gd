extends SceneTree

## Prueba del submenú de Opciones (Source/UI/Options, Scenes/GUI/sub_menu_options.tscn) desde el menú del mapa. Trabaja con una
## copia de la partida en user://OptionsTest y deja user://opciones.cfg y user://motor_grafico.cfg como estaban. Lo último que
## prueba es el cambio de renderizador: el juego se cierra solo y aquí se anula el reinicio (_finalize).
## Uso: GODOT --headless --path . -s res://Tools/Options/test_options_screen.gd
## Capturas (con ventana, no headless), en Tools/Options/_shots:
##   GODOT --path . -s res://Tools/Options/test_options_screen.gd -- --shots        (con --quick, solo a 1080×720)
## Sale con 0 si todo pasa, 1 si algo falla.

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
const TEST_DIR := "user://OptionsTest"
const SHOTS := "res://Tools/Options/_shots"
const SIZES: Array[Vector2i] = [Vector2i(1080, 720), Vector2i(1280, 720), Vector2i(1920, 1080)]
const SCREEN := ^"Interface/SubMenuOptions"
const SETTINGS: Array[String] = ["user://opciones.cfg", "user://motor_grafico.cfg"]

var _failures: Array[String] = []
var _real_dir: String
var _settings := {}
var _expects_restart := false
var _partida: Node
var _graphics: Node
var _map: Node
var _ui: Node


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


func _mouse(at: Vector2, button := MOUSE_BUTTON_LEFT) -> void:
	for pressed: bool in [true, false]:
		var event := InputEventMouseButton.new()
		event.button_index = button
		event.pressed = pressed
		event.position = at
		event.global_position = at
		root.push_input(event, true)
		await _frames(2)


func _screen() -> Control:
	return _ui.get_node_or_null(SCREEN) as Control


func _list() -> Control:
	return _screen().call(&"GetList")


func _value(id: String) -> String:
	return _screen().call(&"GetValue", id)


func _selected() -> String:
	return _screen().call(&"GetSelected")


func _settle() -> void:
	var limit := Time.get_ticks_msec() + 2000
	while _list().call(&"IsScrolling") and Time.get_ticks_msec() < limit:
		await process_frame


func _open_screen() -> void:
	if int(_ui.call(&"get_interface_mode")) == 0:
		_ui.call(&"_open_menu")
		await _frames(2)
	(_ui.get_node(^"Interface/Menu") as Control).emit_signal(&"option_activated", &"options")
	await _frames(4)


func _saved() -> Dictionary:
	var json := TEST_DIR + "/leida.json"
	_partida.call(&"ConvertDatToJson", TEST_DIR + "/partida.dat", json)
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(json))
	DirAccess.remove_absolute(ProjectSettings.globalize_path(json))
	return data


func _run() -> void:
	var args := OS.get_cmdline_user_args()
	var map_path := MAP
	for arg in args:
		if arg.begins_with("--map="):
			map_path = arg.trim_prefix("--map=")
	_partida = root.get_node(^"Partida")
	_graphics = root.get_node(^"Graficos")
	for path in SETTINGS:
		_settings[path] = FileAccess.get_file_as_bytes(path) if FileAccess.file_exists(path) else null
	_real_dir = _partida.call(&"GetSaveDirectory")
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(TEST_DIR))
	DirAccess.copy_absolute(_real_dir.path_join("partida.dat"), ProjectSettings.globalize_path(TEST_DIR + "/partida.dat"))
	_partida.call(&"SetSaveDirectory", TEST_DIR)
	_check(_partida.call(&"LoadOrCreate") == "loaded", "la copia de la partida se carga")
	for id: String in ["text_speed", "battle_style", "send_to_boxes", "nicknames", "flying_pokemon", "music_album"]:
		_partida.call(&"SetOption", id, {"text_speed": "normal", "battle_style": "switch", "send_to_boxes": "manual",
			"nicknames": "give", "flying_pokemon": "individual", "music_album": "sinnohvation"}[id])
	_partida.call(&"SaveOptions")
	_graphics.call(&"SetQuality", "high")
	_graphics.call(&"SaveQuality")
	if FileAccess.file_exists(SETTINGS[1]):
		DirAccess.remove_absolute(ProjectSettings.globalize_path(SETTINGS[1]))
	root.size = SIZES[0]	# sin ventana empieza con otro tamaño
	_map = (load(map_path) as PackedScene).instantiate()
	root.add_child(_map)
	_ui = _map.get_node(^"UIRoot")
	await create_timer(1.5).timeout

	if "--shots" in args:
		await _take_shots()
	else:
		await _test_defaults()
		await _test_keyboard()
		await _test_graphics()
		await _test_game()
		await _test_mouse()
		await _test_saving()
		await _test_dialogue_speed()
		await _test_renderer_question()
		await _test_renderer_restart()
		return	# el juego se está cerrando: sigue en _finalize

	_map.queue_free()
	await _frames(3)
	_restore()
	quit(0)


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
		_check(arguments.ends_with("--rendering-method gl_compatibility -- --motor=gl_compatibility"), "con el renderizador elegido: %s" % arguments)
		OS.set_restart_on_exit(false)
	print("\nRESULTADO: ", "OK" if _failures.is_empty() else "FALLOS %s" % [_failures])
	quit(0 if _failures.is_empty() else 1)


func _test_defaults() -> void:
	await _open_screen()
	_check(_screen() != null and _screen().visible, "«Opciones» abre el submenú")
	_check(not (_ui.get_node(^"Interface/Menu") as Control).visible, "el menú queda oculto debajo")
	var expected := {"quality": "high", "renderer": "forward_plus", "text_speed": "normal", "flying_pokemon": "individual", "music_album": "sinnohvation"}
	for id: String in expected:
		_check(_value(id) == expected[id], "por defecto, %s: %s" % [id, _value(id)])
	_check(root.msaa_3d == ProjectSettings.get_setting("rendering/anti_aliasing/quality/msaa_3d")
		and root.positional_shadow_atlas_size == ProjectSettings.get_setting("rendering/lights_and_shadows/positional_shadow/atlas_size")
		and root.scaling_3d_scale == 1.0
		and root.anisotropic_filtering_level == ProjectSettings.get_setting("rendering/textures/default_filters/anisotropic_filtering_level"),
		"Alto es lo que dice project.godot")


func _test_keyboard() -> void:
	_check(_selected() == "quality", "empieza en Calidad")
	await _press_key(KEY_UP)
	_check(_selected() == "quality", "arriba del todo no da la vuelta")
	var order: Array[String] = ["quality"]
	for i in 8:
		await _press_key(KEY_DOWN)
		order.append(_selected())
	_check(", ".join(order) == ", ".join(["quality", "renderer", "text_speed", "battle_style", "send_to_boxes", "nicknames", "flying_pokemon", "music_album", "controls"]),
		"se baja por todas las filas: %s" % ", ".join(order))
	await _settle()
	_check(_list().get_global_rect().encloses((_list().call(&"GetRowRect", "controls") as Rect2).intersection(_list().get_global_rect()))
		and absf(float(_list().call(&"GetOffset")) - float(_list().call(&"GetMaxOffset"))) < 1.0, "la lista se desplaza hasta el final")
	var before := _value("controls")
	await _press_key(KEY_RIGHT)
	_check(_value("controls") == before, "Controles no cambia")
	await _press_key(KEY_E)
	await _settle()
	_check(_selected() == "quality" and float(_list().call(&"GetOffset")) < 1.0, "E pasa de la última categoría a la primera")
	await _press_key(KEY_Q, 2)
	_check(_screen().call(&"GetCategory") == "music", "Q salta a la categoría anterior")
	for id: String in order:
		_screen().get_node(^"Content/List").call(&"Reveal", id, true)
		var row: Rect2 = _list().call(&"GetRowRect", id)
		if not _list().get_global_rect().encloses(Rect2(_list().global_position.x, row.position.y, 1, row.size.y)):
			_check(false, "%s cabe entera en la lista" % id)


func _test_graphics() -> void:
	await _press_key(KEY_E, 2)
	_check(_selected() == "quality", "vuelta a Calidad")
	await _test_dropdown()
	await _choose_quality(3)
	_check(_value("quality") == "ultra" and root.msaa_3d == Viewport.MSAA_4X, "Ultra: MSAA 4x al momento")
	await _choose_quality(0)
	_check(_value("quality") == "low" and root.msaa_3d == Viewport.MSAA_DISABLED and is_equal_approx(root.scaling_3d_scale, 0.75)
		and root.positional_shadow_atlas_size == 0, "Bajo: sin MSAA, 75 % de resolución y sin sombras de faroles")
	var suns := _map.find_children("*", "DirectionalLight3D", true, false)
	for sun: DirectionalLight3D in suns:
		_check(is_equal_approx(sun.directional_shadow_max_distance, float(sun.get_meta(&"graphics_original_reach")) * 0.6), "Bajo: la sombra de %s llega menos lejos" % sun.name)
	await _choose_quality(2)
	_check(_value("quality") == "high" and root.msaa_3d == Viewport.MSAA_2X, "de vuelta en Alto")
	for sun: DirectionalLight3D in suns:
		_check(is_equal_approx(sun.directional_shadow_max_distance, float(sun.get_meta(&"graphics_original_reach"))), "Alto: la sombra de %s, como en el mapa" % sun.name)
	await _press_key(KEY_DOWN)
	var text: String = _screen().call(&"GetDescription")
	_check(text.contains("Vulkan") and text.contains("reinicia"), "Forward+ habla de Vulkan y avisa del reinicio")


## Despliega Calidad y elige un valor, los dos pasos con el ratón.
func _choose_quality(index: int) -> void:
	await _mouse((_list().call(&"GetValueRect", "quality", 0) as Rect2).get_center())
	await _mouse((_screen().call(&"GetDropdownItemRect", index) as Rect2).get_center())


func _is_dropdown_open() -> bool:
	return _screen().call(&"IsDropdownOpen")


func _highlighted() -> int:
	return _screen().call(&"GetHighlighted")


func _test_dropdown() -> void:
	var applied: Array[String] = []
	var count := func(id: String) -> void: applied.append(id)
	_graphics.connect(&"QualityChanged", count)
	for key: Key in [KEY_ENTER, KEY_F, KEY_LEFT, KEY_RIGHT]:
		await _press_key(key)
		_check(_is_dropdown_open() and _highlighted() == 2, "%s despliega Calidad en el valor en uso" % OS.get_keycode_string(key))
		await _press_key(KEY_Z)
		_check(not _is_dropdown_open() and _screen() != null, "Z cierra solo la lista")
	await _press_key(KEY_ENTER)
	await _press_key(KEY_UP, 3)
	_check(_highlighted() == 0 and _selected() == "quality", "↑ recorre la lista y se para arriba")
	_check((_screen().call(&"GetDescription") as String).contains("equipo modesto"), "y se explica el valor señalado")
	await _press_key(KEY_DOWN, 3)
	_check(_highlighted() == 3, "↓ la recorre hasta abajo")
	for key: Key in [KEY_LEFT, KEY_RIGHT, KEY_Q, KEY_E, KEY_R]:
		await _press_key(key)
	_check(_is_dropdown_open() and _highlighted() == 3 and _selected() == "quality", "las demás teclas no hacen nada con la lista abierta")
	_check(applied.is_empty() and _value("quality") == "high" and root.msaa_3d == Viewport.MSAA_2X, "recorrerla no aplica nada")
	await _press_key(KEY_ESCAPE)
	_check(not _is_dropdown_open() and _value("quality") == "high" and applied.is_empty() and (_screen().call(&"GetDescription") as String).contains("se diseñó"),
		"Esc la cierra sin cambiar la calidad")
	await _press_key(KEY_ENTER)
	await _press_key(KEY_DOWN)
	await _press_key(KEY_ENTER)
	_check(not _is_dropdown_open() and _value("quality") == "ultra" and ", ".join(applied) == "ultra", "Enter aplica el señalado, una sola vez: %s" % ", ".join(applied))
	applied.clear()
	await _choose_quality(2)
	_check(_value("quality") == "high" and ", ".join(applied) == "high", "un clic salta a Alto sin pasar por los demás")
	await _mouse((_list().call(&"GetValueRect", "quality", 0) as Rect2).get_center())
	await _mouse((_list().call(&"GetValueRect", "nicknames", 1) as Rect2).get_center() * Vector2(0.2, 1))
	_check(not _is_dropdown_open() and _selected() == "quality" and _value("nicknames") == "give", "un clic fuera la cierra y no toca lo de debajo")
	var inside := true
	for i in 4:
		await _mouse((_list().call(&"GetValueRect", "quality", 0) as Rect2).get_center())
		inside = inside and Rect2(Vector2.ZERO, root.get_visible_rect().size).encloses(_screen().call(&"GetDropdownItemRect", i))
		await _press_key(KEY_Z)
	_check(inside, "la lista cabe en la pantalla")
	_graphics.disconnect(&"QualityChanged", count)


func _test_game() -> void:
	await _press_key(KEY_DOWN)
	await _press_key(KEY_D)
	_check(_value("text_speed") == "fast" and is_equal_approx(_partida.call(&"GetTextSpeedFactor"), 2.2), "texto Rápida")
	await _press_key(KEY_DOWN)
	await _press_key(KEY_ENTER)
	_check(_value("battle_style") == "set", "Enter pasa al valor siguiente")
	await _press_key(KEY_R)
	_check(_value("battle_style") == "switch" and _value("text_speed") == "normal",
		"R restablece solo la categoría en la que se está")
	_check(not _partida.call(&"IsSpeciesFlying", "pm0397") or "pm0396" in _partida.call(&"GetFlyingLines"), "individual: solo vuelan las elegidas")
	var lines: PackedStringArray = _partida.call(&"GetFlyingLines")
	_partida.call(&"SetOption", "flying_pokemon", "always")
	_check(_partida.call(&"IsSpeciesFlying", "pm0397") and _partida.call(&"IsSpeciesFlying", "pm0445"), "Siempre: vuelan todas")
	_check(_partida.call(&"GetFlyingLines") == lines, "y se conserva lo elegido para cada línea")
	_partida.call(&"SetOption", "flying_pokemon", "individual")


func _test_mouse() -> void:
	await _mouse((_screen().call(&"GetTabRect", 1) as Rect2).get_center())
	await _settle()
	_check(_selected() == "text_speed", "pulsar la pestaña Juego lleva a ella")
	await _mouse((_list().call(&"GetValueRect", "nicknames", 1) as Rect2).get_center())
	_check(_selected() == "nicknames" and _value("nicknames") == "skip", "pulsar un valor lo elige")
	var asked: Array[String] = []
	_screen().connect(&"HelpRequested", func(id: String) -> void: asked.append(id))
	await _mouse((_list().call(&"GetHelpRect", "flying_pokemon") as Rect2).get_center())
	_check(", ".join(asked) == "flying_pokemon" and (_screen().call(&"GetDescription") as String).contains("línea evolutiva"), "el «?» explica Pokémon voladores")
	await _mouse((_screen().call(&"GetTabRect", 0) as Rect2).get_center())
	await _settle()
	await _mouse(_list().get_global_rect().get_center(), MOUSE_BUTTON_WHEEL_DOWN)
	await _settle()
	_check(float(_list().call(&"GetOffset")) > 20.0 and _selected() == "quality", "la rueda desplaza la lista sin cambiar lo elegido")
	await _mouse((_screen().call(&"GetTabRect", 2) as Rect2).get_center())
	await _settle()
	await _mouse((_list().call(&"GetValueRect", "music_album", 1) as Rect2).get_center())
	_check(_value("music_album") == "platinum", "pulsar una carátula elige el álbum")


func _test_saving() -> void:
	var before := _saved()
	await create_timer(0.6).timeout
	var album := _saved()
	_check(album["options"]["music_album"] == "platinum", "el álbum se escribe al elegirlo")
	var location: Dictionary = (album["character"] as Dictionary)["location"]
	_check(album["updated_at_utc"] == before["updated_at_utc"] and location == before["character"]["location"], "sin guardar el resto de la partida")
	await _press_key(KEY_Z)
	await _frames(3)
	_check(_screen() == null and (_ui.get_node(^"Interface/Menu") as Control).visible, "Z guarda y vuelve al menú")
	var after := _saved()
	_check(after["options"]["nicknames"] == "skip", "los ajustes quedan en la partida: %s" % after["options"])
	after["options"] = before["options"]
	_check(after == before, "y nada más cambia en ella")
	_partida.call(&"LoadOrCreate")
	_check(_partida.call(&"GetOption", "music_album") == "platinum", "al volver a cargar se recuerda el álbum")
	await _open_screen()
	_check(_value("nicknames") == "skip", "al volver a abrir se ve lo guardado")
	await _press_key(KEY_ESCAPE)
	_ui.call(&"_close_menu")


func _test_dialogue_speed() -> void:
	var panel := _ui.find_child("DialoguePanel", true, false)
	if panel == null:
		for node in _ui.find_children("*", "Control", true, false):
			if node.has_method(&"set_dialogue_text"):
				panel = node
	if panel == null:
		_check(false, "no se encontró el panel de diálogo")
		return
	for speed: Array in [["slow", 0.55], ["normal", 1.0], ["fast", 2.2]]:
		_partida.call(&"SetOption", "text_speed", speed[0])
		panel.call(&"set_dialogue_text", "Hola.", true)
		_check(is_equal_approx(panel.get(&"_text_speed_factor"), speed[1]), "los diálogos siguen la velocidad %s" % speed[0])


## Abre las Opciones en Renderizador, lo cambia y espera a que la pregunta esté escrita.
func _ask_renderer() -> void:
	if _screen() == null:
		await _open_screen()
	while _selected() != "renderer":
		await _press_key(KEY_DOWN if _selected() == "quality" else KEY_UP)
	await _press_key(KEY_RIGHT)
	_check(_dialogue().call(&"is_active") and _screen().call(&"IsAsking") and _value("renderer") == "gl_compatibility", "al cambiar el renderizador se pregunta")
	await _press_key(KEY_F)	# completa el texto
	await _frames(2)


func _dialogue() -> Node:
	return _ui.get_node(^"DialogueRunner")


func _test_renderer_question() -> void:
	var saves := [0]
	var count := func(_path: String) -> void: saves[0] += 1
	_partida.connect(&"GameSaved", count)
	await _ask_renderer()
	var panel := _ui.get_node(^"Interface/DialoguePanel") as Control
	_check(panel.visible and panel.get_index() > _screen().get_index(), "la pregunta sale encima de las Opciones")
	_check((panel.get(&"_full_dialogue_text") as String).contains("guardar la partida"), "y avisa de que hay que guardar la partida")
	await _press_key(KEY_Q)
	await _mouse((_list().call(&"GetValueRect", "quality", 0) as Rect2).get_center())
	await _press_key(KEY_ESCAPE)
	_check(_screen() != null and _screen().call(&"GetCategory") == "graphics" and _value("quality") == "high" and _dialogue().call(&"is_active"),
		"mientras se pregunta, las Opciones no atienden")
	await _press_key(KEY_DOWN)
	await _press_key(KEY_F)
	_check(not _dialogue().call(&"is_active") and not _screen().call(&"IsAsking") and _value("renderer") == "forward_plus", "«No» deja el renderizador que había")
	_check(saves[0] == 0 and not FileAccess.file_exists(SETTINGS[1]), "sin guardar nada")
	await _press_key(KEY_UP)
	_check(_selected() == "quality", "y las Opciones siguen funcionando")
	await _choose_quality(1)
	await _press_key(KEY_R)
	_check(_value("quality") == "high" and not _dialogue().call(&"is_active"), "R no pregunta si el renderizador ya es el de por defecto")

	# No se puede guardar: la carpeta de la partida es un archivo.
	FileAccess.open("user://OptionsTest/bloqueo", FileAccess.WRITE).store_string("x")
	_partida.call(&"SetSaveDirectory", TEST_DIR + "/bloqueo")
	await _ask_renderer()
	await _press_key(KEY_F)
	_check(_screen().call(&"IsRestarting") and _screen().call(&"GetIndicatorText") == "Guardando...", "«Sí» guarda primero la partida")
	await create_timer(1.3).timeout
	_check(not _screen().call(&"IsRestarting") and _value("renderer") == "forward_plus" and (_screen().call(&"GetDescription") as String).contains("No se pudo guardar"),
		"si no se pudo guardar, no se cambia ni se reinicia")
	_partida.call(&"SetSaveDirectory", TEST_DIR)
	DirAccess.remove_absolute(ProjectSettings.globalize_path(TEST_DIR + "/bloqueo"))
	_partida.disconnect(&"GameSaved", count)


func _test_renderer_restart() -> void:
	var saves := [0]
	_partida.connect(&"GameSaved", func(_path: String) -> void: saves[0] += 1)
	var before := _saved()
	await _ask_renderer()
	await _press_key(KEY_F)
	await create_timer(1.1).timeout
	_check(saves[0] == 1 and _saved()["updated_at_utc"] >= before["updated_at_utc"], "«Sí» guarda la partida entera")
	_check((_screen().call(&"GetDescription") as String).contains("Reiniciando"), "y avisa de que se reinicia")
	_check(not FileAccess.file_exists(SETTINGS[1]), "el renderizador nuevo no se guarda hasta que el juego funciona con él")
	_restore()
	_expects_restart = true


func _take_shots() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(SHOTS))
	FileAccess.open(SHOTS + "/.gdignore", FileAccess.WRITE)
	for size in SIZES:
		if "--quick" in OS.get_cmdline_user_args() and size != SIZES[0]:
			continue
		root.size = size
		await _open_screen()
		await create_timer(0.4).timeout
		await _shot("graficos_%dx%d" % [size.x, size.y])
		await _press_key(KEY_ENTER)
		await _press_key(KEY_UP)
		await create_timer(0.3).timeout
		await _shot("calidad_%dx%d" % [size.x, size.y])
		await _press_key(KEY_Z)
		if size == SIZES[2]:
			_ui.call(&"_close_menu")
			break
		await _press_key(KEY_DOWN)
		await create_timer(0.3).timeout
		await _shot("renderizador_%dx%d" % [size.x, size.y])
		await _press_key(KEY_RIGHT)
		await create_timer(0.3).timeout
		await _press_key(KEY_F)
		await create_timer(0.2).timeout
		await _shot("pregunta_%dx%d" % [size.x, size.y])
		await _press_key(KEY_DOWN)
		await _press_key(KEY_F)
		for name: String in ["juego", "musica", "controles"]:
			await _press_key(KEY_E)
			await _settle()
			await create_timer(0.3 if name != "juego" else 2.0).timeout
			await _shot("%s_%dx%d" % [name, size.x, size.y])
		for i in 3:
			await _press_key(KEY_UP)
		await _mouse((_list().call(&"GetHelpRect", "flying_pokemon") as Rect2).get_center())
		await create_timer(0.3).timeout
		await _shot("voladores_%dx%d" % [size.x, size.y])
		_ui.call(&"_close_menu")
		await _frames(3)


func _shot(file: String) -> void:
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png("%s/%s.png" % [SHOTS, file])
	print("captura: ", file)
