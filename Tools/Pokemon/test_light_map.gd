extends SceneTree
## Luz de los Pokémon (visual.light) en el mapa real, con ventana, para calibrar Strengths de PokemonLight3D.cs:
##   GODOT --path . -s res://Tools/Pokemon/test_light_map.gd [-- --uid <uid>] [--at 58,88] [--tag prado] [--face up] [--energies 1.7,2.6,3.6,4.8,6.2]
## Guarda en Tools/Pokemon/_shots/light_map/: fuerzas.png (sin luz y las 5 fuerzas, a las 22), parpadeo.png (8 fotos
## seguidas) y horas.png (12:00, 18:30 y 22:00; arriba sin la luz y abajo con ella). Comprueba que está encendida a esas horas y que no
## cambia al cruzar las 18:00 y las 07:00, cuando se encienden y se apagan las del mapa. --face up pone al Pokémon detrás del
## jugador (el peor caso para el pelo). No guarda la partida.

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
var OUT := "res://Tools/Pokemon/_shots/light_map"
const CROP := Vector2i(640, 480)
var _ok := 0
var _fail := 0


func _initialize() -> void:
	_run.call_deferred(OS.get_cmdline_user_args())
	create_timer(100.0).timeout.connect(func():
		print("Luz en el mapa: tiempo agotado")
		quit(2))


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _arg(args: PackedStringArray, key: String, fallback: String) -> String:
	return args[args.find(key) + 1] if key in args else fallback


func _run(args: PackedStringArray) -> void:
	OUT = OUT.path_join(_arg(args, "--tag", ""))
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(OUT))
	var partida := root.get_node(^"Partida")
	partida.call(&"SetFollower", _arg(args, "--uid", str(partida.call(&"GetFollower"))))
	change_scene_to_file(MAP)
	var player: Node3D = null
	while player == null:
		await process_frame
		player = get_first_node_in_group(&"grid_movement_actor_3d") as Node3D
	var follower := player.get_node(^"PokemonFollower") as Node3D
	var clock := current_scene.get_node(^"Sky/TimeOfDay") as TimeOfDay
	clock.system_sync = false
	clock.game_time_enabled = false
	var clima := root.get_node_or_null(^"Clima")	# si no, vuelve a poner su hora en cada fotograma
	if clima != null:
		clima.process_mode = Node.PROCESS_MODE_DISABLED
	clock.current_time = 22.0
	var at := _arg(args, "--at", "58,88").split_floats(",")
	var p := player.global_position
	p.x += roundf(at[0] - p.x)
	p.z += roundf(at[1] - p.z)
	player.global_position = player.call(&"GroundPosition", p, true)
	player.call(&"ResetVisualInterpolation")
	player.call(&"SetFacing", StringName(_arg(args, "--face", "left")))
	await create_timer(4.0).timeout
	for i in 900:
		if bool(follower.get(&"IsActive")) and not bool(follower.get(&"IsSummoning")):
			break
		await process_frame
	await create_timer(1.0).timeout
	var view := follower.get(&"View") as Node3D
	var light: Node3D = null
	for n in view.get_children():
		if n.name.begins_with("Light"):
			light = n
	_check(light != null and bool(light.get(&"IsLit")), "a las 22 alumbra")
	if light == null:
		quit(1)
		return
	print("jugador ", player.global_position, "  Pokémon ", follower.global_position)

	var own := float(light.get(&"_energy"))
	var energies := [0.0]
	for e in _arg(args, "--energies", "1.7,2.6,3.6,4.8,6.2").split_floats(","):
		energies.append(e)
	light.set(&"_uniform", true)
	var sheet := Image.create(CROP.x * 3, CROP.y * 2, false, Image.FORMAT_RGB8)
	for i in energies.size():
		light.set(&"_energy", energies[i])
		await _frames(4)
		sheet.blit_rect(await _photo(follower), Rect2i(Vector2i.ZERO, CROP), Vector2i(i % 3 * CROP.x, i / 3 * CROP.y))
	sheet.save_png(OUT + "/fuerzas.png")
	light.set(&"_energy", own)
	light.set(&"_uniform", false)

	sheet = Image.create(CROP.x * 4, CROP.y * 2, false, Image.FORMAT_RGB8)
	for i in 8:
		await create_timer(0.07).timeout
		sheet.blit_rect(await _photo(follower), Rect2i(Vector2i.ZERO, CROP), Vector2i(i % 4 * CROP.x, i / 4 * CROP.y))
	sheet.save_png(OUT + "/parpadeo.png")

	var controllers := []
	for node in get_nodes_in_group(&"glb_layers"):
		if bool(node.get(&"automatic_window_lights")):
			controllers.append(node)
	print("controladores de luces del mapa: ", controllers.size())
	light.set(&"_uniform", true)	# para comparar sin parpadeo
	await _frames(2)
	own = _level(light)
	await _cross(clock, light, controllers, own, 6.99, 7.0, false)
	await _cross(clock, light, controllers, own, 17.99, 18.0, true)

	var omni := light.get_node(^"Omni") as OmniLight3D
	sheet = Image.create(CROP.x * 3, CROP.y * 2, false, Image.FORMAT_RGB8)
	var hours := [12.0, 18.5, 22.0]
	for i in hours.size():
		clock.current_time = hours[i]
		await create_timer(2.0).timeout
		_check(bool(light.get(&"IsLit")) and absf(_level(light) / own - 1.0) < 0.001, "a las %.1f alumbra igual" % hours[i])
		sheet.blit_rect(await _photo(follower), Rect2i(Vector2i.ZERO, CROP), Vector2i(i * CROP.x, CROP.y))
		light.process_mode = Node.PROCESS_MODE_DISABLED	# parado, para poder apagarla a mano
		omni.visible = false
		await _frames(3)
		sheet.blit_rect(await _photo(follower), Rect2i(Vector2i.ZERO, CROP), Vector2i(i * CROP.x, 0))
		light.process_mode = Node.PROCESS_MODE_ALWAYS
		await _frames(3)
	sheet.save_png(OUT + "/horas.png")
	print("Luz en el mapa: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)


## Intensidad sin contar la altura: la luz sigue a la cabeza (Dragonair), que se mece al respirar.
func _level(light: Node3D) -> float:
	return float(light.get(&"CurrentEnergy")) / sqrt(float(light.get(&"_height")))


func _frames(n: int) -> void:
	for i in n:
		await process_frame


## Pasa de una hora a otra: las luces del mapa cambian y la del Pokémon sigue igual en todos los fotogramas.
func _cross(clock: TimeOfDay, light: Node3D, controllers: Array, full: float, before: float, after: float, on: bool) -> void:
	clock.current_time = before
	await create_timer(2.0).timeout
	clock.current_time = after
	var worst := 0.0
	var start := Time.get_ticks_usec()
	while Time.get_ticks_usec() - start < 1600000:
		await process_frame
		worst = maxf(worst, absf((_level(light) if bool(light.get(&"IsLit")) else 0.0) / full - 1.0))
	print("  %.2f → %.2f: cambio máximo de la luz del Pokémon %.4f" % [before, after, worst])
	_check(bool(controllers[0].call(&"is_layer_enabled", "night_lights")) == on, "las luces del mapa cambian a las %.2f" % after)
	_check(worst < 0.001, "la del Pokémon no cambia a las %.2f" % after)


## Recorte de la pantalla centrado en el Pokémon.
func _photo(follower: Node3D) -> Image:
	await RenderingServer.frame_post_draw
	var image := root.get_texture().get_image()
	image.convert(Image.FORMAT_RGB8)
	var center := Vector2i(root.get_camera_3d().unproject_position(follower.global_position)) * image.get_size() / Vector2i(root.get_visible_rect().size)
	var corner := (center - CROP / 2).clamp(Vector2i.ZERO, image.get_size() - CROP)
	return image.get_region(Rect2i(corner, CROP))
