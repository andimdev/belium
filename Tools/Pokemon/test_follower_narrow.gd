extends SceneTree
## Prueba de la caja de colisión del Pokémon seguidor (Source/Pokemon/Overworld/PokemonFollower3D.Placement.cs), en un
## mundo vacío con paredes de prueba:
##   GODOT --headless --path . -s res://Tools/Pokemon/test_follower_narrow.gd [-- --uid <uid>]   (sin --uid, todo el equipo: unos 5 min)
## Con cada Pokémon del equipo:
## A) Primeros pasos: recién salido, detrás del jugador que mira a la derecha, el jugador echa a andar hacia abajo (y
##    hacia arriba y a la izquierda): el Pokémon nunca se desliza de lado.
## B) Pasillo de 1,3 m: si cabe, pasa sin pararse; si no, se para antes de tocar nada, a los dos pasos vuelve a su Poké
##    Ball y sale solo al otro lado, sin que el jugador se pare, ya caminando o corriendo.
## Usa la partida real solo en memoria (SetFollower, sin guardar).

const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const GAP := 1.3
const CORRIDOR_START := 7.5
const CORRIDOR_END := 13.5
var _ok := 0
var _fail := 0
var _world: Node3D
var _player: Node3D
var _follower: Node3D


func _initialize() -> void:
	_run.call_deferred()
	create_timer(560.0).timeout.connect(func():
		print("Pasos estrechos: tiempo agotado")
		quit(2))


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _wall(center: Vector3, size: Vector3) -> void:
	var body := StaticBody3D.new()
	var shape := CollisionShape3D.new()
	var box := BoxShape3D.new()
	box.size = size
	shape.shape = box
	body.add_child(shape)
	_world.add_child(body)
	body.global_position = center + Vector3(0, size.y * 0.5, 0)


func _open_world(walls: bool) -> bool:
	_world = Node3D.new()
	root.add_child(_world)
	var camera := Camera3D.new()
	_world.add_child(camera)
	camera.position = Vector3(0, 8, 8)
	camera.look_at(Vector3.ZERO)
	_player = (load(PLAYER_SCENE) as PackedScene).instantiate() as Node3D
	_world.add_child(_player)
	await process_frame
	_player.call(&"SetFacing", &"right")
	if walls:
		var length := CORRIDOR_END - CORRIDOR_START
		var x := (CORRIDOR_START + CORRIDOR_END) * 0.5
		for side in [-1.0, 1.0]:
			_wall(Vector3(x, 0, side * (GAP * 0.5 + 2.0)), Vector3(length, 2.0, 4.0))
	_follower = _player.get_node(^"PokemonFollower") as Node3D
	for i in 1200:
		if bool(_follower.get(&"IsActive")) and not bool(_follower.get(&"IsSummoning")):
			return true
		await process_frame
	return false


func _close_world() -> void:
	for action in [&"move_right", &"move_left", &"move_up", &"move_down", &"run"]:
		Input.action_release(action)
	_world.queue_free()
	await process_frame
	await process_frame


## Segundos seguidos que el Pokémon avanza mirando a más de 60° de hacia donde se mueve (al girar 90° son < 0,25 s).
func _first_steps(action: StringName) -> void:
	if not await _open_world(false):
		_check(false, "sale de la Poké Ball")
		return
	Input.action_press(action)
	var begin := Time.get_ticks_msec()
	var last := _follower.global_position
	var last_ms := begin
	var streak := 0.0
	var worst := 0.0
	var travelled := 0.0
	# A la izquierda el jugador da media vuelta y el Pokémon espera un segundo antes de seguirlo.
	var span := 4200 if action == &"move_left" else 3200
	while Time.get_ticks_msec() - begin < span:
		await process_frame
		var now := Time.get_ticks_msec()
		var moved := _follower.global_position - last
		moved.y = 0
		last = _follower.global_position
		travelled += moved.length()
		if moved.length() > 0.002:
			var off := absf(wrapf(atan2(moved.x, moved.z) - _follower.rotation.y, -PI, PI))
			streak = streak + (now - last_ms) / 1000.0 if off > deg_to_rad(60) else 0.0
			worst = maxf(worst, streak)
		last_ms = now
	_check(travelled > 3.0, "primeros pasos %s: sigue al jugador (%.1f m)" % [action, travelled])
	_check(worst < 0.36, "primeros pasos %s: no se desliza de lado (%.2f s)" % [action, worst])
	await _close_world()


func _corridor(run: bool) -> void:
	if not await _open_world(true):
		_check(false, "sale de la Poké Ball")
		return
	var box: Vector3 = _follower.get(&"BodyBoxSize")
	# La caja puede ir descentrada: cuenta el lado que más sobresale. A menos de 5 mm del límite (Infernape), los milímetros que cambia al medirla
	# deciden si pasa: vale lo que haga, y se comprueba entero.
	var body: AABB = _follower.get(&"_bodyBox")
	var half := maxf(absf(body.position.x), absf(body.end.x))
	var borderline := absf(half - GAP * 0.5) < 0.005
	var fits := half < GAP * 0.5
	var how := "corriendo" if run else "caminando"
	if run:
		Input.action_press(&"run")
	Input.action_press(&"move_right")
	var overlap := 0
	var held := false
	var held_x := 0.0
	var stored_x := -1.0
	var out_x := -1.0
	var out_ms := 0
	var out_action := ""
	var out_moving := false
	var steps_max := 0
	var begin := Time.get_ticks_msec()
	while _player.global_position.x < CORRIDOR_END + 14.0 and Time.get_ticks_msec() - begin < 16000:
		await process_frame
		var stored := bool(_follower.get(&"IsStoredForSpace"))
		if not stored and not bool(_follower.call(&"IsBodyClearNow")):
			overlap += 1
		if bool(_follower.get(&"IsHeldByCollision")):
			if not held:
				held_x = _player.global_position.x
			held = true
		if held and stored_x < 0.0 and bool(_follower.get(&"IsRecalling")):
			stored_x = _player.global_position.x
		if stored_x >= 0.0 and out_x < 0.0 and bool(_follower.get(&"IsSummoning")):
			out_x = _follower.global_position.x
			out_ms = Time.get_ticks_msec()
		if out_x >= 0.0 and out_action == "" and Time.get_ticks_msec() - out_ms > 600:
			out_action = str(_follower.get(&"CurrentAction"))
			out_moving = bool(_player.get(&"IsStepping"))
	print("  %s: caja %.2f×%.2f×%.2f  parado con el jugador en x=%.1f, vuelve en x=%.1f, sale en x=%.1f (%s)" % [
		how, box.x, box.y, box.z, held_x, stored_x, out_x, out_action])
	_check(overlap == 0, "%s: nunca se mete en una pared (%d fotogramas)" % [how, overlap])
	if borderline:
		print("  %s: justo en el límite (%.3f m), %s" % [how, half, "se para" if held else "pasa"])
		fits = not held
	if fits:
		_check(not held and stored_x < 0.0, "%s: cabe, así que pasa sin pararse" % how)
	else:
		_check(held, "%s: no cabe, se para antes" % how)
		_check(stored_x >= 0.0, "%s: vuelve a su Poké Ball" % how)
		_check(stored_x - held_x > 0.9 and stored_x - held_x < 3.1, "%s: a los dos pasos (%.1f m)" % [how, stored_x - held_x])
		_check(out_x > CORRIDOR_END, "%s: sale solo al otro lado (x=%.1f)" % [how, out_x])
		_check(out_moving and out_action == ("run" if run else "walk"), "%s: sale ya al paso del jugador (%s)" % [how, out_action])
	Input.action_release(&"move_right")
	Input.action_release(&"run")
	await create_timer(1.8).timeout
	_check(bool(_follower.get(&"IsActive")), "%s: al final está a la vista" % how)
	var lag := float(_follower.get(&"CurrentCellsBehind"))
	_check(absf(lag - float(_follower.get(&"RestCellsBehind"))) < 0.15, "%s: y a su distancia de reposo (%.2f)" % [how, lag])
	await _close_world()


## Entra un poco en el pasillo, se arrepiente y vuelve: el Pokémon grande no se queda atascado.
func _turn_back() -> void:
	if not await _open_world(true):
		_check(false, "sale de la Poké Ball")
		return
	if (_follower.get(&"BodyBoxSize") as Vector3).x < GAP:
		await _close_world()
		return
	Input.action_press(&"move_right")
	for i in 900:
		await process_frame
		if bool(_follower.get(&"IsHeldByCollision")):
			break
	Input.action_release(&"move_right")
	Input.action_press(&"move_left")
	# Hasta que quede sitio de sobra para el más largo (Giratina, casi 6 m).
	for i in 3000:
		await process_frame
		if _player.global_position.x < -9.0:
			break
	Input.action_release(&"move_left")
	await create_timer(3.0).timeout
	print("  vuelta: jugador x=%.1f, Pokémon x=%.1f  %s%s" % [_player.global_position.x, _follower.global_position.x,
		"parado " if bool(_follower.get(&"IsHeldByCollision")) else "", "guardado" if bool(_follower.get(&"IsStoredForSpace")) else ""])
	_check(bool(_follower.get(&"IsActive")) and not bool(_follower.get(&"IsHeldByCollision")), "si el jugador da la vuelta, lo sigue")
	_check(bool(_follower.call(&"IsBodyClearNow")), "si el jugador da la vuelta, queda en un sitio libre")
	await _close_world()


func _run() -> void:
	var partida := root.get_node_or_null(^"Partida")
	_check(partida != null, "autoload Partida")
	if partida == null:
		_finish()
		return
	var original := str(partida.call(&"GetFollower"))
	var args := OS.get_cmdline_user_args()
	for member in partida.call(&"GetPartySummary"):
		var uid := str((member as Dictionary)["uid"])
		if "--uid" in args and uid != args[args.find("--uid") + 1]:
			continue
		if not bool(partida.call(&"SetFollower", uid)):
			print("(", uid, " no está en el equipo)")
			continue
		print("== ", uid)
		await _first_steps(&"move_down")
		await _first_steps(&"move_up")
		await _first_steps(&"move_left")
		await _corridor(false)
		await _corridor(true)
		await _turn_back()
	partida.call(&"SetFollower", original)
	_finish()


func _finish() -> void:
	print("Pasos estrechos: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
