extends SceneTree
## Color de los Pokémon 3D frente a su PNG de HOME (con ventana). Guía: Docs/pokemon_3d.md, «Color fiel al PNG».
##   GODOT --path . -s res://Tools/Pokemon/test_pokemon_color.gd -- --out <carpeta> [opciones]
##     --mode neutral   todas las especies en un visor de luz neutra (por defecto)
##     --mode map       en el mapa real: mediodia, sombra, tarde (18:30), farol y noche (22:00)
##     --mode cost      ms de GPU por fotograma, antes y ahora, con el modelo llenando la pantalla
##     --only pm0006,pm0445   --lights mediodia,noche   --new <a.gdshader,b.gdshader> (probar shaders sin tocar el del proyecto)
## Por cada Pokémon, normal y shiny, guarda en el mismo instante: _alb (textura sin luz), _msk (silueta), _old (shader de antes,
## _reference/pokemon_layered_before_color.txt) y _new. Después: python Tools/Pokemon/measure_pokemon_color.py <carpeta>
## No escribe la partida ni usa el seguidor.

const VIEW_SCRIPT := "res://Source/Pokemon/PokemonView3D.cs"
const ROOT := "res://Resources/Pokemon/3D"
const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
const SHADER := "res://Shaders/Pokemon/pokemon_layered.gdshader"
const BEFORE := "res://Tools/Pokemon/_reference/pokemon_layered_before_color.txt"
const MAP_IDS := ["pm0006", "pm0445", "pm0003", "pm0407", "pm0468", "pm0376", "pm0350", "pm0349"]
const LIGHTS := ["mediodia", "sombra", "tarde", "farol", "noche"]
const SIZE := 512
const VIEW_DIR := Vector3(-1.0, 0.8, 0.25)	# como la cámara del pueblo

var _out := ""
var _shaders := {}
var _cam: Camera3D
var _env: Environment
var _swaps := []	# [malla, superficie, {tag: material}]


func _initialize() -> void:
	_run.call_deferred(OS.get_cmdline_user_args())
	create_timer(400.0).timeout.connect(func():
		print("Color: tiempo agotado")
		quit(2))


func _arg(args: PackedStringArray, key: String, fallback: String) -> String:
	return args[args.find(key) + 1] if key in args else fallback


func _shader(code: String) -> Shader:
	var s := Shader.new()
	s.code = code
	return s


func _run(args: PackedStringArray) -> void:
	_out = _arg(args, "--out", ProjectSettings.globalize_path("user://pokemon_color"))
	DirAccess.make_dir_recursive_absolute(_out)
	var before := FileAccess.get_file_as_string(BEFORE)
	_shaders = {
		"old": _shader(before),
		"alb": _shader(before.replace("render_mode blend_mix,", "render_mode unshaded, blend_mix,")),
		"msk": _shader("shader_type spatial;\nrender_mode unshaded;\nvoid fragment() { ALBEDO = vec3(1.0, 0.0, 1.0); }"),
	}
	var candidates := _arg(args, "--new", SHADER).split(",")
	for i in candidates.size():
		_shaders["new" if i == 0 else "new%d" % (i + 1)] = _shader(FileAccess.get_file_as_string(candidates[i]))
	var only := _arg(args, "--only", "")
	var mode := _arg(args, "--mode", "neutral")
	root.size = Vector2i(SIZE, SIZE)
	_cam = Camera3D.new()
	_cam.fov = 30
	if mode == "map":
		await _map(only.split(",") if only else PackedStringArray(MAP_IDS), _arg(args, "--lights", ",".join(LIGHTS)).split(","))
	else:
		_neutral_world()
		var ids: Array = Array(only.split(",")) if only else _ids()
		for id in ids:
			for shiny in [false, true]:
				var view := await _spawn(id, shiny, root, Vector3.ZERO)
				if view == null:
					continue
				_frame_model(view, Vector3(0.45, 0.22, 1.0))
				if mode == "cost":
					await _cost(id + ("_s" if shiny else ""))
				else:
					await _photos("neutral", id, shiny)
				view.free()
	print("Color: terminado")
	quit(0)


## pmXXXX y sus megas (pm0003_51).
func _ids() -> Array:
	var ids := []
	for dir in DirAccess.get_directories_at(ROOT):
		if FileAccess.file_exists("res://Resources/Pokemon/species/%s.json" % dir):
			ids.append(dir)
		for sub in DirAccess.get_directories_at(ROOT.path_join(dir)):
			if FileAccess.file_exists("%s/%s/%s/%s.glb" % [ROOT, dir, sub, sub]):
				ids.append(sub)
	return ids


func _neutral_world() -> void:
	_env = Environment.new()
	_env.background_mode = Environment.BG_COLOR
	_env.background_color = Color(0.32, 0.36, 0.42)
	_env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	_env.ambient_light_color = Color(0.75, 0.78, 0.85)
	_env.ambient_light_energy = 0.6
	_env.tonemap_mode = Environment.TONE_MAPPER_FILMIC
	var world := WorldEnvironment.new()
	world.environment = _env
	root.add_child(world)
	var sun := DirectionalLight3D.new()
	sun.rotation_degrees = Vector3(-40, 35, 0)
	sun.light_energy = 1.3
	root.add_child(sun)
	root.add_child(_cam)


func _spawn(id: String, shiny: bool, parent: Node, at: Vector3) -> Node3D:
	var view := Node3D.new()
	view.set_script(load(VIEW_SCRIPT))
	view = instance_from_id(view.get_instance_id()) as Node3D
	view.set(&"LoadInBackground", false)
	view.set(&"AutoBlink", false)
	view.set(&"Shiny", shiny)
	parent.add_child(view)
	view.global_position = at
	view.call(&"ShowSpecies", id.get_slice("_", 0), int(id.get_slice("_", 1)) if "_" in id else 0)
	for i in 120:
		await process_frame
		if view.get(&"Model") != null:
			break
	if view.get(&"Model") == null:
		print("  sin modelo: ", id)
		view.free()
		return null
	for i in 12:	# por fotogramas: si se atasca cargando una zona, la pose aún no estaría puesta
		await process_frame
	view.set(&"AnimationSpeed", 0.0)
	_swaps.clear()
	for mesh: MeshInstance3D in view.find_children("*", "MeshInstance3D", true, false):
		if mesh.mesh == null:
			continue
		for s in mesh.mesh.get_surface_count():
			var mat := mesh.get_active_material(s) as ShaderMaterial
			if mat == null or mat.shader == null or mat.shader.resource_path != SHADER:
				continue
			var set_ := {}
			for tag in _shaders:
				var copy := mat.duplicate() as ShaderMaterial
				copy.shader = _shaders[tag]
				set_[tag] = copy
			_swaps.append([mesh, s, set_])
	return view


func _use(tag: String) -> void:
	for swap in _swaps:
		(swap[0] as MeshInstance3D).set_surface_override_material(swap[1], swap[2][tag])


func _frame_model(view: Node3D, dir: Vector3) -> void:
	var box := AABB()
	var first := true
	for sk: Skeleton3D in view.find_children("*", "Skeleton3D", true, false):
		if not sk.is_visible_in_tree():
			continue
		for b in sk.get_bone_count():
			var p := sk.global_transform * sk.get_bone_global_pose(b).origin
			if p.distance_to(view.global_position) > (3.5 if current_scene != null else 60.0):
				continue	# un hueso suelto en el primer fotograma tras cargar
			box = AABB(p, Vector3.ZERO) if first else box.expand(p)
			first = false
	_cam.fov = 30
	box = box.grow(box.size.length() * 0.06)
	var dist := box.size.length() * 0.5 / tan(deg_to_rad(_cam.fov * 0.5)) * 0.95
	_cam.global_position = box.get_center() + dir.normalized() * dist
	_cam.look_at(box.get_center())
	_cam.near = dist * 0.05
	_cam.far = maxf(dist * 4.0, 200.0)


func _photos(light: String, id: String, shiny: bool) -> void:
	for layer in root.find_children("*", "CanvasLayer", true, false):
		layer.visible = false	# interfaz y contador de FPS
	await _fit()
	await _fit()
	for tag in _shaders:
		_use(tag)
		var tonemap := _env.tonemap_mode
		if tag in ["alb", "msk"]:
			_env.tonemap_mode = Environment.TONE_MAPPER_LINEAR
		for i in 3:
			await process_frame
		await RenderingServer.frame_post_draw
		root.get_texture().get_image().save_png("%s/%s__%s%s_%s.png" % [_out, light, id, "_shiny" if shiny else "", tag])
		_env.tonemap_mode = tonemap
	_use("new")


## Apunta y acerca la cámara hasta que la silueta llena la foto (las cajas de los huesos son mucho mayores que el cuerpo).
func _fit() -> void:
	_use("msk")
	var tonemap := _env.tonemap_mode
	_env.tonemap_mode = Environment.TONE_MAPPER_LINEAR
	for i in 3:
		await process_frame
	await RenderingServer.frame_post_draw
	_env.tonemap_mode = tonemap
	var image := root.get_texture().get_image()
	var box := Rect2i()
	for y in range(0, SIZE, 3):
		for x in range(0, SIZE, 3):
			var c := image.get_pixel(x, y)
			if c.r > 0.85 and c.g < 0.2 and c.b > 0.85:
				box = Rect2i(x, y, 1, 1) if box.size == Vector2i.ZERO else box.merge(Rect2i(x, y, 1, 1))
	if box.size == Vector2i.ZERO:
		return
	var center := Vector2(box.position) + Vector2(box.size) * 0.5
	var half := maxf(box.size.x, box.size.y) * 0.56 / (SIZE * 0.5)
	center *= root.get_visible_rect().size / Vector2(image.get_size())	# la ventana va estirada (canvas_items)
	_cam.look_at(_cam.global_position + _cam.project_ray_normal(center))
	_cam.fov = clampf(rad_to_deg(2.0 * atan(tan(deg_to_rad(_cam.fov * 0.5)) * half)), 2.0, 60.0)


func _cost(name: String) -> void:
	var rid := root.get_viewport_rid()
	root.size = Vector2i(1280, 720)
	DisplayServer.window_set_vsync_mode(DisplayServer.VSYNC_DISABLED)
	RenderingServer.viewport_set_measure_render_time(rid, true)
	_cam.global_position = _cam.global_position.lerp(Vector3(0, _cam.global_position.y, 0), 0.45)
	var line := name
	for tag in ["old", "new", "old", "new"]:
		_use(tag)
		for i in 30:
			await process_frame
		var times := []
		for i in 120:
			await process_frame
			times.append(RenderingServer.viewport_get_measured_render_time_gpu(rid))
		times.sort()
		line += "  %s %.3f ms" % [tag, times[60]]
	print("COSTE ", line)


func _map(ids: PackedStringArray, lights: PackedStringArray) -> void:
	change_scene_to_file(MAP)
	var player: Node3D = null
	while player == null:
		await process_frame
		player = get_first_node_in_group(&"grid_movement_actor_3d") as Node3D
	var scene := current_scene
	scene.add_child(_cam)
	_env = (scene.get_node(^"Sky") as WorldEnvironment).environment
	var clock := scene.get_node(^"Sky/TimeOfDay") as TimeOfDay
	clock.system_sync = false
	clock.game_time_enabled = false
	var follower := player.get_node(^"PokemonFollower") as Node3D
	follower.process_mode = Node.PROCESS_MODE_DISABLED
	follower.visible = false
	for path in [^"World/Systems/Fireflies", ^"World/Systems/WindLines"]:
		if scene.has_node(path):
			scene.get_node(path).process_mode = Node.PROCESS_MODE_DISABLED
			scene.get_node(path).set(&"visible", false)
	player.call(&"SetSpriteVisible", false)
	var open := _place(player, Vector2(58, 88))
	await create_timer(3.0).timeout
	_place(player, Vector2(58, 88))
	for light in lights:
		clock.current_time = {"mediodia": 12.0, "sombra": 12.0, "tarde": 18.5, "farol": 22.0, "noche": 22.0}[light]
		await create_timer(3.2).timeout
		var at := open
		if light == "sombra":
			at = _find_shade(player, scene.get_node(^"Sky/SunLight") as DirectionalLight3D, open)
		elif light == "farol":
			at = _find_lamp(player, scene, open)
		at = _place(player, Vector2(at.x, at.z))
		await create_timer(1.0).timeout
		var sun := scene.get_node(^"Sky/SunLight") as DirectionalLight3D
		var moon := scene.get_node(^"Sky/MoonLight") as DirectionalLight3D
		print("LUZ %s en %s  sol %.2f %s esp %.1f  luna %.3f %s  ambiente %.2f %s cielo %.2f" % [light, at, sun.light_energy, sun.light_color, sun.light_specular,
			moon.light_energy, moon.light_color, _env.ambient_light_energy, _env.ambient_light_color, _env.ambient_light_sky_contribution])
		_cam.make_current()
		for id in ids:
			for shiny in [false, true]:
				var view := await _spawn(id, shiny, scene, at)
				if view == null:
					continue
				view.rotation_degrees.y = -65.0
				await process_frame
				_frame_model(view, VIEW_DIR)
				await _photos(light, id, shiny)
				view.free()


func _place(player: Node3D, xz: Vector2) -> Vector3:
	var p := player.global_position
	p.x += roundf(xz.x - p.x)
	p.z += roundf(xz.y - p.z)
	player.global_position = player.call(&"GroundPosition", p, true)
	player.call(&"ResetVisualInterpolation")
	return player.global_position


## Casilla libre más cercana cuyo rayo hacia el sol choca con un edificio.
func _find_shade(player: Node3D, sun: DirectionalLight3D, from: Vector3) -> Vector3:
	var space := player.get_world_3d().direct_space_state
	var to_sun := sun.global_basis.z
	var best := Vector3.INF
	for x in range(-18, 19):
		for z in range(-18, 19):
			var p: Vector3 = player.call(&"GroundPosition", from + Vector3(x, 0, z), true)
			if from.distance_to(p) >= from.distance_to(best) or absf(p.y - from.y) > 0.6:
				continue
			var shape := PhysicsShapeQueryParameters3D.new()
			shape.shape = BoxShape3D.new()
			shape.shape.size = Vector3(1.6, 1.2, 1.6)
			shape.transform.origin = p + Vector3(0, 1.0, 0)
			if not space.intersect_shape(shape, 1).is_empty():
				continue
			var hidden := true
			for h in [0.2, 1.7]:
				for side in [-0.7, 0.7]:
					var a := p + Vector3(side, h, side)
					hidden = hidden and not space.intersect_ray(PhysicsRayQueryParameters3D.create(a, a + to_sun * 40.0)).is_empty()
			var eye := p + Vector3(0, 0.8, 0)
			if hidden and space.intersect_ray(PhysicsRayQueryParameters3D.create(eye, eye + VIEW_DIR.normalized() * 14.0)).is_empty():
				best = p
	print("  sombra: ", best)
	return best if best != Vector3.INF else from


## Al lado del farol encendido más cercano.
func _find_lamp(player: Node3D, scene: Node, from: Vector3) -> Vector3:
	var best: Light3D = null
	for lamp: Light3D in scene.find_children("*", "Light3D", true, false):
		if lamp is DirectionalLight3D or not lamp.is_visible_in_tree() or lamp.light_energy < 0.5 or "Roof" in str(lamp.get_path()) or "Firefl" in str(lamp.get_path()):
			continue
		var h := lamp.global_position.y - from.y
		if h < 1.5 or h > 6.0:
			continue
		if best == null or lamp.global_position.distance_to(from) < best.global_position.distance_to(from):
			best = lamp
	if best == null:
		return from
	print("  farol: ", best.get_path(), " ", best.global_position, " energía ", best.light_energy, " ", best.light_color)
	return player.call(&"GroundPosition", best.global_position + Vector3(-1.6, 0, 0.8), true)
