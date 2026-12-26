extends SceneTree
## Captura de comprobación de los Pokémon 3D (ventana, no headless):
##   Godot --path . -s res://Tools/Pokemon/capture_pokemon.gd -- <carpeta_salida> [pmXXXX]
## Con un id (o id:forma, p. ej. pm0487:1), solo ese Pokémon y varias vistas (pmXXXX_v0.png…): lados, arriba, detrás y acercamientos.
## Tercer argumento opcional "x,y,z;x,y,z": primeros planos de esos puntos (p. ej. los ojos), pmXXXX_p0.png…
## Con --shiny en cualquier sitio, la variante shiny (Pokemon3D.Shiny).
## Carga cada res://Resources/Pokemon/3D/pmXXXX/pmXXXX.tscn, lista sus materiales y guarda una captura por Pokémon.

const ROOT := "res://Resources/Pokemon/3D"

## Todas las carpetas pmXXXX que tienen su pmXXXX.tscn, y dentro de ellas las megas (pm0003/pm0003_51).
func _all_ids() -> Array:
	var ids := []
	for dir in DirAccess.get_directories_at(ROOT):
		for id in [dir] + Array(DirAccess.get_directories_at(ROOT.path_join(dir))):
			if FileAccess.file_exists("%s/%s.tscn" % [_folder(id), id]):
				ids.append(id)
	return ids


## Carpeta de un id: pm0003 → 3D/pm0003; pm0003_51 → 3D/pm0003/pm0003_51.
func _folder(id: String) -> String:
	var species := id.get_slice("_", 0)
	return "%s/%s" % [ROOT, id] if species == id else "%s/%s/%s" % [ROOT, species, id]

func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	var shiny := "--shiny" in args
	if shiny:
		args.remove_at(args.find("--shiny"))
	var out_dir: String = args[0] if args.size() > 0 else OS.get_user_data_dir()
	DirAccess.make_dir_recursive_absolute(out_dir)
	root.size = Vector2i(720, 720)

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

	var ids: Array = _all_ids()
	var views: Array = [[Vector3(0.35, 0.15, 1.0), 1.05]]
	if args.size() > 1:
		ids = [args[1]]
		views = [[Vector3(0, 0.2, 1), 1.0], [Vector3(0, 0.2, -1), 1.0], [Vector3(1, 0.2, 0), 1.0],
			[Vector3(-1, 0.2, 0), 1.0], [Vector3(0.01, 1, 0), 1.0], [Vector3(0.3, 0.3, 1), 0.45],
			[Vector3(-0.3, 0.3, 1), 0.45], [Vector3(0.3, 0.6, -1), 0.5]]
	for entry in ids:
		# "pm0487:1" = forma 1 (Pokemon3D.FormIndex); las capturas salen como pm0487_f1_v0.png…
		var id: String = str(entry).get_slice(":", 0)
		var tag: String = str(entry).replace(":", "_f")
		var path := "%s/%s.tscn" % [_folder(id), id]
		var packed: PackedScene = load(path)
		if packed == null:
			printerr("NO SE CARGA ", path)
			continue
		var poke: Node3D = packed.instantiate()
		if ":" in str(entry):
			poke.set(&"FormIndex", int(str(entry).get_slice(":", 1)))
		poke.set(&"Shiny", shiny)
		root.add_child(poke)
		await process_frame
		var aabb := _visible_aabb(poke)
		_print_materials(id, poke)
		var center := aabb.get_center()
		var radius := aabb.size.length() * 0.5
		for v in views.size():
			var dist: float = radius / tan(deg_to_rad(cam.fov * 0.5)) * views[v][1]
			cam.position = center + (views[v][0] as Vector3).normalized() * dist
			cam.look_at(center, Vector3.UP if absf((views[v][0] as Vector3).normalized().y) < 0.99 else Vector3.FORWARD)
			cam.near = dist * 0.01
			cam.far = dist * 4.0
			for i in 8:
				await process_frame
			await RenderingServer.frame_post_draw
			var img := root.get_texture().get_image()
			var name: String = tag if views.size() == 1 else "%s_v%d" % [tag, v]
			img.save_png(out_dir.path_join(name + ".png"))
		if args.size() > 2:
			var points: PackedStringArray = args[2].split(";")
			for p in points.size():
				var c := points[p].split_floats(",")
				var target := Vector3(c[0], c[1], c[2])
				var dir := (target - center).normalized()
				cam.position = target + dir * radius * 0.12
				cam.look_at(target)
				cam.near = radius * 0.001
				for i in 8:
					await process_frame
				await RenderingServer.frame_post_draw
				root.get_texture().get_image().save_png(out_dir.path_join("%s_p%d.png" % [tag, p]))
		print("CAPTURA ", id, " aabb=", aabb)
		poke.queue_free()
		await process_frame
	quit()

func _visible_aabb(node: Node) -> AABB:
	# Mallas con esqueleto: la AABB de la malla no sirve (pose de enlace); se usan los huesos visibles.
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

func _print_materials(id: String, node: Node) -> void:
	for mi in node.find_children("*", "MeshInstance3D", true, false):
		var mats := []
		for s in mi.mesh.get_surface_count():
			var m: Material = mi.get_active_material(s)
			mats.append("%s:%s" % [m.resource_name if m else "null", m.get_class() if m else ""])
		print("MAT ", id, " ", mi.name, " visible=", mi.is_visible_in_tree(), " ", mats)
