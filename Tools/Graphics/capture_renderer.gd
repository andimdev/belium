extends SceneTree

## Capturas del mapa real con el motor gráfico en uso, para comparar Vulkan y OpenGL con la misma hora, clima y sitio.
## Necesita ventana (no headless) y no guarda la partida:
##   GODOT --path . --rendering-method gl_compatibility --fixed-fps 60 -s res://Tools/Graphics/capture_renderer.gd -- <carpeta> [<nombres,con,comas>]
## Con un Vulkan por software (sin GPU) no sirve: Terrain3D se cierra.

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"

## Nombre, hora, sitio del jugador (x, z) y teclas de prueba del clima («+» delante = Mayús; sin ellas, primavera despejada).
const SHOTS := [
	["pueblo_dia", 11.0, Vector2(2, -12)],
	["pueblo_tarde", 17.6, Vector2(2, -12)],
	["pueblo_noche", 22.0, Vector2(2, -12)],
	["estanque_dia", 11.0, Vector2(-9, 7)],
	["lago_dia", 11.0, Vector2(88, -70)],
	["lago_noche", 22.0, Vector2(88, -70)],
	["arena_dia", 11.0, Vector2(64, 71)],
	["arena_noche", 22.0, Vector2(64, 71)],
	["lluvia", 11.0, Vector2(2, -12), "F6"],
	["tormenta_noche", 22.0, Vector2(2, -12), "F7"],
	["niebla", 12.0, Vector2(2, -12), "L 2 2 2"],
	["nieve", 12.0, Vector2(64, 71), "K 4 4"],
	["arena_viento", 12.0, Vector2(64, 71), "I +7"],
]


func _init() -> void:
	_run.call_deferred()


func _frames(count: int) -> void:
	for i in count:
		await process_frame


func _press(key_name: String) -> void:
	var event := InputEventKey.new()
	event.shift_pressed = key_name.begins_with("+")
	event.physical_keycode = OS.find_keycode_from_string(key_name.trim_prefix("+"))
	event.keycode = event.physical_keycode
	event.pressed = true
	Input.parse_input_event(event)
	await _frames(2)


func _run() -> void:
	var args := OS.get_cmdline_user_args()
	var folder := args[0]
	var wanted: PackedStringArray = args[1].split(",", false) if args.size() > 1 else PackedStringArray()
	DirAccess.make_dir_recursive_absolute(folder)
	# Sin GPU lo caro es dibujar: en OpenGL solo se dibujan los fotogramas de cada captura. Necesita --fixed-fps.
	var can_pause := RenderingServer.get_current_rendering_method() == "gl_compatibility"
	RenderingServer.render_loop_enabled = not can_pause
	root.disable_3d = not can_pause
	var map := (load(MAP) as PackedScene).instantiate()
	root.add_child(map)
	current_scene = map
	for overlay: NodePath in [^"Rendimiento", ^"Ui"]:
		if root.has_node(overlay):
			root.get_node(overlay).set(&"visible", false)
	while root.get_node(^"Graficos").call(&"IsPreparingMap"):	# en OpenGL, su pantalla de carga tapa el mapa
		await process_frame
	await _frames(30)
	var player := map.get_node(^"World/Player3D") as Node3D
	await _press("L")
	await _press("F2")
	for shot: Array in SHOTS:
		if not wanted.is_empty() and not wanted.has(shot[0]):
			continue
		player.global_position = Vector3(shot[2].x, player.global_position.y, shot[2].y)
		player.call(&"ResetVisualInterpolation")
		map.get_node(^"CameraRig").call(&"SnapNow")
		map.get_node(^"Sky/TimeOfDay").set(&"current_time", shot[1])
		await _frames(20)
		if shot.size() > 3:
			for key: String in (shot[3] as String).split(" ", false):
				await _press(key)
		await _frames(420 if shot.size() > 3 else 150)
		map.get_node(^"Sky/TimeOfDay").set(&"current_time", shot[1])
		RenderingServer.render_loop_enabled = true
		root.disable_3d = false
		await _frames(5 if can_pause else 10)
		await RenderingServer.frame_post_draw
		root.get_texture().get_image().save_png("%s/%s.png" % [folder, shot[0]])
		print("CAPTURA ", shot[0])
		RenderingServer.render_loop_enabled = not can_pause
		root.disable_3d = not can_pause
	quit()
