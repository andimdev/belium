extends SceneTree
## Capturas de la tarjeta de tiempo a 1280×720: con el aviso de zona, sola en el mapa, en el menú con cada estación y al cerrarlo
## (con ventana, no headless):
##   GODOT --path . -s res://Tools/GUI/capture_time_card.gd [-- <carpeta>]
## Por defecto guarda en Tools/GUI/_shots/. Usa las teclas de prueba de las estaciones y no guarda la partida.

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
const SEASON_KEYS := {"summer": KEY_I, "autumn": KEY_J, "winter": KEY_K, "spring": KEY_L}

var _folder := ""


func _init() -> void:
	_run.call_deferred()


func _run() -> void:
	var args := OS.get_cmdline_user_args()
	_folder = args[0] if not args.is_empty() else ProjectSettings.globalize_path("res://Tools/GUI/_shots")
	DirAccess.make_dir_recursive_absolute(_folder)
	root.size = Vector2i(1280, 720)
	var map := (load(MAP) as PackedScene).instantiate()
	root.add_child(map)
	current_scene = map
	var overlay := root.get_node_or_null(^"Rendimiento") as CanvasLayer
	if overlay != null:
		overlay.visible = false
	var ui := map.get_node(^"UIRoot")
	var tooltip := ui.get_node(^"Interface/TooltipPlace") as Control
	# Al entrar en la primera zona sale su aviso.
	for i in 600:
		if tooltip.visible:
			break
		await process_frame
	await create_timer(1.5).timeout
	await _shoot("tooltip")
	await create_timer(5.0).timeout
	await _shoot("map")
	ui.call(&"_open_menu")
	for season: String in SEASON_KEYS:
		await _press(SEASON_KEYS[season])
		await create_timer(1.2).timeout
		await _shoot("menu_" + season)
	ui.call(&"_close_menu")
	for step in 4:
		await _shoot("closing_%d" % step)
		await create_timer(0.2).timeout
	quit()


func _press(key: Key) -> void:
	var event := InputEventKey.new()
	event.physical_keycode = key
	event.keycode = key
	event.pressed = true
	Input.parse_input_event(event)
	await process_frame


func _shoot(shot: String) -> void:
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png("%s/time_card_%s.png" % [_folder, shot])
	print("CAPTURA ", shot)
