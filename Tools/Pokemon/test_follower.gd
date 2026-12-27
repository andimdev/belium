extends SceneTree
## Prueba del Pokémon seguidor (Source/Pokemon/Overworld/PokemonFollower3D.cs) en un mundo vacío, sin mapa:
##   GODOT --headless --path . -s res://Tools/Pokemon/test_follower.gd
## Usa el seguidor de la partida real (autoload Partida, character.follower) sin escribir nada.

const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
var _ok := 0
var _fail := 0


func _initialize() -> void:
	_run.call_deferred()
	create_timer(120.0).timeout.connect(func():
		print("Seguidor: tiempo agotado (la prueba no terminó)")
		quit(2))


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _wait(seconds: float) -> void:
	await create_timer(seconds).timeout


var _hold_start_moved := 0.0	# cuánto se movió el Pokémon en los primeros 0,12 s del paseo
var _hold_end_gap := 0.0	# distancia (m) justo antes de soltar
var _turn_blends := {}	# clips turn_* mezclados vistos -> acción de debajo (walk/run)
var _turn_peak := 0.0	# peso máximo de la mezcla del giro


func _gap(follower: Node3D, player: Node3D) -> float:
	return Vector2(follower.global_position.x - player.global_position.x, follower.global_position.z - player.global_position.z).length()


func _hold(action: StringName, seconds: float, follower: Node3D, player: Node3D, log := false) -> Array:
	var seen := {}
	var start_pos := follower.global_position
	_hold_start_moved = 0.0
	_turn_blends = {}
	_turn_peak = 0.0
	var view := follower.get(&"View") as Node
	Input.action_press(action)
	var begin := Time.get_ticks_msec()
	var end := begin + int(seconds * 1000.0)
	while Time.get_ticks_msec() < end:
		await process_frame
		seen[str(follower.get(&"CurrentAction"))] = true
		if bool(follower.get(&"IsTurnBlended")) and bool(view.get(&"IsOverlayPlaying")):
			_turn_blends[str(view.get(&"OverlayClip"))] = str(follower.get(&"CurrentAction"))
			_turn_peak = maxf(_turn_peak, float(view.get(&"OverlayWeight")))
		if Time.get_ticks_msec() - begin < 120:
			_hold_start_moved = maxf(_hold_start_moved, follower.global_position.distance_to(start_pos))
	_hold_end_gap = float(follower.get(&"CurrentCellsBehind"))
	Input.action_release(action)
	return seen.keys()


func _run() -> void:
	var partida := root.get_node_or_null(^"Partida")
	_check(partida != null, "autoload Partida")
	print("Seguidor en la partida: «", partida.call(&"GetFollower") if partida else "", "»")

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
		if bool(follower.get(&"IsActive")):
			break
		await process_frame
	_check(bool(follower.get(&"IsActive")), "el seguidor aparece")
	# Sale de la Poké Ball: al hacerse visible aún está creciendo desde el destello.
	var first_scale: float = (follower.get(&"View") as Node3D).scale.x
	_check(bool(follower.get(&"IsSummoning")), "aparece con la animación de la Poké Ball")
	_check(follower.get_node_or_null(^"Summon") != null, "nodo Summon del efecto")
	await create_timer(1.2).timeout
	_check(not bool(follower.get(&"IsSummoning")), "la aparición termina")
	var final_scale: float = (follower.get(&"View") as Node3D).scale.x
	_check(first_scale < final_scale * 0.9, "crece desde el destello (%.2f → %.2f)" % [first_scale, final_scale])
	await _wait(0.3)
	var cells := int(follower.get(&"RestCellsBehind"))
	var walk_cells := float(follower.get(&"WalkCellsBehind"))
	print("  casillas por detrás: reposo ", cells, ", caminando ", walk_cells, "  escala: ", follower.get(&"View").scale)
	_check(walk_cells == cells + 1 or walk_cells > cells, "caminando va más lejos que en reposo (%.1f > %d)" % [walk_cells, cells])
	var gap := _gap(follower, player)
	_check(absf(gap - cells) < 0.2, "empieza %d casilla(s) detrás (%.2f m)" % [cells, gap])
	_check(str(follower.get(&"CurrentAction")) == "wait", "en reposo: wait")

	# Caminar hacia la derecha de la pantalla.
	var seen := await _hold(&"move_right", 1.6, follower, player)
	_check("walk" in seen, "camina con walk (vistos: %s)" % [seen])
	_check(_hold_start_moved < 0.02, "al echar a andar espera quieto (se movió %.3f m)" % _hold_start_moved)
	_check(absf(_hold_end_gap - walk_cells) < 0.15, "caminando va a %.1f casillas (%.2f)" % [walk_cells, _hold_end_gap])
	await _wait(1.2)
	gap = _gap(follower, player)
	_check(absf(gap - cells) < 0.2, "al parar se acerca a %d casilla(s) (%.2f m)" % [cells, gap])
	_check(str(follower.get(&"CurrentAction")) == "wait", "al parar vuelve a wait")

	# Correr y girar.
	Input.action_press(&"run")
	seen = await _hold(&"move_up", 1.4, follower, player)
	Input.action_release(&"run")
	_check("run" in seen, "corre con run (vistos: %s)" % [seen])
	var blended_turn := false
	for clip in _turn_blends:
		if "turn" in str(clip) and _turn_blends[clip] == "run":
			blended_turn = true
	_check(blended_turn, "corriendo, el giro turn_* se mezcla con run (mezclas: %s)" % [_turn_blends])
	_check(not ("turn_left" in seen or "turn_right" in seen), "el giro no sustituye a run (vistos: %s)" % [seen])
	_check(_turn_peak > 0.5, "la mezcla del giro llega a notarse (peso máx. %.2f)" % _turn_peak)
	await _wait(0.8)
	_check(not bool((follower.get(&"View") as Node).get(&"IsOverlayPlaying")), "la mezcla del giro termina")
	_check(absf(_hold_end_gap - walk_cells) < 0.15, "corriendo va a %.1f casillas sobre el camino (%.2f)" % [walk_cells, _hold_end_gap])
	await _wait(0.6)
	_check(absf(float(follower.get(&"CurrentCellsBehind")) - cells) < 0.1, "al parar queda a %d casilla(s) sobre el camino" % cells)

	# Caminar y girar: el giro se mezcla con walk.
	seen = await _hold(&"move_left", 1.6, follower, player)
	var walk_turn := false
	for clip in _turn_blends:
		if "turn" in str(clip) and _turn_blends[clip] == "walk":
			walk_turn = true
	_check(walk_turn, "caminando, el giro turn_* se mezcla con walk (mezclas: %s)" % [_turn_blends])
	await _wait(1.4)
	_check(str(follower.get(&"CurrentAction")) == "wait", "tras girar caminando vuelve a wait")

	# Mirar al Pokémon (queda a la derecha tras caminar a la izquierda) e interactuar.
	player.call(&"SetFacing", &"right")
	_check(bool(follower.call(&"TryInteract")), "Enter/F mirándolo: lo atiende")
	await process_frame
	_check(str(follower.get(&"CurrentAction")) == "roar", "ruge (roar)")
	player.call(&"SetFacing", &"left")
	_check(not bool(follower.call(&"TryInteract")), "de espaldas no lo atiende")

	world.queue_free()
	await process_frame
	_finish()


func _finish() -> void:
	print("Seguidor: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
