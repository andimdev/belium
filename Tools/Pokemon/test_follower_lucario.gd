extends SceneTree
## Prueba: Lucario (pm0448) listo para el seguidor genérico (Source/Pokemon/Overworld/PokemonFollower3D.cs).
##   GODOT --headless --path . -s res://Tools/Pokemon/test_follower_lucario.gd
## Trabaja con una copia de la partida, que borra: si Lucario (uid c0448001) no está en el equipo lo pone ella. Lo hace seguidor en memoria y comprueba modelo, clips de cada rol, velocidad de caminar y que siga al jugador.

const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const LUCARIO := "c0448001"
const Party := preload("res://Tools/Pokemon/flight_party.gd")
const TEST_DIR := "user://_test_lucario"
const ROLE_CLIPS := [
	"defaultwait01_loop", "battlewait01_loop", "defaultidle01", "defaultidle02", "turn_l090", "turn_r090",
	"walk01_loop", "run01_loop", "stepout01_start", "stepout01", "stepout01_end", "jumpup01_start", "jumpup01_loop",
	"jumpdown01_start", "jumpdown01_loop", "land02", "rest01_start", "rest01_loop", "rest01_end", "sleep01_start",
	"sleep01_loop", "sleep01_end", "eat01_start", "eat01_loop", "eat01_end", "eat02_start", "eat02_loop", "eat02_end",
	"roar01", "refresh01", "attack01", "attack02", "rangeattack01", "rangeattack02_start", "rangeattack02_loop",
	"rangeattack02_end", "damage01", "damage02", "stun01_start", "stun01_loop", "stun01_end", "down01_start",
	"down01_loop", "down01_end", "glad01", "notice01", "hate01", "eye01", "mouth01",
]
var _ok := 0
var _fail := 0
var _real_dir := ""


func _initialize() -> void:
	_run.call_deferred()
	create_timer(120.0).timeout.connect(func():
		print("Lucario seguidor: tiempo agotado")
		quit(2))


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _run() -> void:
	var partida := root.get_node_or_null(^"Partida")
	_check(partida != null, "autoload Partida")
	if partida == null:
		_finish()
		return
	var original := str(partida.call(&"GetFollower"))
	_real_dir = str(partida.call(&"GetSaveDirectory"))
	var error := Party.bring(partida, TEST_DIR, LUCARIO, {"species": "pm0448"})
	_check(error.is_empty(), "copia de la partida con Lucario (%s)" % error)
	var in_party := false
	for p in partida.call(&"GetPartySummary"):
		if str((p as Dictionary).get("uid", "")) == LUCARIO:
			in_party = true
	_check(in_party, "Lucario (%s) está en el equipo" % LUCARIO)
	_check(original != LUCARIO, "el seguidor guardado sigue siendo otro (%s)" % original)
	_check(bool(partida.call(&"SetFollower", LUCARIO)), "Lucario puede ser seguidor")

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
	for i in 900:
		if bool(follower.get(&"IsActive")) and not bool(follower.get(&"IsSummoning")):
			break
		await process_frame
	_check(bool(follower.get(&"IsActive")), "Lucario aparece")
	var view := follower.get(&"View") as Node3D
	_check(str(view.get(&"SpeciesId")) == "pm0448", "el modelo es pm0448 (%s)" % view.get(&"SpeciesId"))
	var anims := view.get(&"Animations") as AnimationPlayer
	var count := anims.get_animation_list().size() if anims else 0
	print("  clips en el modelo: ", count)
	_check(count >= 49, "el glb trae todas las animaciones (%d)" % count)
	var missing: Array[String] = []
	for clip in ROLE_CLIPS:
		if str(view.call(&"FindClip", clip)).is_empty():
			missing.append(clip)
	_check(missing.is_empty(), "todos los clips de los roles existen (faltan %s)" % [missing])
	var walk_clip := str(view.call(&"FindClip", "walk01_loop"))
	_check(walk_clip.begins_with("pm0448_00_00"), "una sola variante (%s)" % walk_clip)
	_check(anims.get_animation(walk_clip).loop_mode != Animation.LOOP_NONE, "walk en bucle")
	var walk_speed := float(follower.get(&"WalkClipSpeed"))
	var run_speed := float(follower.get(&"RunClipSpeed"))
	print("  velocidad de clip: caminar %.2f m/s, correr %.2f m/s; reposo %d casillas, caminando %.1f" % [walk_speed, run_speed, int(follower.get(&"RestCellsBehind")), float(follower.get(&"WalkCellsBehind"))])
	_check(walk_speed > 0.1 and run_speed > walk_speed, "velocidades de caminar y correr del json")
	_check(int(follower.get(&"RestCellsBehind")) >= 1, "distancia de reposo")

	var start := follower.global_position
	var seen := {}
	Input.action_press(&"move_right")
	var end := Time.get_ticks_msec() + 1500
	while Time.get_ticks_msec() < end:
		await process_frame
		seen[str(view.get(&"CurrentAction"))] = true
	Input.action_release(&"move_right")
	await create_timer(1.5).timeout
	print("  acciones vistas: ", seen.keys())
	_check(seen.has("walk"), "camina con su clip de caminar")
	_check(follower.global_position.distance_to(start) > 1.0, "sigue al jugador")
	_check(absf(float(follower.get(&"CurrentCellsBehind")) - float(follower.get(&"RestCellsBehind"))) < 0.15, "vuelve a su distancia de reposo")

	partida.call(&"SetFollower", original)
	_check(str(partida.call(&"GetFollower")) == original, "seguidor original restaurado (sin guardar)")
	world.queue_free()
	await process_frame
	_finish()


func _finish() -> void:
	if not _real_dir.is_empty():
		Party.restore(root.get_node(^"Partida"), TEST_DIR, _real_dir)
	print("Lucario seguidor: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
