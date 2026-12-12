extends SceneTree
## Capturas de la aparición del Pokémon seguidor (rayo, destello, crecimiento), con ventana:
##   GODOT --path . -s res://Tools/Pokemon/test_follower_summon_shots.gd
## Guarda res://Tools/Pokemon/_shots/summon_*.png (borrarlas después). No escribe la partida.

const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const SHOTS := "res://Tools/Pokemon/_shots"
const TIMES := [0.08, 0.16, 0.26, 0.38, 0.46, 0.56, 0.7, 0.9, 1.1, 1.41]


func _initialize() -> void:
	_run.call_deferred()
	create_timer(60.0).timeout.connect(func(): quit(2))


func _run() -> void:
	root.size = Vector2i(1280, 720)
	var world := Node3D.new()
	root.add_child(world)
	var env := Environment.new()
	env.background_mode = Environment.BG_COLOR
	env.background_color = Color(0.36, 0.52, 0.42)
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color(0.7, 0.75, 0.8)
	env.ambient_light_energy = 0.5
	env.tonemap_mode = Environment.TONE_MAPPER_FILMIC
	env.glow_enabled = true
	var we := WorldEnvironment.new()
	we.environment = env
	world.add_child(we)
	var sun := DirectionalLight3D.new()
	sun.rotation_degrees = Vector3(-50, -30, 0)
	sun.shadow_enabled = true
	world.add_child(sun)
	var floor_mesh := MeshInstance3D.new()
	var plane := PlaneMesh.new()
	plane.size = Vector2(40, 40)
	floor_mesh.mesh = plane
	var floor_mat := StandardMaterial3D.new()
	floor_mat.albedo_color = Color(0.3, 0.5, 0.25)
	floor_mesh.material_override = floor_mat
	world.add_child(floor_mesh)

	var player := (load(PLAYER_SCENE) as PackedScene).instantiate() as Node3D
	world.add_child(player)
	var camera := Camera3D.new()
	world.add_child(camera)
	camera.fov = 40
	camera.position = player.global_position + Vector3(0, 5.5, 7.5)
	camera.look_at(player.global_position + Vector3(0, 0.6, 0))
	camera.current = true

	var follower := player.get_node(^"PokemonFollower") as Node3D
	for i in 1200:
		if bool(follower.get(&"IsSummoning")):
			break
		await process_frame
	var summon := follower.get_node(^"Summon")
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(SHOTS))
	# Por tiempo de la aparición (no real): así un tirón de carga no se salta ninguna fase.
	for t: float in TIMES:
		while float(summon.get(&"ElapsedTime")) < t and bool(summon.get(&"IsPlaying")):
			await process_frame
		await RenderingServer.frame_post_draw
		var img := root.get_texture().get_image()
		var name := "%s/summon_%03d.png" % [SHOTS, int(t * 100)]
		img.save_png(name)
		print("captura ", name, " (t = %.2f s)" % float(summon.get(&"ElapsedTime")))
	quit(0)
