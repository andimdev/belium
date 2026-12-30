extends SceneTree
## Prueba de los shiny de todos los Pokémon 3D (paleta + texturas de make_shiny_textures.py) en PokemonView3D.
##   GODOT --headless --path . -s res://Tools/Pokemon/test_pokemon_shiny.gd
## Capturas normal | shiny por variante (con ventana, no headless):
##   GODOT --path . -s res://Tools/Pokemon/test_pokemon_shiny.gd -- --shots <carpeta> [pmXXXX,pmYYYY]

const VIEW_SCRIPT := "res://Source/Pokemon/PokemonView3D.cs"
const ROOT := "res://Resources/Pokemon/3D"
var _ok := 0
var _fail := 0
var _shots := ""
var _only: PackedStringArray = []


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	var i := args.find("--shots")
	if i >= 0 and i + 1 < args.size():
		_shots = args[i + 1]
		if i + 2 < args.size():
			_only = args[i + 2].split(",")
	_run.call_deferred()
	create_timer(600.0).timeout.connect(func():
		print("Shiny: tiempo agotado")
		quit(2))


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _ids() -> Array:
	var ids := []
	for dir in DirAccess.get_directories_at(ROOT):
		for id in [dir] + Array(DirAccess.get_directories_at(ROOT.path_join(dir))):	# megas: pm0003/pm0003_51
			if not _only.is_empty() and not _only.has(id):
				continue
			if FileAccess.file_exists("%s/%s.glb" % [_folder(id), id]):
				ids.append(id)
	return ids


## Carpeta de un id: pm0003 → 3D/pm0003; pm0003_51 → 3D/pm0003/pm0003_51.
func _folder(id: String) -> String:
	var species := id.get_slice("_", 0)
	return "%s/%s" % [ROOT, id] if species == id else "%s/%s/%s" % [ROOT, species, id]


## Colores de capa y albedo de un material (lo que cambia una paleta shiny).
func _look(m: ShaderMaterial) -> Array:
	var look := [m.get_shader_parameter(&"albedo_texture")]
	for n in range(1, 5):
		look.append(m.get_shader_parameter("layer%d_color" % n))
	return look


func _run() -> void:
	var cam: Camera3D
	if not _shots.is_empty():
		DirAccess.make_dir_recursive_absolute(_shots)
		root.size = Vector2i(560, 640)
		cam = _setup_scene()
	for id in _ids():
		await _test_species(id, cam)
	print("Shiny: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)


func _test_species(id: String, cam: Camera3D) -> void:
	var palette_path := "%s/palettes/%s_shiny.tres" % [_folder(id), id]
	_check(ResourceLoader.exists(palette_path), "%s: existe la paleta shiny" % id)
	if not ResourceLoader.exists(palette_path):
		return
	var palette: Resource = load(palette_path)
	var textures := 0
	for entry in palette.get(&"Materials"):
		var tex = entry.get(&"AlbedoOverride")
		if tex != null:
			textures += 1
	# Las megas llevan el shiny oficial solo en los colores de capa (materiales _rare del .blend), sin texturas.
	# Bidoof igual: su textura es blanca y todo el color sale de las capas (layer_colors_shiny en import_hints.json).
	var by_layers := "_" in id or "layer_colors_shiny" in FileAccess.get_file_as_string(_folder(id) + "/import_hints.json")
	_check(textures > 0 or by_layers, "%s: la paleta trae texturas shiny (%d)" % [id, textures])

	var view := (load(VIEW_SCRIPT) as Script).new() as Node3D
	view.set(&"LoadInBackground", false)
	view.set(&"AutoBlink", false)
	root.add_child(view)
	view.set(&"ModelPath", "%s/%s.glb" % [_folder(id), id])
	for f in 900:
		if view.get(&"Model") != null and not bool(view.get(&"IsLoading")):
			break
		await process_frame
	var model := view.get(&"Model") as Node3D
	_check(model != null, "%s: carga el modelo" % id)
	if model == null:
		view.queue_free()
		return
	_check(not bool(view.get(&"IsShinyApplied")), "%s: empieza con colores normales" % id)
	view.set(&"Shiny", true)
	_check(bool(view.get(&"IsShinyApplied")), "%s: aplica la paleta shiny" % id)
	var changed := 0
	for mi in model.find_children("*", "MeshInstance3D", true, false):
		for s in mi.get_surface_override_material_count():
			var o := mi.get_surface_override_material(s) as ShaderMaterial
			var m := mi.mesh.surface_get_material(s) as ShaderMaterial
			if o != null and m != null and _look(o) != _look(m):
				changed += 1
	_check(changed > 0, "%s: superficies con colores shiny (%d)" % [id, changed])
	print("  %s: %d texturas, %d superficies cambiadas" % [id, textures, changed])
	if cam != null:
		await _capture(id, view, cam)
	view.set(&"Shiny", false)
	var left := 0
	for mi in model.find_children("*", "MeshInstance3D", true, false):
		for s in mi.get_surface_override_material_count():
			if mi.get_surface_override_material(s) != null:
				left += 1
	_check(left == 0 and not bool(view.get(&"IsShinyApplied")), "%s: vuelve a los colores normales" % id)
	view.queue_free()
	await process_frame


func _capture(id: String, view: Node3D, cam: Camera3D) -> void:
	var model := view.get(&"Model") as Node3D
	var variants: int = maxi(1, model.find_children("*", "Skeleton3D", true, false).size())
	for v in variants:
		view.set(&"VariantIndex", v)
		var shots: Array[Image] = []
		for shiny in [false, true]:
			view.set(&"Shiny", shiny)
			for i in 6:
				await process_frame
			var box := _visible_aabb(model)
			var center := box.get_center()
			var radius := box.size.length() * 0.5
			var dist: float = radius / tan(deg_to_rad(cam.fov * 0.5)) * 1.05
			cam.position = center + Vector3(0.35, 0.15, 1.0).normalized() * dist
			cam.look_at(center)
			cam.near = dist * 0.01
			cam.far = dist * 4.0
			for i in 4:
				await process_frame
			await RenderingServer.frame_post_draw
			shots.append(root.get_texture().get_image())
		var w := shots[0].get_width()
		var h := shots[0].get_height()
		var out := Image.create(w * 2, h, false, shots[0].get_format())
		out.blit_rect(shots[0], Rect2i(0, 0, w, h), Vector2i.ZERO)
		out.blit_rect(shots[1], Rect2i(0, 0, w, h), Vector2i(w, 0))
		out.save_png(_shots.path_join("%s_v%d.png" % [id, v]))
	view.set(&"VariantIndex", 0)
	view.set(&"Shiny", true)


func _setup_scene() -> Camera3D:
	var env := WorldEnvironment.new()
	env.environment = Environment.new()
	env.environment.background_mode = Environment.BG_COLOR
	env.environment.background_color = Color(0.32, 0.36, 0.42)
	env.environment.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.environment.ambient_light_color = Color(0.75, 0.78, 0.85)
	env.environment.ambient_light_energy = 0.6
	env.environment.tonemap_mode = Environment.TONE_MAPPER_FILMIC
	root.add_child(env)
	var sun := DirectionalLight3D.new()
	sun.rotation_degrees = Vector3(-40, 35, 0)
	sun.light_energy = 1.3
	root.add_child(sun)
	var cam := Camera3D.new()
	cam.fov = 35
	root.add_child(cam)
	return cam


func _visible_aabb(node: Node) -> AABB:
	var box := AABB()
	var first := true
	for sk in node.find_children("*", "Skeleton3D", true, false):
		if not sk.is_visible_in_tree():
			continue
		for b in sk.get_bone_count():
			var p: Vector3 = sk.global_transform * sk.get_bone_global_pose(b).origin
			box = AABB(p, Vector3.ZERO) if first else box.expand(p)
			first = false
	if not first:
		return box.grow(box.size.length() * 0.08)
	for mi in node.find_children("*", "MeshInstance3D", true, false):
		if not mi.is_visible_in_tree():
			continue
		var b: AABB = mi.global_transform * mi.get_aabb()
		box = b if first else box.merge(b)
		first = false
	return box
