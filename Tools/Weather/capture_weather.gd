extends SceneTree

## Capturas de cada clima y estación en el mapa real, con los FPS de cada uno. Necesita ventana (no headless):
##   GODOT --path . -s res://Tools/Weather/capture_weather.gd [-- <carpeta> [<parte del nombre>]]
## Por defecto guarda en user://WeatherShots. Usa las mismas teclas de prueba que el juego y no guarda la partida.

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"

## Nombre, teclas (con «+» delante = Mayús), hora y sitio (x, z). Vacío = como el anterior.
const SHOTS := [
	["spring_clear", "L F2", 11.0, Vector2(2, -12)],
	["spring_windy", "6", 11.0, null],
	["summer_clear", "I F2", 11.0, null],
	["summer_heavy_rain", "F6", 11.0, null],
	["summer_storm_night", "F7", 22.0, null],
	["autumn_leaves", "J F2", 15.0, null],
	["autumn_rain", "F5", 15.0, null],
	["autumn_hail", "3", 15.0, null],
	["winter_snow", "K 4 4", 12.0, null],
	["winter_fog_high", "2 2 2", 12.0, null],
	["winter_blizzard", "+5", 12.0, null],
	["lake_rain", "J F5", 12.0, Vector2(88, -70)],
	["lake_fog", "K 2 2 2", 12.0, null],
	["sandgem_snow", "4", 12.0, Vector2(64, 71)],
	["sandgem_sand", "I +7", 12.0, Vector2(64, 71)],
	["sandgem_sand_night", "I +7", 22.0, null],
]


func _init() -> void:
	_run.call_deferred()


func _press(key_name: String) -> void:
	var event := InputEventKey.new()
	event.shift_pressed = key_name.begins_with("+")
	event.physical_keycode = OS.find_keycode_from_string(key_name.trim_prefix("+"))
	event.keycode = event.physical_keycode
	event.pressed = true
	Input.parse_input_event(event)
	await process_frame
	await process_frame


func _run() -> void:
	var args := OS.get_cmdline_user_args()
	var folder := args[0] if not args.is_empty() else ProjectSettings.globalize_path("user://WeatherShots")
	DirAccess.make_dir_recursive_absolute(folder)
	DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
	Engine.max_fps = 0
	var map := (load(MAP) as PackedScene).instantiate()
	root.add_child(map)
	current_scene = map
	var overlay := root.get_node_or_null(^"Rendimiento") as CanvasLayer
	if overlay != null:
		overlay.visible = false
	await create_timer(4.0).timeout
	var player := map.get_node(^"World/Player3D") as Node3D
	for shot: Array in SHOTS:
		if args.size() > 1 and not (shot[0] as String).contains(args[1]):
			continue
		if shot[3] != null:
			player.global_position = Vector3(shot[3].x, player.global_position.y, shot[3].y)
			player.call(&"ResetVisualInterpolation")
			map.get_node(^"CameraRig").call(&"SnapNow")
			await create_timer(3.0).timeout
		map.get_node(^"Sky/TimeOfDay").set(&"current_time", shot[2])
		# Clima lee la hora del cielo cada pocos fotogramas; sin la espera, la tecla de estación usaría la anterior.
		await create_timer(0.5).timeout
		for key: String in (shot[1] as String).split(" ", false):
			await _press(key)
		await create_timer(7.0).timeout
		var frames := Engine.get_frames_drawn()
		var start := Time.get_ticks_usec()
		await create_timer(2.0).timeout
		var fps := (Engine.get_frames_drawn() - frames) * 1e6 / (Time.get_ticks_usec() - start)
		await RenderingServer.frame_post_draw
		root.get_texture().get_image().save_jpg("%s/%s.jpg" % [folder, shot[0]], 0.92)
		print("CAPTURA %s: %.0f FPS, %s" % [shot[0], fps, root.get_node(^"Clima").call(&"GetStatus")["weather_name"]])
	print("CAPTURAS EN ", folder)
	quit()
