extends SceneTree

## Prueba del submenú de Guardado (Source/UI/Save, Scenes/GUI/sub_menu_save.tscn) desde el menú del mapa. Trabaja con una
## copia de la partida en user://SaveTest_screen y la borra al terminar: user://Saved no se toca.
## Uso: GODOT --headless --path . -s res://Tools/Save/test_save_screen.gd
## Capturas de los cuatro personajes (con ventana, no headless), en Tools/Save/_shots:
##   GODOT --path . -s res://Tools/Save/test_save_screen.gd -- --shots
## Sale con 0 si todo pasa, 1 si algo falla.

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
const TEST_DIR := "user://SaveTest_screen"
const SHOTS := "res://Tools/Save/_shots"
const SIZES: Array[Vector2i] = [Vector2i(1080, 720), Vector2i(1280, 720), Vector2i(1920, 1080)]
const SCREEN := ^"Interface/SubMenuSave"

var _failures: Array[String] = []
var _partida: Node
var _map: Node
var _ui: Node
var _saves := 0


func _init() -> void:
	_run.call_deferred()


func _check(ok: bool, message: String) -> void:
	print(("OK   " if ok else "FAIL ") + message)
	if not ok:
		_failures.append(message)


func _frames(count: int) -> void:
	for i in count:
		await process_frame


func _press_key(code: Key, echo := false) -> void:
	for pressed: bool in [true, false]:
		if echo and not pressed:
			continue
		var event := InputEventKey.new()
		event.keycode = code
		event.physical_keycode = code
		event.pressed = pressed
		event.echo = echo
		Input.parse_input_event(event)
		await _frames(3)


func _click(at: Vector2) -> void:
	for pressed: bool in [true, false]:
		var event := InputEventMouseButton.new()
		event.button_index = MOUSE_BUTTON_LEFT
		event.pressed = pressed
		event.position = at
		event.global_position = at
		root.push_input(event, true)
		await _frames(2)


func _screen() -> Control:
	return _ui.get_node_or_null(SCREEN) as Control


func _open_screen() -> void:
	if int(_ui.call(&"get_interface_mode")) == 0:
		_ui.call(&"_open_menu")
		await _frames(2)
	(_ui.get_node(^"Interface/Menu") as Control).emit_signal(&"option_activated", &"save")
	await _frames(4)


func _file_hash() -> String:
	return FileAccess.get_md5(TEST_DIR + "/partida.dat")


func _run() -> void:
	var args := OS.get_cmdline_user_args()
	var map_path := MAP
	for arg in args:
		if arg.begins_with("--map="):
			map_path = arg.trim_prefix("--map=")
	_partida = root.get_node(^"Partida")
	var real_dir: String = _partida.call(&"GetSaveDirectory")
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(TEST_DIR))
	DirAccess.copy_absolute(real_dir.path_join("partida.dat"), ProjectSettings.globalize_path(TEST_DIR + "/partida.dat"))
	_partida.call(&"SetSaveDirectory", TEST_DIR)
	_check(_partida.call(&"LoadOrCreate") == "loaded", "la copia de la partida se carga")
	_partida.connect(&"GameSaved", func(_path: String) -> void: _saves += 1)
	_map = (load(map_path) as PackedScene).instantiate()
	root.add_child(_map)
	_ui = _map.get_node(^"UIRoot")
	await create_timer(2.0).timeout

	if "--shots" in args:
		await _take_shots()
	else:
		await _test_open_and_data()
		await _test_save()
		await _test_failure()
		await _test_closing()

	_map.queue_free()
	await _frames(3)
	_partida.call(&"DeleteSaveFiles")
	DirAccess.remove_absolute(ProjectSettings.globalize_path(TEST_DIR))
	_partida.call(&"SetSaveDirectory", real_dir)
	_partida.call(&"LoadOrCreate")
	print("\nRESULTADO: ", "OK" if _failures.is_empty() else "FALLOS %s" % [_failures])
	quit(0 if _failures.is_empty() else 1)


func _test_open_and_data() -> void:
	var before := _file_hash()
	await _open_screen()
	var screen := _screen()
	_check(screen != null and screen.visible, "«Guardar» abre el submenú")
	_check(_saves == 0 and _file_hash() == before, "abrirlo no guarda nada")
	_check(not (_ui.get_node(^"Interface/Menu") as Control).visible, "el menú queda oculto debajo")
	_check(not (_ui.get_node(^"Interface/TimeCard") as Control).visible, "la tarjeta de tiempo del menú no se ve encima")

	var party: Array = _partida.call(&"GetPartySummary")
	var images: PackedStringArray = screen.call(&"GetTeam").call(&"GetImagePaths")
	_check(images.size() == party.size(), "hay una imagen por Pokémon del equipo (%d)" % images.size())
	for i in images.size():
		_check(images[i].contains(party[i]["species"]), "puesto %d: %s" % [i + 1, images[i].get_file()])
	var values: PackedStringArray = screen.call(&"GetInfo").call(&"GetValues")
	print("     tabla: ", values)
	var status: Dictionary = root.get_node(^"Clima").call(&"GetStatus")
	_check(values[0].contains("%d de %s" % [status["day"], String(status["season_name"]).to_lower()]) and values[0].contains(":")
		and values[0].contains("° C"), "momento: estación, fecha, hora y temperatura")
	_check(values[1] == _map.call(&"get_active_camera_zone_display_name"), "ubicación: la CameraZone del jugador")
	_check(values[2].contains("min"), "tiempo de juego")
	_check(int(values[3]) == int(_partida.call(&"GetCaughtSpeciesCount")) and int(values[3]) > 0, "Pokédex: especies distintas")
	var obtained: PackedStringArray = screen.call(&"GetMedals").call(&"GetObtained")
	_check(obtained.size() == int(_partida.call(&"GetContinueSummary")["badges"]), "medallas en color: %s" % ", ".join(obtained))
	var card: Object = screen.call(&"GetCard")
	_check(String(card.call(&"GetImagePath")).contains("_card.png"), "tarjeta: %s" % card.call(&"GetImagePath"))
	var follower: Array = party.filter(func(p: Dictionary) -> bool: return p["uid"] == _partida.call(&"GetFollower"))
	var follower_image: String = card.call(&"GetFollowerImagePath")
	_check(follower_image.contains(follower[0]["species"]) if follower.size() == 1 else follower_image == "", "seguidor: %s" % follower_image.get_file())
	_check(screen.get_node(^"Content/Card/Window/Follower").get_index() > screen.get_node(^"Content/Card/Window/Character").get_index(),
		"el seguidor va por delante del personaje")
	_check(int(card.call(&"GetPrestige")) in range(0, 201), "Prestigio entre 0 y 200")


func _test_save() -> void:
	var screen := _screen()
	var before := _file_hash()
	await _press_key(KEY_ENTER, true)
	_check(not screen.call(&"IsSaving"), "el Enter mantenido al abrir no guarda")
	var sound := screen.get_node(^"GUI_Save") as AudioStreamPlayer
	_check(sound.bus == &"Interface" and AudioServer.get_bus_index(sound.bus) > 0, "el sonido va por el bus Interface")
	_press_key(KEY_ENTER)
	await _frames(4)
	_check(screen.call(&"IsSaving") and screen.call(&"GetIndicatorText") == "Guardando...", "aparece «Guardando...»")
	await _press_key(KEY_ESCAPE)
	await _press_key(KEY_ENTER)
	_check(_screen() == screen, "mientras guarda no se puede salir ni guardar otra vez")
	_check(await screen.SaveFinished, "guardado correcto")
	_check(sound.playing, "suena GUI_Save")
	_check(_saves == 1 and _file_hash() != before, "se escribió partida.dat una sola vez")
	_check(_partida.call(&"VerifyDat", TEST_DIR + "/partida.dat") == "", "el archivo guardado es válido")
	var now := Time.get_datetime_dict_from_system()
	_check(String(screen.call(&"GetLastSavedText")).contains("%02d/%02d/%d" % [now.day, now.month, now.year]), screen.call(&"GetLastSavedText"))


func _test_failure() -> void:
	var screen := _screen()
	# Una partida que no se puede escribir: su carpeta es un archivo.
	var blocked := TEST_DIR + "/bloqueo"
	FileAccess.open(blocked, FileAccess.WRITE).close()
	_partida.call(&"SetSaveDirectory", blocked)
	_press_key(KEY_F)
	await _frames(2)
	_check(not await screen.SaveFinished, "si no se puede escribir, lo avisa (los errores de arriba son de esta prueba)")
	_check(screen.call(&"GetIndicatorText") == "No se pudo guardar", "aviso: No se pudo guardar")
	_partida.call(&"SetSaveDirectory", TEST_DIR)
	DirAccess.remove_absolute(ProjectSettings.globalize_path(blocked))


func _test_closing() -> void:
	await _press_key(KEY_Z)
	_check(_screen() == null and (_ui.get_node(^"Interface/Menu") as Control).visible, "Z vuelve al menú")
	await _open_screen()
	await _press_key(KEY_DOWN)
	_check(int(_screen().call(&"GetSelected")) == 1, "abajo elige «Volver a tu aventura»")
	await _press_key(KEY_ENTER)
	_check(_screen() == null and int(_ui.call(&"get_interface_mode")) == 0, "«Volver a tu aventura» cierra también el menú")
	_check(not root.get_node(^"ControlJugador").call(&"IsLocked"), "el jugador vuelve a moverse")
	await _open_screen()
	var saves := _saves
	await _click((_screen().call(&"GetButtonRect", 0) as Rect2).get_center())
	_check(_screen().call(&"IsSaving"), "un clic en «Guardar tu progreso» guarda")
	await _screen().SaveFinished
	await _press_key(KEY_ESCAPE)
	var left := _ui.get_node(^"Interface").find_children("GUI_Save*", "AudioStreamPlayer", true, false)
	_check(_saves == saves + 1 and left.size() == 1 and left[0].playing, "al salir enseguida, el sonido termina de sonar")
	_ui.call(&"_close_menu")


func _take_shots() -> void:
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(SHOTS))
	var overlay := root.get_node_or_null(^"Rendimiento") as CanvasLayer
	if overlay != null:
		overlay.visible = false
	var stories := {&"cynthia_grown": "cynthia", &"cyrus": "belium", &"lucas": "lucas_dawn", &"dawn": "lucas_dawn"}
	for character: StringName in stories:
		_become(character, stories[character])
		var start := Time.get_ticks_usec()
		await _open_screen()
		print("     %s: abrir y dibujar 4 fotogramas, %d ms" % [character, (Time.get_ticks_usec() - start) / 1000])
		await create_timer(0.6).timeout
		for size: Vector2i in SIZES if character == &"cynthia_grown" else [Vector2i(1280, 720)]:
			await _shot("%s_%dx%d" % [character, size.x, size.y], size)
		if character == &"cynthia_grown":
			_press_key(KEY_ENTER)
			await create_timer(0.4).timeout
			await _shot("cynthia_guardando", root.size)
			await _screen().SaveFinished
			await create_timer(0.1).timeout
			await _shot("cynthia_guardada", root.size)
		_ui.call(&"_close_menu")
		await _frames(3)


## Cambia de personaje la copia de la partida: el juego no permite pasar de una historia a otra.
func _become(character: String, story: String) -> void:
	var dat := TEST_DIR + "/partida.dat"
	var json := TEST_DIR + "/partida.json"
	_partida.call(&"ConvertDatToJson", dat, json)
	var text := FileAccess.get_file_as_string(json)
	for field: Array in [["player_character", character], ["story_id", story]]:
		text = RegEx.create_from_string("\"%s\": \"\\w+\"" % field[0]).sub(text, "\"%s\": \"%s\"" % field)
	var file := FileAccess.open(json, FileAccess.WRITE)
	file.store_string(text)
	file.close()
	_check(_partida.call(&"ConvertJsonToDat", json, dat) == "" and _partida.call(&"LoadOrCreate") == "loaded", "partida de %s" % character)


func _shot(file: String, size: Vector2i) -> void:
	if root.size != size:
		root.size = size
		await create_timer(0.4).timeout
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png("%s/%s.png" % [ProjectSettings.globalize_path(SHOTS), file])
