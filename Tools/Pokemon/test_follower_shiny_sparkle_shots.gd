extends SceneTree
## Capturas del brillo shiny al aparecer (PokemonShinySparkle3D) con Garchomp shiny (pm0445, hembra), con ventana:
##   GODOT --path . -s res://Tools/Pokemon/test_follower_shiny_sparkle_shots.gd [-- noshiny]
## Usa la partida real: Garchomp (c0445001, shiny) en el equipo; lo pone de seguidor solo en memoria (sin guardar).
## Comprueba que salen estrellas (VisibleStars > 0) durante el brillo; con «noshiny» fuerza Shiny = false en la
## aparición y comprueba que no sale ninguna. Guarda las capturas en SHOTS (no escribe la partida).

const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const GARCHOMP := "c0445001"
const SHOTS := "C:/Users/Beltz/Desktop/repos/blender/exported/shiny/capturas/sparkle"
## Tiempos de la aparición antes del brillo (destello y crecimiento).
const SUMMON_TIMES := [0.46, 0.7]
## Tiempos dentro del brillo (s desde que empieza; dura 1.7 s).
const SPARKLE_TIMES := [0.05, 0.2, 0.4, 0.6, 0.85, 1.1, 1.4, 1.65]

var _ok := 0
var _fail := 0


func _initialize() -> void:
	_run.call_deferred()
	create_timer(90.0).timeout.connect(func():
		print("Brillo shiny: tiempo agotado")
		quit(2))


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _run() -> void:
	var shiny := not OS.get_cmdline_user_args().has("noshiny")
	var partida := root.get_node_or_null(^"Partida")
	_check(partida != null, "autoload Partida")
	if partida == null:
		_finish()
		return
	_check(bool(partida.call(&"SetFollower", GARCHOMP)), "Garchomp puede ser seguidor")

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
	_check(bool(follower.get(&"IsSummoning")), "Garchomp empieza a aparecer")
	var view := follower.get(&"View") as Node3D
	_check(view != null and str(view.get(&"SpeciesId")) == "pm0445", "el modelo es pm0445")
	_check(view != null and bool(view.get(&"Shiny")), "Garchomp es shiny en la partida")
	var summon := follower.get_node(^"Summon")
	if not shiny:
		summon.set(&"Shiny", false)
	_check(bool(summon.get(&"Shiny")) == shiny, "Summon.Shiny = %s" % shiny)
	# Encuadre sobre el Pokémon (sale detrás del jugador).
	var target := (view.get_parent() as Node3D).global_position
	camera.position = target + Vector3(0, 3.2, 6.5)
	camera.look_at(target + Vector3(0, 1.0, 0))

	var tag := "shiny" if shiny else "normal"
	DirAccess.make_dir_recursive_absolute(SHOTS)
	for t: float in SUMMON_TIMES:
		while float(summon.get(&"ElapsedTime")) < t and bool(summon.get(&"IsPlaying")):
			await process_frame
		await _shot("%s/%s_summon_%03d.png" % [SHOTS, tag, int(t * 100)], "aparición t = %.2f" % float(summon.get(&"ElapsedTime")))

	var sparkle := summon.get(&"Sparkle") as Node3D
	_check(sparkle != null, "Summon tiene Sparkle")
	# Espera a que empiece el brillo (a los 0.86 s de la aparición) o a que termine la aparición.
	for i in 300:
		if bool(sparkle.get(&"IsPlaying")) or not bool(summon.get(&"IsPlaying")):
			break
		await process_frame
	var max_stars := 0
	if shiny:
		_check(bool(sparkle.get(&"IsPlaying")), "el brillo empieza")
		for t: float in SPARKLE_TIMES:
			while float(sparkle.get(&"ElapsedTime")) < t and bool(sparkle.get(&"IsPlaying")):
				max_stars = maxi(max_stars, int(sparkle.get(&"VisibleStars")))
				await process_frame
			var stars := int(sparkle.get(&"VisibleStars"))
			max_stars = maxi(max_stars, stars)
			await _shot("%s/shiny_sparkle_%03d.png" % [SHOTS, int(t * 100)],
				"brillo t = %.2f, estrellas %d" % [float(sparkle.get(&"ElapsedTime")), stars])
		_check(max_stars > 0, "salen estrellas durante el brillo (máx. %d)" % max_stars)
	else:
		# Sin shiny: recorre el mismo intervalo y no debe salir ninguna.
		var start := Time.get_ticks_msec()
		var shot_done := false
		var played := false
		while Time.get_ticks_msec() - start < 2600:
			played = played or bool(sparkle.get(&"IsPlaying"))
			max_stars = maxi(max_stars, int(sparkle.get(&"VisibleStars")))
			if not shot_done and Time.get_ticks_msec() - start > 600:
				shot_done = true
				await _shot("%s/normal_after_summon.png" % SHOTS, "sin shiny")
			await process_frame
		_check(not played, "sin shiny no empieza el brillo")
		_check(max_stars == 0,"sin shiny no sale ninguna estrella (máx. %d)" % max_stars)
	print("  estrellas visibles como máximo: ", max_stars)
	_finish()


func _shot(path: String, what: String) -> void:
	await RenderingServer.frame_post_draw
	root.get_texture().get_image().save_png(path)
	print("captura ", path, " (", what, ")")


func _finish() -> void:
	print("Brillo shiny: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
