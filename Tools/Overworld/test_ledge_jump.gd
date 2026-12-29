extends SceneTree
## Prueba de los saltos de desnivel (Docs/saltar_desniveles.md) sobre el terreno real, en el borde oeste de la meseta de Ruta 201:
##   GODOT --headless --fixed-fps 60 --path . -s res://Tools/Overworld/test_ledge_jump.gd [-- --uid <uid>] [--trace]
## Sin --uid, con el seguidor de la partida; «--uid all», todo el equipo. Usa la partida solo en memoria (SetFollower, sin guardar).
## Con --fixed-fps el tiempo es simulado: va más rápido que el real y sale siempre igual.

const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const TERRAIN_DATA := "res://Maps/map_001_3d_data"
const EDGE := 46.0	# última casilla de arriba (x); el pie está en EDGE - 1. La cámara mira hacia +X: «abajo» en pantalla es -X
const JUMP := 2.0	# casillas que avanza el salto (LedgeJumpCells)
## El modelo se carga en otro hilo: se espera en tiempo real, porque con --fixed-fps los fotogramas van más rápido.
const LOAD_LIMIT_MS := 60000
const ROW := 0.0
const DROP := 0.5

var _ok := 0
var _fail := 0
var _label := ""
var _trace := false
var _world: Node3D
var _player: CharacterBody3D
var _follower: Node3D
var _view: Node3D
var _sprite: Node3D
var _jumps := 0
var _landings := 0
var _follower_jumps := 0
var _follower_landings := 0
var _blocked := 0
var _follower_landing := Vector3.ZERO


func _initialize() -> void:
	_run.call_deferred()
	create_timer(900.0).timeout.connect(func():
		print("Saltos: tiempo agotado")
		quit(2))


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA [", _label, "]: ", what)


func _frames(count: int) -> void:
	for i in count:
		await process_frame


func _open_world() -> void:
	_world = Node3D.new()
	root.add_child(_world)
	var terrain := ClassDB.instantiate(&"Terrain3D") as Node3D
	terrain.name = "Terrain"
	terrain.set(&"data_directory", TERRAIN_DATA)
	terrain.set(&"collision_mode", 4)
	_world.add_child(terrain)
	var camera := Camera3D.new()
	_world.add_child(camera)
	camera.position = Vector3(EDGE - 10.0, 19.0, ROW)
	camera.look_at(Vector3(EDGE, 10.5, ROW))
	terrain.call(&"set_camera", camera)
	_player = (load(PLAYER_SCENE) as PackedScene).instantiate() as CharacterBody3D
	_player.position = Vector3(EDGE + 4.0, 10.5, ROW)
	_player.set(&"TerrainPath", NodePath("../Terrain"))
	_world.add_child(_player)
	await process_frame
	_sprite = _player.get(&"AnimatedSprite") as Node3D
	_follower = _player.get_node(^"PokemonFollower") as Node3D
	_view = _follower.get(&"View") as Node3D
	_player.connect(&"LedgeJumpStarted", func(_a, _b): _jumps += 1)
	_player.connect(&"LedgeJumpLanded", func(_a): _landings += 1)
	_player.connect(&"StepBlocked", func(_a, _b): _blocked += 1)
	_follower.connect(&"LedgeJumpStarted", func(_a, _b): _follower_jumps += 1)
	_follower.connect(&"LedgeJumpLanded", func(at: Vector3):
		_follower_landings += 1
		_follower_landing = at)


## Coloca al jugador mirando hacia el desnivel, con el Pokémon detrás en línea recta.
func _place(x: float, z := ROW, facing := &"down") -> void:
	while bool(_player.get(&"IsStepping")):
		await process_frame
	_player.global_position = _player.call(&"GroundPosition", Vector3(x, 10.0, z), true)
	_player.call(&"SetFacing", facing)
	_player.call(&"ResetVisualInterpolation")
	await _frames(30)
	var limit := Time.get_ticks_msec() + LOAD_LIMIT_MS
	while Time.get_ticks_msec() < limit:
		await process_frame
		if bool(_follower.get(&"IsActive")) and not bool(_follower.get(&"IsSummoning")) \
				and str(_follower.get(&"CurrentAction")) == "wait":
			break
	_jumps = 0
	_landings = 0
	_follower_jumps = 0
	_follower_landings = 0
	_blocked = 0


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


## Pulsa [param action] hasta que empiece un paso y lo deja terminar.
func _step(action: StringName, watch: Callable = Callable()) -> void:
	Input.action_press(action)
	for i in 30:
		await process_frame
		if watch.is_valid():
			watch.call()
		if bool(_player.get(&"IsStepping")):
			break
	Input.action_release(action)
	while bool(_player.get(&"IsStepping")):
		await process_frame
		if watch.is_valid():
			watch.call()


func _ground(p: Vector3) -> float:
	return (_player.call(&"GroundPosition", p, true) as Vector3).y


func _flat_gap() -> float:
	return Vector2(_follower.global_position.x - _player.global_position.x, _follower.global_position.z - _player.global_position.z).length()


# Lo que se vio del Pokémon mientras se le observaba.
var _phases: Array[String] = []
var _last_position: Vector3
var _max_lift := 0.0
var _max_jump := 0.0	# mayor cambio de posición en un fotograma
var _max_sideways := 0.0
var _min_x := INF
var _below_ground := 0.0


# Huesos de la cola en la pose final del fotograma (con PokemonTailLift3D ya aplicado).
var _tail_skeleton: Skeleton3D
var _tail: PackedInt32Array = []
var _tail_worst := 0.0


## Metros que llegó a hundirse la cola en la parte alta del desnivel desde el último _watch_reset().
func _tail_depth() -> float:
	return _tail_worst


func _find_tail() -> void:
	if is_instance_valid(_tail_skeleton) and _tail_skeleton.skeleton_updated.is_connected(_measure_tail):
		_tail_skeleton.skeleton_updated.disconnect(_measure_tail)
	_tail_skeleton = null
	_tail = []
	for node in (_view.get(&"Model") as Node).find_children("*", "Skeleton3D", true, false):
		if (node as Skeleton3D).is_visible_in_tree():
			_tail_skeleton = node
			break
	if _tail_skeleton == null:
		return
	for bone in _tail_skeleton.get_bone_count():
		if _tail_skeleton.get_bone_name(bone).to_lower().begins_with("tail") and not _tail_skeleton.get_bone_children(bone).is_empty():
			_tail.append(bone)
	_tail_skeleton.skeleton_updated.connect(_measure_tail)


func _measure_tail() -> void:
	for bone in _tail:
		var at := (_tail_skeleton.global_transform * _tail_skeleton.get_bone_global_pose(bone)).origin
		var ground := _ground(at)
		if ground > _ground(_follower.global_position) + 0.1 and not bool(_follower.get(&"IsLedgeJumping")):
			_tail_worst = maxf(_tail_worst, ground - at.y)


func _watch_reset() -> void:
	_tail_worst = 0.0
	_phases.clear()
	_last_position = _follower.global_position
	_max_lift = 0.0
	_max_jump = 0.0
	_max_sideways = 0.0
	_min_x = INF
	_below_ground = 0.0


func _watch() -> void:
	var p := _follower.global_position
	var phase := "%s/%s" % [_follower.get(&"CurrentAction"), _view.get(&"CurrentActionPhase")]
	if _phases.is_empty() or _phases[-1] != phase:
		_phases.append(phase)
	var moved := p - _last_position
	_max_jump = maxf(_max_jump, moved.length())
	var heading := _follower.global_basis.z
	if Vector2(moved.x, moved.z).length() > 0.005:
		_max_sideways = maxf(_max_sideways, absf(rad_to_deg(Vector2(heading.x, heading.z).angle_to(Vector2(moved.x, moved.z)))))
	_max_lift = maxf(_max_lift, p.y - _ground(p))
	_below_ground = maxf(_below_ground, _ground(p) - p.y)
	_min_x = minf(_min_x, p.x)
	if _trace:
		print("   %6.2f  x %.2f y %.3f z %.2f  %-20s jugador %.2f  %s" % [Time.get_ticks_msec() / 1000.0, p.x, p.y, p.z, phase,
			_player.global_position.x, "salta" if bool(_follower.get(&"IsLedgeJumping")) else ""])
	_last_position = p


func _observe(count: int) -> void:
	for i in count:
		await process_frame
		_watch()


func _expect_jump_phases(animated: bool) -> void:
	if not animated:
		return
	var expected := ["jump_up/Start", "jump_up/Loop", "jump_down/Start", "jump_down/Loop", "jump_down/End"]
	var at := _phases.find(expected[0])
	_check(at >= 0 and _phases.slice(at, at + expected.size()) == expected, "fases del salto en orden (vistas: %s)" % [_phases])


func _run() -> void:
	var args := OS.get_cmdline_user_args()
	_trace = "--trace" in args
	var partida := root.get_node(^"Partida")
	var uids: Array = [str(partida.call(&"GetFollower"))]
	if "--uid" in args:
		var wanted: String = args[args.find("--uid") + 1]
		uids = [wanted]
		if wanted == "all":
			uids.clear()
			for entry in partida.call(&"GetPartySummary"):
				uids.append(str(entry.get("uid", "")))
	await _open_world()
	_label = "jugador"
	partida.call(&"SetFollower", "")
	await _test_player()
	for uid in uids:
		if uid == "":
			continue
		partida.call(&"SetFollower", uid)
		var limit := Time.get_ticks_msec() + LOAD_LIMIT_MS
		while Time.get_ticks_msec() < limit:
			await process_frame
			if str(_follower.get(&"FollowerUid")) == uid and bool(_follower.get(&"IsActive")) and not bool(_follower.get(&"IsSummoning")):
				break
		_label = uid
		_check(bool(_follower.get(&"IsActive")), "el seguidor está fuera")
		await _test_follower()
	print("Saltos de desnivel: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)


func _test_player() -> void:
	# Un paso hacia abajo desde el borde: salta el desnivel y cae dos casillas más allá.
	await _frames(40)
	await _place_player(EDGE)
	var start_y := _player.global_position.y
	var seen := {"top": 0.0, "frames": 0, "camera_up": 0.0, "last": INF, "sprite_jump": 0.0, "last_sprite": NAN}
	var rest_height := _sprite.global_position.y - start_y
	await _step(&"move_down", func():
		if bool(_player.get(&"IsLedgeJumping")):
			seen.frames += 1
		var height := _sprite.global_position.y - rest_height - start_y
		seen.top = maxf(seen.top, height)
		if not is_nan(seen.last_sprite):
			seen.sprite_jump = maxf(seen.sprite_jump, absf(height - seen.last_sprite))
		seen.last_sprite = height
		var camera_y := (_player.call(&"GetVisualPosition") as Vector3).y
		seen.camera_up = maxf(seen.camera_up, camera_y - seen.last)
		seen.last = camera_y)
	await _frames(3)
	_check(_jumps == 1 and _landings == 1, "salta y aterriza una vez (%d, %d)" % [_jumps, _landings])
	_check(_player.global_position.is_equal_approx(Vector3(EDGE - JUMP, start_y - DROP, ROW)), "cae a dos casillas (%s)" % _player.global_position)
	_check(absf(seen.top - float(_player.get(&"LedgeJumpApex"))) < 0.03, "sube %.2f m" % seen.top)
	_check(absi(seen.frames - 30) <= 2, "dura %d fotogramas" % seen.frames)
	_check(seen.camera_up < 0.001, "la cámara baja sin botar (%.3f)" % seen.camera_up)
	_check(seen.sprite_jump < 0.13, "el sprite no da saltos entre fotogramas (%.3f)" % seen.sprite_jump)
	_check(absf(_sprite.global_position.y - rest_height - _player.global_position.y) < 0.001, "el sprite acaba apoyado")
	_check(str(_sprite.get(&"animation")).begins_with("idle_"), "acaba en reposo (%s)" % _sprite.get(&"animation"))

	# Hacia arriba no se pasa, y se queda quieto (ni un temblor).
	_blocked = 0
	var foot := _player.global_position
	var moved := 0.0
	Input.action_press(&"move_up")
	for i in 40:
		await process_frame
		moved = maxf(moved, _player.global_position.distance_to(foot))
	Input.action_release(&"move_up")
	_check(moved == 0.0 and _blocked > 0, "hacia arriba no se pasa (se movió %.3f m, %d avisos)" % [moved, _blocked])

	# Recién caído, y también pegado a la cara del desnivel: no se traba al ir a los lados ni al alejarse.
	for x: float in [EDGE - JUMP, EDGE - 1.0]:
		for action: StringName in [&"move_left", &"move_right", &"move_down"]:
			await _place_player(x)
			var from := _player.global_position
			await _step(action)
			_check(absf(_player.global_position.distance_to(from) - 1.0) < 0.001, "desde x %.0f, %s avanza una casilla (%s)" % [x, action, _player.global_position])
	var side_wall := _wall(Vector3(EDGE - 1.0, 9.8, ROW + 1.0), Vector3(0.6, 1.2, 0.6))
	var toward := &"move_right" if (_player.call(&"ScreenRightDirection") as Vector3).z > 0.0 else &"move_left"
	await _place_player(EDGE - 1.0)
	Input.action_press(toward)
	await _frames(20)
	Input.action_release(toward)
	_check(_blocked > 0 and absf(_player.global_position.z - ROW) < 0.001, "al pie, un obstáculo sí lo frena")
	side_wall.queue_free()

	# Con la tecla mantenida, corriendo: salta y sigue sin pararse.
	await _place_player(EDGE + 2.0)
	Input.action_press(&"run")
	Input.action_press(&"move_down")
	var idle_frames := 0
	for i in 100:
		await process_frame
		if _jumps > 0 and not bool(_player.get(&"IsStepping")):
			idle_frames += 1
	Input.action_release(&"move_down")
	Input.action_release(&"run")
	_check(_jumps == 1 and _player.global_position.x < EDGE - JUMP - 2.0, "corriendo salta y sigue (x %.2f)" % _player.global_position.x)
	_check(idle_frames == 0, "sin parones al aterrizar (%d)" % idle_frames)

	# Algo donde caería: no salta y avisa como en un paso bloqueado.
	var wall := _wall(Vector3(EDGE - JUMP, 9.8, ROW), Vector3(0.6, 1.2, 0.6))
	await _place_player(EDGE)
	Input.action_press(&"move_down")
	await _frames(20)
	Input.action_release(&"move_down")
	_check(_jumps == 0 and _blocked > 0 and absf(_player.global_position.x - EDGE) < 0.001, "con un obstáculo donde caería no salta (%d saltos, %d avisos)" % [_jumps, _blocked])
	wall.queue_free()

	# A lo largo del borde y apagado: camina.
	await _place_player(EDGE)
	_player.set(&"LedgeJumpEnabled", false)
	await _step(&"move_down")
	_check(_jumps == 0 and absf(_player.global_position.x - EDGE) < 0.001, "con LedgeJumpEnabled apagado no se pasa")
	_player.set(&"LedgeJumpEnabled", true)
	await _place_player(EDGE)
	await _step(&"move_right")
	_check(_jumps == 0, "a lo largo del borde camina")


func _place_player(x: float) -> void:
	while bool(_player.get(&"IsStepping")):
		await process_frame
	_player.global_position = _player.call(&"GroundPosition", Vector3(x, 10.0, ROW), true)
	_player.call(&"SetFacing", &"down")
	_player.call(&"ResetVisualInterpolation")
	await _frames(10)
	_jumps = 0
	_landings = 0
	_blocked = 0


func _test_follower() -> void:
	var rest := int(_follower.get(&"RestCellsBehind"))
	var animated := bool(_view.call(&"HasAction", "jump_up"))
	_find_tail()
	print(_label, ": reposo ", rest, ", con animaciones de salto: ", animated)

	# 1) Salto desde parado. Espera arriba; con el siguiente paso va al borde y salta.
	await _place(EDGE)
	_watch_reset()
	var before := _follower.global_position
	await _step(&"move_down", _watch)
	await _observe(90)
	_check(_jumps == 1, "el jugador salta")
	_check(_follower.global_position.distance_to(before) < 0.01 and _follower_jumps == 0, "espera arriba mientras el jugador no anda")
	_check(bool(_follower.get(&"IsWaitingOnLedge")), "IsWaitingOnLedge")
	_check(str(_follower.get(&"CurrentAction")) == "wait", "espera con wait")
	_watch_reset()
	await _step(&"move_down", _watch)
	if rest > 1:
		await _observe(80)
		_check(_follower_jumps == 0 and absf(_follower.global_position.x - EDGE) < 0.01, "va al borde y espera a tener sitio (x %.2f)" % _follower.global_position.x)
		for i in rest - 1:
			await _step(&"move_down", _watch)
	await _observe(150)
	_check(_follower_jumps == 1 and _follower_landings == 1, "salta una vez (%d, %d)" % [_follower_jumps, _follower_landings])
	_check(absf(_follower_landing.x - (EDGE - JUMP)) < 0.01, "cae a dos casillas (x %.2f)" % _follower_landing.x)
	_check(_tail_depth() < 0.05, "la cola no se mete en el terreno (%.2f m)" % _tail_depth())
	_expect_jump_phases(animated)
	_check(absf(_follower.global_position.y - _ground(_follower.global_position)) < 0.001, "acaba apoyado en el suelo")
	_check(_max_lift > 0.6, "se despega del suelo (%.2f m)" % _max_lift)
	_check(_below_ground < 0.02, "no atraviesa el terreno (%.3f)" % _below_ground)
	_check(_max_jump < 0.15, "sin saltos de posición (%.3f m en un fotograma)" % _max_jump)
	_check(_max_sideways < 3.0, "nunca se desliza de lado (%.1f°)" % _max_sideways)
	_check(absf(_flat_gap() - rest) < 0.25, "queda a su distancia de reposo (%.2f)" % _flat_gap())
	_check(str(_follower.get(&"CurrentAction")) == "wait", "vuelve a wait (%s)" % _follower.get(&"CurrentAction"))

	# 2) Corriendo sin soltar la tecla.
	await _place(EDGE + 4.0)
	_watch_reset()
	Input.action_press(&"run")
	Input.action_press(&"move_down")
	var closest := INF
	for i in 300:
		await process_frame
		_watch()
		closest = minf(closest, _flat_gap())
	var walk := float(_follower.get(&"WalkCellsBehind"))
	_check(_follower_jumps == 1, "corriendo también salta (%d)" % _follower_jumps)
	_check(absf(float(_follower.get(&"CurrentCellsBehind")) - walk) < 0.2, "y vuelve a su distancia de caminar (%.2f de %.1f)" % [_follower.get(&"CurrentCellsBehind"), walk])
	Input.action_release(&"move_down")
	Input.action_release(&"run")
	_expect_jump_phases(animated)
	_check(closest > rest - 0.1, "no alcanza al jugador (mínimo %.2f)" % closest)
	_check(_tail_depth() < 0.05, "corriendo, la cola no se mete en el terreno (%.2f m)" % _tail_depth())
	_check(_max_jump < 0.2, "corriendo, sin saltos de posición (%.3f)" % _max_jump)
	_check(_max_sideways < 3.0, "corriendo, nunca de lado (%.1f°)" % _max_sideways)
	await _frames(40)

	# 3) El jugador camina por el borde y salta: el Pokémon llega de lado, se gira en el borde y salta hacia delante.
	await _place(EDGE, ROW - 4.0, &"right" if (_player.call(&"ScreenRightDirection") as Vector3).z > 0.0 else &"left")
	var along := &"move_right" if (_player.call(&"ScreenRightDirection") as Vector3).z > 0.0 else &"move_left"
	for i in 4:
		await _step(along)
	await _step(&"move_down")
	_watch_reset()
	for i in rest + 2:
		await _step(&"move_down", _watch)
	await _observe(150)
	_check(_follower_jumps == 1, "desde el borde, tras una esquina, salta (%d)" % _follower_jumps)
	_expect_jump_phases(animated)
	_check(absf(_flat_gap() - rest) < 0.35, "tras la esquina queda a su distancia (%.2f)" % _flat_gap())

	# 4) Teletransporte a mitad del salto: se recoloca sin quedarse en el aire.
	await _place(EDGE)
	Input.action_press(&"move_down")
	for i in 300:
		await process_frame
		if bool(_follower.get(&"IsLedgeJumping")):
			break
	Input.action_release(&"move_down")
	_check(bool(_follower.get(&"IsLedgeJumping")), "está saltando")
	_check(not bool(_follower.call(&"TryInteract")), "en el aire no se le puede hablar")
	await _place(EDGE + 4.0)
	_check(not bool(_follower.get(&"IsLedgeJumping")) and absf(_follower.global_position.y - _ground(_follower.global_position)) < 0.001,
		"un teletransporte corta el salto")

	# 5) Aparece con el desnivel entre los dos (teletransporte): lo baja con el mismo salto.
	if rest == int(JUMP):
		await _place(EDGE - JUMP)
		_check(absf(_follower.global_position.x - EDGE) < 0.01, "queda arriba, en el borde (x %.2f)" % _follower.global_position.x)
		for i in rest + 1:
			await _step(&"move_down")
		await _frames(120)
		_check(_follower_jumps == 1 and absf(_follower_landing.x - (EDGE - JUMP)) < 0.01, "y salta dos casillas (%d saltos, x %.2f)" % [_follower_jumps, _follower_landing.x])

	# 6) Paso estrecho al pie: si no cabe, vuelve a su Poké Ball y sale más adelante; si cabe, salta.
	var walls := [_wall(Vector3(EDGE - 2.5, 9.5, ROW - 1.0), Vector3(3.0, 2.5, 0.7)), _wall(Vector3(EDGE - 2.5, 9.5, ROW + 1.0), Vector3(3.0, 2.5, 0.7))]
	await _place(EDGE)
	var stored := false
	Input.action_press(&"move_down")
	for i in 260:
		await process_frame
		stored = stored or bool(_follower.get(&"IsStoredForSpace"))
		if stored and _follower_jumps > 0:
			break
	Input.action_release(&"move_down")
	_check(stored != (_follower_jumps > 0), "paso estrecho: o salta o vuelve a su Poké Ball (saltos %d, guardado %s)" % [_follower_jumps, stored])
	await _frames(200)
	_check(bool(_follower.get(&"IsActive")) and _follower.global_position.x < EDGE - 3.0, "al otro lado está fuera, con el jugador (x %.2f)" % _follower.global_position.x)
	print("  paso estrecho: ", "guardado y fuera otra vez" if stored else "salta")
	for w in walls:
		w.queue_free()
