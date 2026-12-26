extends SceneTree
## Alcance e intensidad de la luz de los Pokémon (visual.light) alrededor del jugador, en el mapa real, con ventana:
##   GODOT --path . -s res://Tools/Pokemon/test_light_area.gd [-- --uid <uid>] [--at 58,88] [--face left] [--tag prado] [--energy 6.2] [--try 0.5:1.8:1.2,0.8:2:1.6]
## A las 22, con el jugador parado: mide cuánto aclara el suelo a cada metro (0 = jugador, negativo = hacia el Pokémon) la luz
## de antes del 26-12-2026 (en la llama, sin llegar al jugador) y la de ahora, y la de ahora con 2, 3,5, 7 y 12 m. Guarda en
## Tools/Pokemon/_shots/light_area/: antes_ahora.png (sin luz, antes, ahora), areas.png (2, 3,5, 7 y 12 m) y caminando.png.
## Comprueba que lo más claro está junto al Pokémon y que la luz solo baja al alejarse (un solo charco de luz).
## La luz de cada metro se divide por lo que ese suelo refleja con una luz pareja: así el color del suelo no cuenta. «pelo» es
## cuánto se aclara la cabeza del jugador; con --face up tiene al Pokémon detrás y es el peor caso.
## --try atenuación:energía:altura,… compara ajustes de la luz (intentos.png) y termina.
## --energy cambia la fuerza solo en areas.png (6.2 = high). No guarda la partida.

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
const FROM := -4
const TO := 8
const OLD_ENERGIES := {"low": 1.3, "mid-low": 2.0, "medium": 2.8, "mid-high": 3.7, "high": 4.8}
var OUT := "res://Tools/Pokemon/_shots/light_area"
var _player: Node3D
var _follower: Node3D
var _light: Node3D
var _albedo := PackedFloat32Array()
var _dark_photo: Image


func _initialize() -> void:
	_run.call_deferred(OS.get_cmdline_user_args())
	create_timer(75.0).timeout.connect(func():
		print("Área de la luz: tiempo agotado")
		quit(2))


func _arg(args: PackedStringArray, key: String, fallback: String) -> String:
	return args[args.find(key) + 1] if key in args else fallback


func _run(args: PackedStringArray) -> void:
	OUT = OUT.path_join(_arg(args, "--tag", ""))
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(OUT))
	var partida := root.get_node(^"Partida")
	partida.call(&"SetFollower", _arg(args, "--uid", str(partida.call(&"GetFollower"))))
	change_scene_to_file(MAP)
	while _player == null:
		await process_frame
		_player = get_first_node_in_group(&"grid_movement_actor_3d") as Node3D
	_follower = _player.get_node(^"PokemonFollower") as Node3D
	var clock := current_scene.get_node(^"Sky/TimeOfDay") as TimeOfDay
	clock.system_sync = false
	clock.game_time_enabled = false
	clock.current_time = 22.0
	var at := _arg(args, "--at", "58,88").split_floats(",")
	var p := _player.global_position
	p.x += roundf(at[0] - p.x)
	p.z += roundf(at[1] - p.z)
	_player.global_position = _player.call(&"GroundPosition", p, true)
	_player.call(&"ResetVisualInterpolation")
	_player.call(&"SetFacing", StringName(_arg(args, "--face", "left")))
	await create_timer(4.0).timeout
	for i in 900:
		if bool(_follower.get(&"IsActive")) and not bool(_follower.get(&"IsSummoning")):
			break
		await process_frame
	await create_timer(1.0).timeout
	var view := _follower.get(&"View") as Node3D
	for n in view.get_children():
		if n.name.begins_with("Light"):
			_light = n
	if _light == null or not bool(_light.get(&"IsLit")):
		print("Área de la luz: no alumbra")
		quit(1)
		return
	for n in root.find_children("*irefl*", "", true, false):	# las luciérnagas falsean la medida
		if n is Node3D:
			n.visible = false
	var omni := _light.get_node(^"Omni") as OmniLight3D
	var area := float(_light.get(&"_area"))
	_light.set(&"_uniform", true)
	await _frames(3)
	print("jugador ", _player.global_position, "  Pokémon ", _follower.global_position, "  foco ", omni.global_position)
	print("metros:      ", range(FROM, TO + 1))

	# Sin luz: el nodo se para para poder apagarlo a mano.
	_light.process_mode = Node.PROCESS_MODE_DISABLED
	omni.visible = false
	var photos: Array[Image] = [await _photo()]
	var dark := _measure(photos[0])
	_dark_photo = photos[0]
	var even := omni.duplicate() as OmniLight3D	# luz pareja desde muy arriba: lo que refleja cada suelo
	even.distance_fade_enabled = false
	even.omni_attenuation = 0.0
	even.omni_range = 500.0
	even.light_energy = 1.0
	_light.add_child(even)
	even.global_position = _player.global_position + Vector3.UP * 60.0
	even.visible = true
	var lit_evenly := _measure(await _photo())
	even.free()
	for i in dark.size():
		_albedo.append(lit_evenly[i] - dark[i])

	if "--try" in args:
		photos.clear()
		omni.visible = true
		var ground := _follower.global_position.y
		var reach := sqrt(omni.omni_range * omni.omni_range - pow(omni.global_position.y - ground, 2.0))
		for option in _arg(args, "--try", "").split(","):
			var values := option.split_floats(":")
			omni.omni_attenuation = values[0]
			omni.light_energy = values[1]
			omni.global_position.y = ground + values[2]
			omni.omni_range = Vector2(reach, values[2]).length()
			photos.append(await _photo())
			_print_gain(option, photos[-1], dark)
		_sheet(photos, 2).save_png(OUT + "/intentos.png")
		quit(0)
		return

	# Como era antes: una luz en la llama.
	var strength := str((JSON.parse_string(FileAccess.get_file_as_string(
		"res://Resources/Pokemon/species/%s.json" % view.get(&"SpeciesId"))) as Dictionary)["visual"]["light"]["strength"])
	var old := omni.duplicate() as OmniLight3D
	old.omni_range = area
	old.light_energy = OLD_ENERGIES[strength]
	_light.add_child(old)
	old.global_position = (view.get_node(^"Fire0") as Node3D).global_position if view.has_node(^"Fire0") else view.global_position + Vector3.UP * 0.5
	old.visible = true
	photos.append(await _photo())
	old.free()
	_light.process_mode = Node.PROCESS_MODE_ALWAYS
	photos.append(await _photo())
	_print_gain("antes", photos[1], dark)
	_print_gain("ahora", photos[2], dark)
	_sheet(photos, 3).save_png(OUT + "/antes_ahora.png")

	var energy := float(_light.get(&"_energy"))
	_light.set(&"_energy", float(_arg(args, "--energy", str(energy))))
	photos.clear()
	for meters in [2.0, 3.5, 7.0, 12.0]:
		_light.set(&"_area", meters)
		photos.append(await _photo())
		_print_gain("%4.1f m" % meters, photos[-1], dark)
	_sheet(photos, 2).save_png(OUT + "/areas.png")
	_light.set(&"_energy", energy)
	_light.set(&"_area", area)
	await _frames(3)	# que la luz vuelva a su altura antes de medir los saltos

	# Caminando con una vuelta: la luz va con ellos sin saltos.
	_light.set(&"_uniform", false)
	photos.clear()
	var worst := 0.0
	for action in [&"move_" + _arg(args, "--face", "left"), &"move_up"]:
		Input.action_press(action)
		var end := Time.get_ticks_msec() + 1500
		var shot := Time.get_ticks_msec() + 700
		var last := omni.global_position
		var last_time := Time.get_ticks_usec()
		while Time.get_ticks_msec() < end:
			await process_frame
			var seconds := (Time.get_ticks_usec() - last_time) / 1000000.0
			worst = maxf(worst, omni.global_position.distance_to(last) - 6.0 * maxf(seconds, 1.0 / 60.0))
			last = omni.global_position
			last_time = Time.get_ticks_usec()
			if shot > 0 and Time.get_ticks_msec() > shot:
				shot = 0
				photos.append(await _photo())
		photos.append(await _photo())
		Input.action_release(action)
	print("caminando: salto máximo del centro por encima de 6 m/s: %.3f m" % maxf(worst, 0.0))
	_sheet(photos, 2).save_png(OUT + "/caminando.png")
	quit(0)


func _frames(n: int) -> void:
	for i in n:
		await process_frame


func _photo() -> Image:
	await _frames(4)
	await RenderingServer.frame_post_draw
	var image := root.get_texture().get_image()
	image.convert(Image.FORMAT_RGB8)
	return image


## Luminancia lineal media del suelo a cada metro, en dos franjas a los lados del camino para no medir al jugador ni al Pokémon.
func _measure(image: Image) -> PackedFloat32Array:
	var facing := _player.call(&"GetFacingVector") as Vector3
	var side := facing.cross(Vector3.UP).normalized()
	var camera := root.get_camera_3d()
	var scale := Vector2(image.get_size()) / Vector2(root.get_visible_rect().size)
	var result := PackedFloat32Array()
	for m in range(FROM, TO + 1):
		var sum := 0.0
		var count := 0
		for lateral in [-1.1, 1.1]:
			var at := _player.call(&"GroundPosition", _player.global_position + facing * m + side * lateral, true) as Vector3
			if not at.is_finite():
				continue
			var center := Vector2i(camera.unproject_position(at) * scale)
			for y in range(center.y - 12, center.y + 13, 2):
				for x in range(center.x - 12, center.x + 13, 2):
					if x >= 0 and y >= 0 and x < image.get_width() and y < image.get_height():
						sum += image.get_pixel(x, y).srgb_to_linear().get_luminance()
						count += 1
		result.append(sum / count if count > 0 else NAN)
	return result


## Cuánto se aclara la cabeza del jugador (luminancia lineal × 1000) y su luminancia final.
func _hair(image: Image) -> Vector2:
	var scale := Vector2(image.get_size()) / Vector2(root.get_visible_rect().size)
	var center := Vector2i(root.get_camera_3d().unproject_position(_player.global_position + Vector3.UP * 1.1) * scale)
	var sum := Vector2.ZERO
	for y in range(center.y - 14, center.y + 15, 2):
		for x in range(center.x - 14, center.x + 15, 2):
			var lit := image.get_pixel(x, y).srgb_to_linear().get_luminance()
			sum += Vector2(lit - _dark_photo.get_pixel(x, y).srgb_to_linear().get_luminance(), lit)
	return sum * 1000.0 / 225.0


func _print_gain(label: String, image: Image, dark: PackedFloat32Array) -> void:
	var lit := _measure(image)
	var line := ""
	var light := PackedFloat32Array()
	for i in lit.size():
		light.append((lit[i] - dark[i]) / _albedo[i] * 100.0 if _albedo[i] > 0.001 else NAN)
		line += "%7.1f" % light[i]
	var hair := _hair(image)
	print("  %-8s %s   pelo +%.0f (queda en %.0f)" % [label, line, hair.x, hair.y])
	if label == "antes":
		return
	# Desde el Pokémon hacia delante, la luz solo puede bajar (margen del 10 % del máximo por el dibujo del suelo).
	var start := roundi(-Vector2(_player.global_position.x - _follower.global_position.x, _player.global_position.z - _follower.global_position.z).length()) - FROM
	for i in range(start + 1, light.size()):
		if light[i] - light[i - 1] > 0.1 * light[start]:
			print("    FALLA: vuelve a subir a %d m del jugador (¿segundo charco de luz?)" % (i + FROM))


func _sheet(photos: Array[Image], columns: int) -> Image:
	var size := photos[0].get_size()
	var rows := ceili(float(photos.size()) / columns)
	var sheet := Image.create(size.x * columns, size.y * rows, false, Image.FORMAT_RGB8)
	for i in photos.size():
		sheet.blit_rect(photos[i], Rect2i(Vector2i.ZERO, size), Vector2i(i % columns * size.x, i / columns * size.y))
	return sheet
