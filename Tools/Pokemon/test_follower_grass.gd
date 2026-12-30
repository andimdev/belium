extends SceneTree
## Prueba: el Pokémon seguidor pisa la hierba alta (GrassInteraction3D + IGrassActor) en un mundo vacío.
##   GODOT --headless --path . -s res://Tools/Pokemon/test_follower_grass.gd [-- --only pm0147]
## La hierba se pone a mano (AddGrassTuft), sin Terrain3D. Usa el seguidor de la partida real sin escribir nada, siempre andando
## (volando no deja pisadas), o la especie de --only en una copia.

const Party := preload("res://Tools/Pokemon/flight_party.gd")
const COPY := "user://_test_grass"
const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const GRASS_SCRIPT := "res://Source/World/Vegetation/GrassInteraction3D.cs"
var _real_dir := ""
var _ok := 0
var _fail := 0


func _initialize() -> void:
	_run.call_deferred()
	create_timer(120.0).timeout.connect(func():
		print("Hierba del seguidor: tiempo agotado")
		quit(2))


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _run() -> void:
	var partida := root.get_node(^"Partida")
	var args := OS.get_cmdline_user_args()
	if "--only" in args:
		_real_dir = str(partida.call(&"GetSaveDirectory"))
		var error := Party.make(partida, COPY, [args[args.find("--only") + 1]])
		_check(error.is_empty() and bool(partida.call(&"SetFollower", "test0000")), "copia de la partida (%s)" % error)
	for p: Dictionary in partida.call(&"GetPartySummary"):
		if str(p["uid"]) == str(partida.call(&"GetFollower")):
			partida.call(&"SetSpeciesFlying", str(p["species"]), false)	# solo en memoria: no se guarda
	var world := Node3D.new()
	root.add_child(world)
	var camera := Camera3D.new()
	world.add_child(camera)
	camera.position = Vector3(0, 8, 8)
	camera.look_at(Vector3.ZERO)
	var player := (load(PLAYER_SCENE) as PackedScene).instantiate() as Node3D
	world.add_child(player)
	await process_frame
	var follower := player.get_node_or_null(^"PokemonFollower") as Node3D
	_check(follower != null, "player_3d.tscn tiene PokemonFollower")
	if follower == null:
		_finish()
		return
	_check(follower.is_in_group(&"grass_actors"), "el seguidor está en el grupo grass_actors")

	var grass := (load(GRASS_SCRIPT) as Script).new() as Node3D
	grass.name = "GrassInteraction"
	grass.set(&"PlayerPath", player.get_path())
	world.add_child(grass)
	await process_frame
	await process_frame
	# Un prado de 24 × 24 m alrededor del jugador (un mechón cada 0,3 m).
	var y := player.global_position.y
	var x := -12.0
	while x <= 12.0:
		var z := -12.0
		while z <= 12.0:
			grass.call(&"AddGrassTuft", Vector3(player.global_position.x + x, y, player.global_position.z + z))
			z += 0.3
		x += 0.3

	for i in 900:
		if bool(follower.get(&"IsActive")):
			break
		await process_frame
	_check(bool(follower.get(&"IsActive")), "el seguidor aparece")
	await create_timer(0.6).timeout
	_check(bool(follower.get(&"GrassActive")), "GrassActive")
	_check(float(follower.get(&"GrassRadius")) >= 0.44, "radio en la hierba %.2f m" % float(follower.get(&"GrassRadius")))
	var before := int(grass.get(&"ActorStepsOnGrass"))
	_check(before == 0, "quieto no deja pisadas (%d)" % before)

	var max_leaves := 0
	Input.action_press(&"move_right")
	var end := Time.get_ticks_msec() + 2000
	while Time.get_ticks_msec() < end:
		await process_frame
		max_leaves = maxi(max_leaves, int(grass.get(&"ActiveLeaves")))
	Input.action_release(&"move_right")
	await create_timer(1.0).timeout
	var actor_steps := int(grass.get(&"ActorStepsOnGrass"))
	var all_steps := int(grass.get(&"StepsOnGrass"))
	print("  pisadas: jugador + Pokémon %d, del Pokémon %d; hojas a la vez (máx.) %d" % [all_steps, actor_steps, max_leaves])
	_check(actor_steps >= 4, "el Pokémon deja pisadas en la hierba (%d)" % actor_steps)
	_check(all_steps > actor_steps, "el jugador también (%d en total)" % all_steps)
	_check(max_leaves > 0, "salen mini hojas")

	world.queue_free()
	await process_frame
	_finish()


func _finish() -> void:
	if not _real_dir.is_empty():
		Party.restore(root.get_node(^"Partida"), COPY, _real_dir)
	print("Hierba del seguidor: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
