extends SceneTree
## Prueba: Metagross (pm0376) listo para el seguidor genérico (Source/Pokemon/Overworld/PokemonFollower3D.cs).
##   GODOT --headless --path . -s res://Tools/Pokemon/test_follower_metagross.gd
## Metagross (uid c0376001) sale de la partida real; si está en una caja, se prueba con una copia. Lo pone de seguidor solo en memoria
## (SetFollower, sin guardar) y comprueba modelo, clips de cada rol, velocidad de caminar y que siga al jugador.

const Party := preload("res://Tools/Pokemon/flight_party.gd")
const TEST_DIR := "user://_test_metagross"
const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const METAGROSS := "c0376001"
const ROLE_CLIPS := [
	"defaultwait01_loop", "battlewait01_loop", "defaultidle01", "defaultidle02", "turn_l090", "turn_r090",
	"walk01_loop", "run01_loop", "stepout01_start", "stepout01", "stepout01_end", "jumpup01_start",
	"jumpup01_loop", "jumpdown01_start", "jumpdown01_loop", "land02", "sleep01_start", "sleep01_loop",
	"sleep01_end", "eat01_start", "eat01_loop", "eat01_end", "roar01", "refresh01", "attack01", "attack02",
	"rangeattack01", "rangeattack02_start", "rangeattack02_loop", "rangeattack02_end", "damage01", "damage02",
	"stun01_start", "stun01_loop", "stun01_end", "down01_start", "down01_loop", "down01_end", "glad01",
	"notice01", "hate01", "eye01", "mouth01",
]
var _real_dir := ""
var _ok := 0
var _fail := 0


func _initialize() -> void:
	_run.call_deferred()
	create_timer(120.0).timeout.connect(func():
		print("Metagross seguidor: tiempo agotado")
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
	var error := Party.bring(partida, TEST_DIR, METAGROSS)
	_check(error.is_empty(), "Metagross en el equipo (%s)" % error)
	var in_party := false
	for p in partida.call(&"GetPartySummary"):
		if str((p as Dictionary).get("uid", "")) == METAGROSS:
			in_party = true
	_check(in_party, "Metagross (%s) está en el equipo" % METAGROSS)
	print("  seguidor guardado: ", original)
	_check(bool(partida.call(&"SetFollower", METAGROSS)), "Metagross puede ser seguidor")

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
	_check(bool(follower.get(&"IsActive")), "Metagross aparece")
	var view := follower.get(&"View") as Node3D
	_check(str(view.get(&"SpeciesId")) == "pm0376", "el modelo es pm0376 (%s)" % view.get(&"SpeciesId"))
	var anims := view.get(&"Animations") as AnimationPlayer
	var count := anims.get_animation_list().size() if anims else 0
	print("  clips en el modelo: ", count)
	_check(count >= 71, "el glb trae todas las animaciones (%d)" % count)
	var missing: Array[String] = []
	for clip in ROLE_CLIPS:
		if str(view.call(&"FindClip", clip)).is_empty():
			missing.append(clip)
	_check(missing.is_empty(), "todos los clips de los roles existen (faltan %s)" % [missing])
	var close_eye := view.find_child("pm0376_00_00_eye_b_mesh", true, false) as Node3D
	_check(close_eye != null and not close_eye.visible, "el juego de ojos alternativo (eye_b) está oculto")
	var walk_clip := str(view.call(&"FindClip", "walk01_loop"))
	_check(walk_clip.begins_with("pm0376_00_00_00030"), "una sola variante, juego 00xxx (%s)" % walk_clip)
	_check(anims.get_animation(walk_clip).loop_mode != Animation.LOOP_NONE, "walk en bucle")
	var walk_speed := float(follower.get(&"WalkClipSpeed"))
	var run_speed := float(follower.get(&"RunClipSpeed"))
	print("  velocidad de clip: caminar %.2f m/s, correr %.2f m/s; reposo %d casillas, caminando %.1f" % [walk_speed, run_speed, int(follower.get(&"RestCellsBehind")), float(follower.get(&"WalkCellsBehind"))])
	_check(walk_speed > 0.1 and run_speed > walk_speed, "velocidades de caminar y correr (root motion)")
	var turn_len := anims.get_animation(str(view.call(&"FindClip", "turn_l090"))).length
	_check(absf(turn_len - 1.0) < 0.1, "exportado a 60 fps: turn_l090 dura ~1 s (%.2f s)" % turn_len)
	_check(int(follower.get(&"RestCellsBehind")) >= 1, "distancia de reposo")

	var start := follower.global_position
	var seen := {}
	Input.action_press(&"move_right")
	var end := Time.get_ticks_msec() + 1500
	while Time.get_ticks_msec() < end:
		await process_frame
		seen[str(view.get(&"CurrentAction"))] = true
	Input.action_release(&"move_right")
	# Girar caminando: el giro turn_* se mezcla encima de walk.
	var blended := false
	Input.action_press(&"move_up")
	end = Time.get_ticks_msec() + 3000
	while Time.get_ticks_msec() < end:
		await process_frame
		seen[str(view.get(&"CurrentAction"))] = true
		if bool(follower.get(&"IsTurnBlended")) and "turn" in str(view.get(&"OverlayClip")):
			blended = true
	Input.action_release(&"move_up")
	await create_timer(1.5).timeout
	_check(blended, "al girar caminando mezcla turn_* con walk")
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
	print("Metagross seguidor: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
