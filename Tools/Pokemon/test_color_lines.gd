extends SceneTree
## Líneas o puntos de otro color en los Pokémon 3D vistos de lejos (mipmaps de la máscara *_lym). Con ventana. Guía: Docs/pokemon_3d.md, §Líneas de otro color.
##   GODOT --path . -s res://Tools/Pokemon/test_color_lines.gd -- --out <carpeta> [opciones]
##     --mode neutral   visor de luz neutra a la distancia de las cámaras del mapa: quieto, caminando y corriendo, por detrás, de lado y 3/4. Cada foto
##                      (_1x) va con la misma a 4 veces la resolución y reducida (_ref), que no tiene esos defectos. (por defecto)
##     --mode close     lo mismo de cerca (cuerpo entero y cabeza), una foto por vista
##     --mode map       en el mapa con la cámara del juego, a las horas de --hours (12,18.5,22)
##     --mode fps       en el mapa con --uid de seguidor (en memoria), caminando y corriendo: FPS y ms de GPU, sin fotos
##     --mode walk      como fps, pero con fotos seguidas del seguidor de verdad
##     --only pm0445_52,pm0387   --shiny 0|1 (solo una variante)
## Después: python Tools/Pokemon/measure_color_lines.py <carpeta antes> <carpeta después>
## No guarda la partida (usar con un APPDATA de copia).

const VIEW_SCRIPT := "res://Source/Pokemon/PokemonView3D.cs"
const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
const IDS := "pm0445_52,pm0387,pm0445_51,pm0009_51,pm0006_52,pm0003_51,pm0350,pm0376,pm0491,pm0315"
const SIZE := 400
const YAWS := {"espalda": 90.0, "lado": 0.0, "tres_cuartos": 45.0}	# la cámara mira hacia +X
const CAMERAS := {"arena": Vector3(-12, 12, 0), "lago": Vector3(-16, 6.5, 0)}

var _out := ""
var _shiny := [false, true]


func _initialize() -> void:
	_run.call_deferred(OS.get_cmdline_user_args())
	create_timer(1500.0).timeout.connect(func():
		print("Líneas: tiempo agotado")
		quit(2))


func _arg(args: PackedStringArray, key: String, fallback: String) -> String:
	return args[args.find(key) + 1] if key in args else fallback


func _run(args: PackedStringArray) -> void:
	_out = _arg(args, "--out", ProjectSettings.globalize_path("user://pokemon_lines"))
	DirAccess.make_dir_recursive_absolute(_out)
	var ids := _arg(args, "--only", IDS).split(",")
	if "--shiny" in args:
		_shiny = [_arg(args, "--shiny", "0") == "1"]
	match _arg(args, "--mode", "neutral"):
		"map":
			await _map(ids, _arg(args, "--hours", "12,18.5,22").split(","))
		"fps":
			await _follow(_arg(args, "--uid", "c0445003"), false)
		"walk":
			await _follow(_arg(args, "--uid", "c0445003"), true)
		"close":
			await _neutral(ids, true)
		_:
			await _neutral(ids, false)
	print("Líneas: terminado")
	quit(0)


func _spawn(id: String, shiny: bool, parent: Node) -> Node3D:
	var view := Node3D.new()
	view.set_script(load(VIEW_SCRIPT))
	view = instance_from_id(view.get_instance_id()) as Node3D
	view.set(&"LoadInBackground", false)
	view.set(&"AutoBlink", false)
	view.set(&"Shiny", shiny)
	parent.add_child(view)
	view.call(&"ShowSpecies", id.get_slice("_", 0), int(id.get_slice("_", 1)) if "_" in id else 0)
	for i in 12:
		await process_frame
	if view.get(&"Model") == null:
		print("  sin modelo: ", id)
		view.free()
		return null
	return view


## Deja el modelo en el segundo `at` del clip, parado.
func _pose(view: Node3D, clip: String, at: float) -> bool:
	var player := view.get(&"Animations") as AnimationPlayer
	var found := str(view.call(&"FindClip", clip))
	if player == null or found.is_empty():
		return false
	player.speed_scale = 0.0
	player.play(found, 0.0)
	player.seek(fposmod(at, player.get_animation(found).length), true)
	return true


func _viewport(size: int, world: World3D) -> SubViewport:
	var sub := SubViewport.new()
	sub.size = Vector2i(size, size)
	sub.msaa_3d = root.msaa_3d
	sub.world_3d = world
	sub.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	root.add_child(sub)
	var cam := Camera3D.new()
	sub.add_child(cam)
	cam.current = true
	return sub


func _neutral(ids: PackedStringArray, close: bool) -> void:
	var world := World3D.new()
	var near := _viewport(SIZE if not close else 900, world)
	var fine := _viewport(SIZE * 4 if not close else 64, world)
	var env := Environment.new()
	env.background_mode = Environment.BG_COLOR
	env.background_color = Color(0.32, 0.36, 0.42)
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color(0.75, 0.78, 0.85)
	env.ambient_light_energy = 0.6
	env.tonemap_mode = Environment.TONE_MAPPER_FILMIC
	var holder := WorldEnvironment.new()
	holder.environment = env
	near.add_child(holder)
	var sun := DirectionalLight3D.new()
	sun.rotation_degrees = Vector3(-50, -60, 0)
	sun.light_energy = 1.3
	near.add_child(sun)
	for id in ids:
		for shiny in _shiny:
			var view := await _spawn(id, shiny, near)
			if view == null:
				continue
			var tag: String = id + ("_shiny" if shiny else "")
			var height := _height(view)
			for yaw_name in YAWS:
				view.rotation_degrees.y = YAWS[yaw_name]
				if close:
					_pose(view, "battlewait01_loop", 0.0) or _pose(view, "defaultwait01_loop", 0.0)
					var cam := near.get_camera_3d()
					cam.fov = 30
					cam.position = Vector3(0, height * 0.55, 0) + Vector3(-1, 0.6, 0).normalized() * height * 2.6
					cam.look_at(Vector3(0, height * 0.5, 0))
					await _save(near, null, "%s/cerca__%s__%s" % [_out, tag, yaw_name])
					continue
				for cam_name in CAMERAS:
					# Quieto y dos paseos cortos; el modelo avanza como en el juego, para que los píxeles cambien de sitio.
					for walk in [["quieto", "battlewait01_loop", 1, 0.0], ["camina", "walk01_loop", 6, 2.0], ["corre", "run01_loop", 6, 5.0]]:
						if cam_name == "lago" and walk[0] == "corre":
							continue
						for step in walk[2]:
							var t: float = 0.13 + step / 30.0
							if not _pose(view, walk[1], t) and not (walk[0] == "quieto" and _pose(view, "defaultwait01_loop", t)):
								continue
							view.position = Vector3.ZERO
							view.position = view.global_basis.z * float(walk[3]) * step / 30.0 - _root_offset(view)
							for sub in [near, fine]:
								var cam: Camera3D = sub.get_camera_3d()
								cam.fov = rad_to_deg(2.0 * atan(tan(deg_to_rad(21.0)) * SIZE / 720.0))	# el encuadre del juego a 720 de alto
								cam.position = CAMERAS[cam_name] + Vector3(0, height * 0.5, 0)
								cam.look_at(Vector3(0, height * 0.5, 0))
							await _save(near, fine, "%s/%s__%s__%s_%s_%d" % [_out, cam_name, tag, yaw_name, walk[0], step])
			view.free()
			print("  ", tag)


## Avance del hueso raíz: los clips de caminar y correr mueven el modelo y lo sacarían de la foto.
func _root_offset(view: Node3D) -> Vector3:
	for sk: Skeleton3D in view.find_children("*", "Skeleton3D", true, false):
		if sk.is_visible_in_tree():
			for bone in ["Origin", "origin"]:
				if sk.find_bone(bone) >= 0:
					var p := sk.global_transform * sk.get_bone_global_pose(sk.find_bone(bone)).origin
					return Vector3(p.x, 0, p.z)
	return Vector3.ZERO


func _height(view: Node3D) -> float:
	var top := 0.5
	for sk: Skeleton3D in view.find_children("*", "Skeleton3D", true, false):
		if sk.is_visible_in_tree():
			for b in sk.get_bone_count():
				var y := (sk.global_transform * sk.get_bone_global_pose(b).origin).y - view.global_position.y
				if y < 6.0:
					top = maxf(top, y)
	return top


func _save(near: SubViewport, fine: SubViewport, path: String) -> void:
	for i in 2:
		await process_frame
	await RenderingServer.frame_post_draw
	near.get_texture().get_image().save_png(path + ("_1x.png" if fine else ".png"))
	if fine:
		var image := fine.get_texture().get_image()
		image.convert(Image.FORMAT_RGB8)
		image.shrink_x2()
		image.shrink_x2()
		image.save_png(path + "_ref.png")


func _press(key: Key) -> void:
	for down in [true, false]:
		var event := InputEventKey.new()
		event.physical_keycode = key
		event.keycode = key
		event.pressed = down
		Input.parse_input_event(event)
		await process_frame
		await process_frame


## Carga el mapa con primavera despejada y la hora parada, y pone al jugador en la plaza de Pueblo Arena.
func _open_map() -> Node3D:
	change_scene_to_file(MAP)
	var player: Node3D = null
	while player == null:
		await process_frame
		player = get_first_node_in_group(&"grid_movement_actor_3d") as Node3D
	await create_timer(3.0).timeout
	await _hour(12.0)
	_place(player, Vector2(58, 88))
	await create_timer(4.0).timeout
	for key in [KEY_L, KEY_F2]:
		await _press(key)
	for layer in root.find_children("*", "CanvasLayer", true, false):
		layer.visible = false
	await create_timer(5.0).timeout
	return player


func _hour(hour: float) -> void:
	var clock := current_scene.get_node(^"Sky/TimeOfDay")
	clock.set(&"system_sync", false)
	clock.set(&"game_time_enabled", false)
	clock.set(&"current_time", hour)
	await create_timer(0.5).timeout


func _place(player: Node3D, xz: Vector2) -> void:
	var p := player.global_position
	p.x += roundf(xz.x - p.x)
	p.z += roundf(xz.y - p.z)
	player.global_position = player.call(&"GroundPosition", p, true)
	player.call(&"ResetVisualInterpolation")
	current_scene.get_node(^"CameraRig").call(&"SnapNow")


func _map(ids: PackedStringArray, hours: PackedStringArray) -> void:
	var player := await _open_map()
	var follower := player.get_node(^"PokemonFollower") as Node3D
	follower.process_mode = Node.PROCESS_MODE_DISABLED
	follower.visible = false
	player.call(&"SetSpriteVisible", false)
	for hour in hours:
		await _hour(float(hour))
		await create_timer(3.0).timeout
		var status: Dictionary = root.get_node(^"Clima").call(&"GetStatus")
		print("HORA %s: cielo %.2f, clima %s" % [hour, current_scene.get_node(^"Sky/TimeOfDay").get(&"current_time"), status.get("weather_name")])
		for id in ids:
			for shiny in _shiny:
				var view := await _spawn(id, shiny, current_scene)
				if view == null:
					continue
				view.global_position = player.global_position + Vector3(0, 0.42 if id == "pm0445_52" else 0.0, 0)
				for yaw_name in YAWS:
					view.rotation_degrees.y = YAWS[yaw_name]
					for clip in ["walk01_loop", "run01_loop"]:
						if not _pose(view, clip, 0.13):
							continue
						for i in 20 if yaw_name == "espalda" else 4:
							await process_frame
						await RenderingServer.frame_post_draw
						root.get_texture().get_image().save_png("%s/h%s__%s%s__%s_%s.png" % [_out, hour, id, "_shiny" if shiny else "", yaw_name, clip.get_slice("0", 0)])
				view.free()


## El seguidor de verdad: 4 idas y vueltas hacia el fondo y de lado, la mitad corriendo.
func _follow(uid: String, photos: bool) -> void:
	var partida := root.get_node(^"Partida")
	print("seguidor en memoria: ", partida.call(&"SetFollower", uid))
	var player := await _open_map()
	DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)	# después de cargar: las opciones del juego ponen su tope
	Engine.max_fps = 0
	var follower := player.get_node(^"PokemonFollower") as Node3D
	for i in 3000:
		if bool(follower.get(&"IsActive")) and not bool(follower.get(&"IsSummoning")):
			break
		await process_frame
	await create_timer(2.0).timeout
	var view := follower.get(&"View") as Node3D
	print("ventana %s, seguidor %s forma %s, activo %s, clima %s" % [root.size, view.get(&"SpeciesId"), view.get(&"Form"), follower.get(&"IsActive"),
		root.get_node(^"Clima").call(&"GetStatus").get("weather_name")])
	var rid := root.get_viewport_rid()
	RenderingServer.viewport_set_measure_render_time(rid, true)
	for shiny in (_shiny if photos else [false]):
		view.set(&"Shiny", shiny)
		var frames := []
		var gpu := []
		var shot := 0
		for lap in (1 if photos else 2):
			for run in [false, true]:
				if run:
					Input.action_press(&"run")
				for action in [&"move_right", &"move_left", &"move_up", &"move_down"]:
					Input.action_press(action)
					var start := Time.get_ticks_usec()
					var last := start
					var seconds := 1.2 if run else 2.0
					while last - start < seconds * 1e6:
						await process_frame
						var now := Time.get_ticks_usec()
						frames.append((now - last) / 1000.0)
						last = now
						gpu.append(RenderingServer.viewport_get_measured_render_time_gpu(rid))
						if photos and frames.size() % 6 == 0:
							await RenderingServer.frame_post_draw
							root.get_texture().get_image().save_png("%s/paseo%s_%s_%s_%03d.png" % [_out, "_shiny" if shiny else "", "corre" if run else "camina", str(action).trim_prefix("move_"), shot])
							shot += 1
					Input.action_release(action)
				Input.action_release(&"run")
		if not photos:
			var total := 0.0
			for ms in frames:
				total += ms
			frames.sort()
			gpu.sort()
			var n := frames.size()
			print("FPS %.1f de media (%d fotogramas); mediana %.2f ms, p99 %.2f ms; GPU mediana %.2f ms, p95 %.2f ms" % [n * 1000.0 / total, n,
				frames[n / 2], frames[int(n * 0.99)], gpu[n / 2], gpu[int(n * 0.95)]])
