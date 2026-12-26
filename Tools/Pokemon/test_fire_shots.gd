extends SceneTree
## Fotos de la llama de un Pokémon (shader pokemon_fire.gdshader, humo y pavesas de PokemonFlame3D), con ventana: 4 momentos
## de día y 4 de noche.
##   GODOT --path . -s res://Tools/Pokemon/test_fire_shots.gd -- <carpeta_salida> [pm0004]
## Con una mega (pm0006_51) y con varias mallas de fuego hace una lámina por malla (pm0006_51_fire_a_dia.png…).
## Cada foto: el Pokémon entero de lado y un primer plano de la llama. Sirve para comparar con Blender y ajustar el material.

const ROOT := "res://Resources/Pokemon/3D"


func _initialize() -> void:
	_run.call_deferred()


func _run() -> void:
	var args := OS.get_cmdline_user_args()
	var out_dir: String = args[0] if args.size() > 0 else OS.get_user_data_dir()
	var id: String = args[1] if args.size() > 1 else "pm0004"
	DirAccess.make_dir_recursive_absolute(out_dir)
	root.size = Vector2i(560, 560)

	var environment := WorldEnvironment.new()
	environment.environment = Environment.new()
	environment.environment.background_mode = Environment.BG_COLOR
	environment.environment.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	environment.environment.tonemap_mode = Environment.TONE_MAPPER_FILMIC
	root.add_child(environment)
	var sun := DirectionalLight3D.new()
	sun.rotation_degrees = Vector3(-40, 125, 0)
	root.add_child(sun)
	var camera := Camera3D.new()
	camera.fov = 30
	root.add_child(camera)

	var view := (load("res://Source/Pokemon/PokemonView3D.cs") as Script).new() as Node3D
	view.set(&"LoadInBackground", false)
	view.set(&"AutoBlink", false)
	root.add_child(view)
	view.call(&"ShowSpecies", id.get_slice("_", 0), int(id.get_slice("_", 1)) if "_" in id else 0)
	await create_timer(2.5).timeout	# que haya humo

	var flames: Array[MeshInstance3D] = []
	for mi: MeshInstance3D in view.find_children("*", "MeshInstance3D", true, false):
		var mat := mi.get_active_material(0) as ShaderMaterial
		if mat != null and mat.shader.resource_path.ends_with("pokemon_fire.gdshader"):
			flames.append(mi)
	if flames.is_empty():
		printerr("NO HAY LLAMA en ", id)
		quit(1)
		return
	for flame in flames:
		await _shoot(flame, flames.size() > 1, id, out_dir, environment, sun, camera)
	view.queue_free()
	await process_frame
	quit()


func _shoot(flame: MeshInstance3D, several: bool, id: String, out_dir: String, environment: WorldEnvironment, sun: DirectionalLight3D, camera: Camera3D) -> void:
	var flame_box := _bones_box(flame)
	print("llama ", flame.name, " ", flame_box)
	var tag := "llama" if not several else flame.name.trim_suffix("_mesh").get_slice("_00_", 1)
	var near := maxf(1.0, flame_box.size.length() * 1.9)
	for night in [false, true]:
		environment.environment.background_color = Color(0.05, 0.07, 0.12) if night else Color(0.45, 0.62, 0.42)
		environment.environment.ambient_light_color = Color(0.3, 0.38, 0.6) if night else Color(0.75, 0.78, 0.85)
		environment.environment.ambient_light_energy = 0.35 if night else 0.6
		sun.light_energy = 0.1 if night else 1.3
		var sheet := Image.create(560 * 4, 560 * 2, false, Image.FORMAT_RGB8)
		for n in 4:
			for close in 2:
				flame_box = _bones_box(flame)	# la cola se mueve
				var target := flame_box.get_center() + Vector3.UP * (0.12 if close == 1 else 0.05)
				camera.position = target + Vector3(1.0, 0.25, -0.35).normalized() * (near if close == 1 else near * 1.9)
				camera.look_at(target)
				camera.near = 0.02
				await create_timer(0.12).timeout
				await RenderingServer.frame_post_draw
				var image := root.get_texture().get_image()
				image.convert(Image.FORMAT_RGB8)
				sheet.blit_rect(image, Rect2i(0, 0, 560, 560), Vector2i(560 * n, 560 * close))
		sheet.save_png(out_dir.path_join("%s_%s_%s.png" % [id, tag, "noche" if night else "dia"]))


## Caja de los vértices con la pose actual (la AABB de la malla está en la pose de enlace).
func _bones_box(mi: MeshInstance3D) -> AABB:
	var sk := mi.get_node(mi.skeleton) as Skeleton3D
	var arrays := mi.mesh.surface_get_arrays(0)
	var v: PackedVector3Array = arrays[Mesh.ARRAY_VERTEX]
	var b: PackedInt32Array = arrays[Mesh.ARRAY_BONES]
	var w: PackedFloat32Array = arrays[Mesh.ARRAY_WEIGHTS]
	var k := b.size() / v.size()
	var box := AABB()
	for i in v.size():
		var p := Vector3.ZERO
		for j in k:
			var weight := w[i * k + j]
			if weight <= 0.0: continue
			var bind := b[i * k + j]
			var bone := mi.skin.get_bind_bone(bind)
			if bone < 0: bone = sk.find_bone(mi.skin.get_bind_name(bind))
			p += (sk.get_bone_global_pose(bone) * mi.skin.get_bind_pose(bind) * v[i]) * weight
		p = sk.global_transform * p
		box = AABB(p, Vector3.ZERO) if i == 0 else box.expand(p)
	return box
