extends SceneTree
## Luz de los Pokémon (visual.light) en el mapa real, con ventana, para calibrar Strengths de PokemonLight3D.cs:
##   GODOT --path . -s res://Tools/Pokemon/test_light_map.gd [-- --uid <uid>] [--at 58,88] [--tag prado] [--energies 1.7,2.6,3.6,4.8,6.2]
## Guarda en Tools/Pokemon/_shots/light_map/: fuerzas.png (sin luz y las 5 fuerzas, a las 22), parpadeo.png (8 fotos
## seguidas), dia.png (12:00), y comprueba que cruza las 18:00 y las 07:00 en el mismo fotograma y con el mismo fundido
## que las luces del mapa. No guarda la partida.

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
	clock.current_time = 22.0
	var at := _arg(args, "--at", "58,88").split_floats(",")
	var p := player.global_position
	p.x += roundf(at[0] - p.x)
	p.z += roundf(at[1] - p.z)
	player.global_position = player.call(&"GroundPosition", p, true)
	player.call(&"ResetVisualInterpolation")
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
	light.set(&"_uniform", true)	# para comparar el fundido sin parpadeo
	await _frames(2)
	own = float(light.get(&"CurrentEnergy"))	# encendida del todo
	await _cross(clock, light, controllers, own, 6.99, 7.0, false)
	await _cross(clock, light, controllers, own, 17.99, 18.0, true)
	clock.current_time = 12.0
	await create_timer(2.0).timeout
	_check(not bool(light.get(&"IsLit")), "de día no alumbra")
	(await _photo(follower)).save_png(OUT + "/dia.png")
	print("Luz en el mapa: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)


func _frames(n: int) -> void:
	for i in n:
		await process_frame


## Pasa de una hora a otra y compara, fotograma a fotograma, el fundido del Pokémon con el del mapa.
func _cross(clock: TimeOfDay, light: Node3D, controllers: Array, full: float, before: float, after: float, on: bool) -> void:
	clock.current_time = before
	await create_timer(2.0).timeout
	_check(bool(light.get(&"IsLit")) != on, "a las %.2f todavía %s" % [before, "apagada" if on else "encendida"])
	clock.current_time = after
	var start := Time.get_ticks_usec()
	var map_flip := -1
	var own_flip := -1
	var worst := 0.0
	var frame := 0
	while Time.get_ticks_usec() - start < 1600000:
		await process_frame
		var map_on := bool(controllers[0].call(&"is_layer_enabled", "night_lights"))
		var blend := float(controllers[0].get(&"_window_light_blend"))
		var mine := float(light.get(&"CurrentEnergy")) / full if bool(light.get(&"IsLit")) else 0.0
		if map_flip < 0 and map_on == on:
			map_flip = frame
		if own_flip < 0 and absf(mine - (0.0 if on else 1.0)) > 0.0001:
			own_flip = frame
		worst = maxf(worst, absf(mine - blend))
		frame += 1
	print("  %.2f → %.2f: mapa en el fotograma %d, Pokémon en el %d; diferencia máxima del fundido %.3f" % [before, after, map_flip, own_flip, worst])
	_check(map_flip >= 0 and absi(own_flip - map_flip) <= 2, "cambia a la vez que el mapa a las %.2f" % after)
	_check(worst < 0.12, "mismo fundido que el mapa (%.3f)" % worst)
	_check(bool(light.get(&"IsLit")) == on, "queda %s" % ("encendida" if on else "apagada"))


## Recorte de la pantalla centrado en el Pokémon.
func _photo(follower: Node3D) -> Image:
	await RenderingServer.frame_post_draw
	var image := root.get_texture().get_image()
	image.convert(Image.FORMAT_RGB8)
	var center := Vector2i(root.get_camera_3d().unproject_position(follower.global_position)) * image.get_size() / Vector2i(root.get_visible_rect().size)
	var corner := (center - CROP / 2).clamp(Vector2i.ZERO, image.get_size() - CROP)
	return image.get_region(Rect2i(corner, CROP))
