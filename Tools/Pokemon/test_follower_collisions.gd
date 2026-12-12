extends SceneTree
## Prueba: el Pokémon seguidor respeta las colisiones del mapa sin tener colisiones propias
## (Source/Pokemon/Overworld/PokemonFollower3D.Placement.cs), en un mundo vacío con paredes de prueba:
##   GODOT --headless --path . -s res://Tools/Pokemon/test_follower_collisions.gd
## 1) Encerrado sin sitio: no aparece. 2) Con sitio pero una pared detrás: aparece donde cabe.
## 3) Al pararse con su sitio dentro de una pared: se aparta a una casilla libre. 4) Al volver a correr recupera
## su distancia y corre siempre en la dirección del jugador. Usa el seguidor de la partida real sin escribir nada.

const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
var _ok := 0
var _fail := 0
var _world: Node3D


func _initialize() -> void:
	_run.call_deferred()
	create_timer(150.0).timeout.connect(func():
		print("Colisiones del seguidor: tiempo agotado")
		quit(2))


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _wall(center: Vector3, size: Vector3) -> StaticBody3D:
	var body := StaticBody3D.new()
	var shape := CollisionShape3D.new()
	var box := BoxShape3D.new()
	box.size = size
	shape.shape = box
	body.add_child(shape)
	_world.add_child(body)
	body.global_position = center + Vector3(0, size.y * 0.5, 0)
	return body


func _settle() -> void:
	await physics_frame
	await physics_frame


func _hold(action: StringName, seconds: float) -> void:
	Input.action_press(action)
	var end := Time.get_ticks_msec() + int(seconds * 1000.0)
	while Time.get_ticks_msec() < end:
		await process_frame
	Input.action_release(action)


func _run() -> void:
	_world = Node3D.new()
	root.add_child(_world)
	var camera := Camera3D.new()
	_world.add_child(camera)
	camera.position = Vector3(0, 8, 8)
	camera.look_at(Vector3.ZERO)
	var player := (load(PLAYER_SCENE) as PackedScene).instantiate() as Node3D
	_world.add_child(player)
	await process_frame
	var follower := player.get_node_or_null(^"PokemonFollower") as Node3D
	_check(follower != null, "player_3d.tscn tiene PokemonFollower")
	if follower == null:
		_finish()
		return
	var cell: float = float(player.get(&"CellSize"))
	var p := player.global_position

	# 1) Encerrado en una casilla: no hay sitio para Milotic.
	var ring: Array[StaticBody3D] = [
		_wall(p + Vector3(cell, 0, 0), Vector3(0.3, 2.0, 3.0 * cell)),
		_wall(p - Vector3(cell, 0, 0), Vector3(0.3, 2.0, 3.0 * cell)),
		_wall(p + Vector3(0, 0, cell), Vector3(3.0 * cell, 2.0, 0.3)),
		_wall(p - Vector3(0, 0, cell), Vector3(3.0 * cell, 2.0, 0.3)),
	]
	await _settle()
	for i in 1200:
		if bool(follower.get(&"IsWaitingForSpace")) or bool(follower.get(&"IsActive")):
			break
		await process_frame
	await create_timer(1.5).timeout
	_check(bool(follower.get(&"IsWaitingForSpace")), "encerrado: espera sitio")
	_check(not bool(follower.get(&"IsActive")), "encerrado: no aparece")

	# 2) Se quita el encierro; queda una pared justo donde iría (detrás del jugador).
	for w in ring:
		w.queue_free()
	var facing: Vector3 = player.call(&"GetFacingVector")
	var behind := p - facing * cell * float(follower.get(&"RestCellsBehind"))
	var wall_behind := _wall(behind, Vector3(1.4 * cell, 2.0, 1.4 * cell))
	await _settle()
	for i in 600:
		if bool(follower.get(&"IsActive")):
			break
		await process_frame
	_check(bool(follower.get(&"IsActive")), "con sitio: aparece")
	await create_timer(1.6).timeout
	_check(bool(follower.call(&"IsBodyClearNow")), "aparece fuera de la pared (en %s)" % [follower.global_position])
	var gap := Vector2(follower.global_position.x - p.x, follower.global_position.z - p.z).length()
	_check(gap >= cell * float(follower.get(&"RestCellsBehind")) - 0.1, "sin echarse encima del jugador (%.2f m)" % gap)
	wall_behind.queue_free()
	await _settle()

	# 3) Caminar un poco y parar; luego una pared donde quedará al pararse tras un paso más.
	await _hold(&"move_right", 1.0)
	await create_timer(1.5).timeout
	_check(bool(follower.call(&"IsBodyClearNow")), "tras caminar está libre")
	var trap := _wall(follower.global_position, Vector3(1.0 * cell, 2.0, 1.0 * cell))
	await _settle()
	await _hold(&"move_right", 0.2)
	var parked := false
	var end := Time.get_ticks_msec() + 3000
	while Time.get_ticks_msec() < end:
		await process_frame
		parked = parked or bool(follower.get(&"IsParking"))
	await create_timer(0.5).timeout
	print("  se aparta: ", parked, "  posición ", follower.global_position, "  jugador ", player.global_position)
	_check(bool(follower.call(&"IsBodyClearNow")), "al pararse junto a la pared se aparta a un sitio libre")
	var far := Vector2(follower.global_position.x - player.global_position.x, follower.global_position.z - player.global_position.z).length()
	_check(far <= cell * (float(follower.get(&"RestCellsBehind")) + 1.6), "y sigue cerca del jugador (%.2f m)" % far)

	# 4) Al volver a correr retoma el camino y recupera su distancia de reposo. Regla fija: mientras se mueve con el
	# jugador corre en su misma dirección (+X), nunca de lado, aunque vuelva a su camino desde donde se apartó.
	trap.queue_free()
	await _settle()
	var has_run := InputMap.has_action(&"run")
	if has_run:
		Input.action_press(&"run")
	var worst := 0.0
	var samples := 0
	var last := follower.global_position
	Input.action_press(&"move_right")
	var start_ms := Time.get_ticks_msec()
	while Time.get_ticks_msec() - start_ms < 1600:
		await process_frame
		var moved := follower.global_position - last
		last = follower.global_position
		# Tras el giro inicial (0,45 s), mientras se mueve debe mirar a +X.
		if Time.get_ticks_msec() - start_ms > 600 and Vector2(moved.x, moved.z).length() > 0.001:
			var off := absf(wrapf(follower.rotation.y - PI * 0.5, -PI, PI))
			worst = maxf(worst, off)
			samples += 1
	Input.action_release(&"move_right")
	if has_run:
		Input.action_release(&"run")
	print("  corriendo: %d muestras, desvío máx. %.1f°" % [samples, rad_to_deg(worst)])
	_check(samples > 10 and worst < deg_to_rad(12.0), "corre en la dirección del jugador (desvío máx. %.1f°)" % rad_to_deg(worst))
	await create_timer(1.5).timeout
	var lag := float(follower.get(&"CurrentCellsBehind"))
	_check(absf(lag - float(follower.get(&"RestCellsBehind"))) < 0.15, "se reacopla al jugador (%.2f casillas)" % lag)
	_check(bool(follower.call(&"IsBodyClearNow")), "y sigue libre")

	_world.queue_free()
	await process_frame
	_finish()


func _finish() -> void:
	print("Colisiones del seguidor: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
