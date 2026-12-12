extends SceneTree
## Reflejo del Pokémon seguidor en el agua (Source/World/Water/WaterReflectionModel3D.cs), con ventana:
##   GODOT --path . -s res://Tools/Pokemon/test_follower_reflection_shots.gd
## Agua de prueba con el shader del estanque delante del jugador. Guarda res://Tools/Pokemon/_shots/reflejo_*.png
## (con y sin reflejo del Pokémon). No escribe la partida.

const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const WATER_SHADER := "res://Shaders/water_pond.gdshader"
const SHOTS := "res://Tools/Pokemon/_shots"
var _ok := 0
var _fail := 0


func _initialize() -> void:
	_run.call_deferred()
	create_timer(90.0).timeout.connect(func(): quit(2))


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _shot(file_name: String) -> void:
	if DisplayServer.get_name() == "headless":
		return
	await RenderingServer.frame_post_draw
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(SHOTS))
	root.get_texture().get_image().save_png("%s/%s.png" % [SHOTS, file_name])
	print("  captura ", file_name)


func _run() -> void:
	root.size = Vector2i(1280, 720)
	var world := Node3D.new()
	root.add_child(world)
	var env := Environment.new()
	env.background_mode = Environment.BG_COLOR
	env.background_color = Color(0.5, 0.65, 0.8)
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color(0.75, 0.8, 0.85)
	env.ambient_light_energy = 0.6
	env.tonemap_mode = Environment.TONE_MAPPER_FILMIC
	var we := WorldEnvironment.new()
	we.environment = env
	world.add_child(we)
	var sun := DirectionalLight3D.new()
	sun.rotation_degrees = Vector3(-50, -30, 0)
	sun.shadow_enabled = true
	world.add_child(sun)
	# Suelo (orilla) detrás y fondo del agua delante, algo más bajo.
	var ground := MeshInstance3D.new()
	var gp := PlaneMesh.new()
	gp.size = Vector2(30, 12)
	ground.mesh = gp
	var gm := StandardMaterial3D.new()
	gm.albedo_color = Color(0.3, 0.5, 0.25)
	ground.material_override = gm
	ground.position = Vector3(0, 0, -5.5)
	world.add_child(ground)
	var bed := MeshInstance3D.new()
	var bp := PlaneMesh.new()
	bp.size = Vector2(30, 14)
	bed.mesh = bp
	var bm := StandardMaterial3D.new()
	bm.albedo_color = Color(0.35, 0.3, 0.22)
	bed.material_override = bm
	bed.position = Vector3(0, -0.6, 7.5)
	world.add_child(bed)
	# Agua con el shader del estanque, que refleja personajes.
	var water := MeshInstance3D.new()
	var wp := PlaneMesh.new()
	wp.size = Vector2(30, 14)
	wp.subdivide_width = 60
	wp.subdivide_depth = 30
	water.mesh = wp
	var wmat := ShaderMaterial.new()
	wmat.shader = load(WATER_SHADER)
	water.material_override = wmat
	water.position = Vector3(0, -0.08, 7.5)
	world.add_child(water)
	water.set_instance_shader_parameter(&"actor_reflection", 1.0)
	water.add_to_group(&"reflective_water")

	var player := (load(PLAYER_SCENE) as PackedScene).instantiate() as Node3D
	world.add_child(player)
	player.call(&"SetFacing", &"up")
	var camera := Camera3D.new()
	world.add_child(camera)
	camera.fov = 40
	camera.position = Vector3(0, 4.5, 9.5)
	camera.look_at(Vector3(0, 0.4, -1.0))
	camera.current = true
	await process_frame

	var follower := player.get_node(^"PokemonFollower") as Node3D
	for i in 1500:
		if bool(follower.get(&"IsActive")) and not bool(follower.get(&"IsSummoning")):
			break
		await process_frame
	_check(bool(follower.get(&"IsActive")), "el seguidor aparece")
	# Que quede de frente al agua: el jugador camina hacia el agua y vuelve a mirar arriba.
	Input.action_press(&"move_down")
	await create_timer(0.35).timeout
	Input.action_release(&"move_down")
	await create_timer(1.6).timeout
	var mirror := follower.get_node_or_null(^"WaterReflection")
	_check(mirror != null, "nodo WaterReflection en el seguidor")
	print("  seguidor en ", follower.global_position, "  jugador en ", player.global_position)
	print("  intensidad del reflejo: ", mirror.get(&"CurrentStrength"), "  copia: ", mirror.get(&"HasMirrorModel"))
	_check(float(mirror.get(&"CurrentStrength")) > 0.05, "cerca del agua publica el reflejo")
	_check(bool(mirror.get(&"HasMirrorModel")), "hay copia del modelo para el reflejo")
	await _shot("reflejo_con")
	mirror.set(&"Strength", 0.0)
	await create_timer(0.2).timeout
	await _shot("reflejo_sin")
	mirror.set(&"Strength", 1.0)
	await create_timer(0.2).timeout
	# Mira el Pokémon desde el reflejo (lo que fotografía la cámara bajo el agua).
	var view := mirror.get_node_or_null(^"MirrorView") as SubViewport
	if view != null and DisplayServer.get_name() != "headless":
		await RenderingServer.frame_post_draw
		view.get_texture().get_image().save_png("%s/reflejo_foto.png" % SHOTS)
		print("  captura reflejo_foto")
	print("Reflejo del seguidor: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
