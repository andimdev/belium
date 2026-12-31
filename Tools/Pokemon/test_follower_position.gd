extends SceneTree
## Prueba de la posición y la mirada del seguidor (Docs/pokemon_3d.md, «Posición y mirada del seguidor»; reglas de Andi, 29-12-2026):
##   GODOT --headless --fixed-fps 60 --path . -s res://Tools/Pokemon/test_follower_position.gd [-- --part 0/8] [--only pm0445_flying] [--trace]
## 1. Si Cynthia queda cerca o encima y pasa 1 s quieta, se aparta a su distancia. 2. Si ella da media vuelta, espera 1 s y luego la sigue por la
## ruta nueva. 3. En cada fotograma en que se mueve, mira hacia donde se mueve: compara su giro con su desplazamiento real.
## 4. Los que pueden volar, además: lo mismo al despegar y al posarse, y echando a andar en ese instante o al salir de la Poké Ball.
## [--zones]: en su lugar, cruza de Hojaverde a Ruta 201 y vuelve en el mapa principal.
## Con --fixed-fps el tiempo es simulado y sale siempre igual. Trabaja con una copia de la partida, que borra.

const Party := preload("res://Tools/Pokemon/flight_party.gd")
const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
const KEYS := ["pm0398_51_flying", "pm0398_flying", "pm0006_flying", "pm0006_51_flying", "pm0006_52_flying", "pm0445_flying", "pm0387", "pm0398_51", "pm0006_52", "pm0445", "pm0376_flying", "pm0350", "pm0445_52", "pm0399", "pm0400", "pm0401", "pm0401_female", "pm0402", "pm0402_female", "pm0402_flying", "pm0403", "pm0404", "pm0405", "pm0147", "pm0148", "pm0149", "pm0149_flying", "pm0149_51", "pm0150", "pm0150_flying", "pm0150_51", "pm0150_51_flying", "pm0150_52"]
const MOVES := [&"move_right", &"move_left", &"move_up", &"move_down"]
const DELTA := 1.0 / 60.0
const LOOK_LIMIT := 30.0	# grados entre la mirada y el desplazamiento
const TURN_FRAMES := 25	# al darse la vuelta junto a una pared, las esquinas de su caja pueden rozarla lo que dura el giro (0,4 s)
const EDGE := 46.0	# última casilla de arriba del desnivel (test_ledge_jump.gd)

var _ok := 0
var _fail := 0
var _label := ""
var _trace := false
var _world: Node3D
var _player: Node3D
var _follower: Node3D
var _last := Vector3.ZERO
# Mirada: desde _reset_look().
var _worst := 0.0
var _bad := 0
var _streak := 0
var _longest := 0
var _moving := 0
var _all := [0.0, 0, 0, 0]	# lo peor, fotogramas mal, racha más larga, fotogramas en movimiento
var _travel := Vector3.ZERO
var _fastest := 0.0
var _summoning_too := false	# mide la mirada también mientras sale de la Poké Ball


func _initialize() -> void:
	_run.call_deferred(OS.get_cmdline_user_args())
	create_timer(3600.0).timeout.connect(func():
		print("Posición: tiempo agotado")
		quit(2))


func _arg(args: PackedStringArray, key: String, fallback: String) -> String:
	return args[args.find(key) + 1] if key in args else fallback


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA [%s]: %s" % [_label, what])


func _run(args: PackedStringArray) -> void:
	_trace = "--trace" in args
	var part := _arg(args, "--part", "0/1").split("/")
	var keys: Array = Array(_arg(args, "--only", "").split(",")) if "--only" in args else KEYS
	var mine := []
	for i in keys.size():
		if i % int(part[1]) == int(part[0]):
			mine.append(keys[i])
	var partida := root.get_node(^"Partida")
	var real_dir := str(partida.call(&"GetSaveDirectory"))
	var folder := "user://_test_position_%d" % OS.get_process_id()
	for key: String in mine:
		_label = key
		var error: String = Party.make(partida, folder, [key.trim_suffix("_flying")])
		_check(error.is_empty(), "copia de la partida (%s)" % error)
		partida.call(&"SetSpeciesFlying", Party.species_of(key), key.ends_with("_flying"))
		_all = [0.0, 0, 0, 0]
		var tests: Array[Callable] = [_test_near, _test_blocked, _test_turn_back, _test_corners, _test_fuzz, _test_ledge]
		if key.ends_with("_flying"):
			tests.append_array([_test_flight_change, _test_out_flying])
		if "--zones" in args:
			tests = [_test_zones]
		for test: Callable in tests:
			if test == _test_zones:
				await _open_map()
			else:
				await _open_world(test == _test_ledge)
			await test.call()
			_close_world()
			await process_frame
		print("%s: mirada a %.0f° como mucho, %d de %d fotogramas a más de %.0f°, racha más larga %.2f s" % [
			key, _all[0], _all[1], _all[3], LOOK_LIMIT, _all[2] * DELTA])
		Party.restore(partida, folder, real_dir)
	print("Posición y mirada: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)


func _open_world(real_terrain: bool) -> void:
	_world = Node3D.new()
	root.add_child(_world)
	var camera := Camera3D.new()
	_world.add_child(camera)
	camera.position = Vector3(0, 8, 8)
	camera.look_at(Vector3.ZERO)
	_player = (load(PLAYER_SCENE) as PackedScene).instantiate() as Node3D
	if real_terrain:
		var terrain := ClassDB.instantiate(&"Terrain3D") as Node3D
		terrain.name = "Terrain"
		terrain.set(&"data_directory", "res://Maps/map_001_3d_data")
		terrain.set(&"collision_mode", 4)
		_world.add_child(terrain)
		camera.position = Vector3(EDGE - 10.0, 19.0, 0)
		camera.look_at(Vector3(EDGE, 10.5, 0))
		terrain.call(&"set_camera", camera)
		_player.position = Vector3(EDGE + 8.0, 10.5, 0)
		_player.set(&"TerrainPath", NodePath("../Terrain"))
	_world.add_child(_player)
	await process_frame
	_follower = _player.get_node(^"PokemonFollower") as Node3D
	var limit := Time.get_ticks_msec() + 30000	# el modelo carga en tiempo real, no simulado
	while Time.get_ticks_msec() < limit and (not bool(_follower.get(&"IsActive")) or bool(_follower.get(&"IsSummoning"))):
		await process_frame
	_check(bool(_follower.get(&"IsActive")), "sale de la Poké Ball")
	_last = _follower.global_position
	_reset_look()


func _close_world() -> void:
	for action in MOVES + [&"run"]:
		Input.action_release(action)
	_world.free()


func _wall(at: Vector3, size: Vector3) -> Node:
	var body := StaticBody3D.new()
	var shape := CollisionShape3D.new()
	shape.shape = BoxShape3D.new()
	(shape.shape as BoxShape3D).size = size
	body.add_child(shape)
	body.position = at + Vector3.UP * (size.y * 0.5)
	_world.add_child(body)
	return body


# ---------------------------------------------------------------- fotograma a fotograma

func _reset_look() -> void:
	_worst = 0.0
	_bad = 0
	_streak = 0
	_longest = 0
	_moving = 0
	_travel = Vector3.ZERO
	_fastest = 0.0


func _tick() -> void:
	await process_frame
	var moved := _follower.global_position - _last
	_last = _follower.global_position
	moved.y = 0.0
	var shown := bool(_follower.get(&"IsActive")) and not bool(_follower.get(&"IsStoredForSpace")) and not bool(_follower.get(&"IsRecalling")) \
			and (_summoning_too or not bool(_follower.get(&"IsSummoning")))
	if not shown or bool(_follower.get(&"IsLedgeJumping")):
		_streak = 0
		return
	_travel += moved
	_fastest = maxf(_fastest, moved.length() / DELTA)
	if moved.length() < 0.004:
		_streak = 0
		return
	_moving += 1
	var off := absf(rad_to_deg(wrapf(atan2(moved.x, moved.z) - _follower.rotation.y, -PI, PI)))
	_worst = maxf(_worst, off)
	if off > LOOK_LIMIT:
		_bad += 1
		_streak += 1
		_longest = maxi(_longest, _streak)
		if _trace:
			print("    %.0f° en %s, mira a %.0f°" % [off, _follower.global_position, rad_to_deg(_follower.rotation.y)])
	else:
		_streak = 0


func _look(what: String) -> void:
	_check(_bad == 0, "%s: mira a %.0f° de donde va (%d de %d fotogramas mal, racha de %.2f s)" % [what, _worst, _bad, _moving, _longest * DELTA])
	_all = [maxf(_all[0], _worst), _all[1] + _bad, maxi(_all[2], _longest), _all[3] + _moving]
	_reset_look()


func _still(frames: int) -> void:
	for n in frames:
		await _tick()


func _hold(action: StringName, frames: int) -> void:
	Input.action_press(action)
	for n in frames:
		await _tick()
	Input.action_release(action)


## Pasos contados; al volver, Cynthia ya está parada en su casilla (o encadena con el siguiente si no se espera).
func _steps(action: StringName, count: int, finish := true) -> void:
	var done := [0]
	var on_step := func(_a, _b, _c): done[0] += 1
	_player.connect(&"GridStepStarted", on_step)
	Input.action_press(action)
	for n in 600:
		if done[0] >= count:
			break
		await _tick()
	Input.action_release(action)
	_player.disconnect(&"GridStepStarted", on_step)
	while finish and bool(_player.get(&"IsStepping")):
		await _tick()


func _offset() -> Vector3:
	var d := _follower.global_position - _player.global_position
	d.y = 0.0
	return d


## Distancia por la cuadrícula, en casillas.
func _cells() -> float:
	var d := _offset()
	return absf(d.x) + absf(d.z)


func _rest() -> float:
	return float(_follower.get(&"RestCellsBehind"))


func _faces_player() -> float:
	var d := -_offset()
	return absf(rad_to_deg(wrapf(atan2(d.x, d.z) - _follower.rotation.y, -PI, PI)))


## Fotogramas hasta que echa a andar, girando o avanzando (o -1).
func _until_moves(limit: int) -> int:
	for n in limit:
		var before := _follower.global_transform
		await _tick()
		if before.origin.distance_to(_follower.global_position) > 0.003 or before.basis.z.angle_to(_follower.global_basis.z) > 0.01:
			return n + 1
	return -1


# ---------------------------------------------------------------- 1. cerca o encima

## Tecla hacia el Pokémon.
func _toward() -> StringName:
	return &"move_left" if _offset().x < 0.0 else &"move_right"


func _test_near() -> void:
	await _steps(&"move_right", 7)
	await _still(150)
	_check(absf(_cells() - _rest()) < 0.1, "en reposo está a %.2f casillas" % _cells())
	for count in [1, 2]:
		var what := "%d paso(s) hacia él" % count
		await _steps(_toward(), count)
		var start := _follower.global_position
		var near := _cells()
		var side := signf(_offset().x) if absf(_offset().x) > 0.3 else 0.0
		var wait := await _until_moves(240)
		_check(wait > 0 and absf(wait * DELTA - 1.0) < 0.12, "%s: se aparta al segundo (%.2f s, estaba a %.1f)" % [what, wait * DELTA, near])
		var closest := INF
		for n in 240:
			await _tick()
			closest = minf(closest, _offset().length())
		_check(closest > minf(start.distance_to(_player.global_position), 0.9) - 0.06, "%s: no cruza por encima de ella (a %.2f)" % [what, closest])
		_check(absf(_cells() - _rest()) < 0.12, "%s: queda a su distancia (%.2f de %.0f)" % [what, _cells(), _rest()])
		_check(side == 0.0 or signf(_offset().x) == side, "%s: por el lado en el que estaba" % what)
		_check(_faces_player() < 5.0, "%s: acaba mirándola (%.0f°)" % [what, _faces_player()])
		_check(str(_follower.get(&"CurrentAction")) in ["wait", "idle_1", "idle_2"], "%s: acaba en reposo" % what)
		var settled := _follower.global_position
		await _still(240)
		_check(settled.distance_to(_follower.global_position) < 0.01, "%s: y ahí se queda" % what)
	_look("al apartarse")
	# Un toque de giro ni reinicia ni dispara la cuenta; un paso sí la reinicia.
	await _steps(_toward(), 1)
	await _still(25)
	var cell := _player.global_position
	var back := &"move_right" if _player.get(&"FacingDirection") == &"left" else &"move_left"
	Input.action_press(back)
	await _tick()
	Input.action_release(back)
	var after_tap := await _until_moves(240)
	_check(absf((after_tap + 26) * DELTA - 1.0) < 0.15, "un toque de giro no cambia la cuenta (%.2f s)" % ((after_tap + 26) * DELTA))
	_check(cell.distance_to(_player.global_position) < 0.01, "el toque no la mueve")
	await _still(240)
	await _steps(_toward(), 1)
	await _still(35)
	await _steps(_toward(), 1)
	var after_step := await _until_moves(240)
	var enough := after_step < 0 and _cells() > _rest() - 0.4	# los que descansan a una casilla: con el segundo paso ya lo ha dejado atrás
	_check(enough or absf(after_step * DELTA - 1.0) < 0.12, "un paso reinicia la cuenta (%.2f s)" % (after_step * DELTA))
	await _still(240)
	# Con el control bloqueado (menú, diálogo) la cuenta se para.
	await _steps(_toward(), 1)
	root.get_node(^"ControlJugador").call(&"SetLocked", &"test_position", true)
	_check(await _until_moves(150) < 0, "con un menú abierto no se aparta")
	root.get_node(^"ControlJugador").call(&"SetLocked", &"test_position", false)
	var after_menu := await _until_moves(150)
	_check(after_menu > 0 and after_menu * DELTA < 1.15, "al cerrarlo, sí (%.2f s)" % (after_menu * DELTA))
	await _still(200)
	# Interrumpirlo a mitad: la sigue como siempre.
	await _steps(_toward(), 1)
	await _until_moves(150)
	await _still(6)
	await _hold(&"move_up", 150)
	await _still(150)
	_check(absf(_cells() - _rest()) < 0.12, "interrumpido, acaba a su distancia (%.2f)" % _cells())
	_look("al interrumpirlo")


# ---------------------------------------------------------------- 1. sin sitio

func _test_blocked() -> void:
	await _steps(&"move_right", 7)
	await _still(150)
	var body: AABB = _follower.get(&"_bodyBox")
	var tail := maxf(-body.position.z, body.end.z)
	var half := maxf(-body.position.x, body.end.x)
	# Pared justo detrás de él: tiene que ir a otro lado.
	var back := _follower.global_position.x - tail - 0.3
	var behind := _wall(Vector3(back - 1.0, 0, 0), Vector3(2.0, 3.0, 40.0))
	await _still(20)
	await _steps(&"move_left", 1)
	var overlap := 0
	for n in 420:
		await _tick()
		if not bool(_follower.get(&"IsStoredForSpace")) and not bool(_follower.call(&"IsBodyClearNow")):
			overlap += 1
	var stored := bool(_follower.get(&"IsStoredForSpace"))
	_check(overlap <= TURN_FRAMES, "pared detrás: no se mete en ella (%d fotogramas)" % overlap)
	if not stored and bool(_follower.get(&"IsSummoning")):
		await _still(120)
	_check(stored or _cells() > _rest() - 0.4, "pared detrás: encuentra otro lado (%.2f de %.0f%s)" % [_cells(), _rest(), ", guardado" if stored else ""])
	_look("con una pared detrás")
	behind.free()
	# Sin sitio a ningún lado: a la Poké Ball, y sale cuando ella se va.
	await _hold(&"move_right", 200)
	await _still(200)
	var p := _player.global_position
	_wall(Vector3(p.x - _rest() - tail - 1.3, 0, p.z), Vector3(2.0, 3.0, 60.0))
	for side in [-1.0, 1.0]:
		_wall(Vector3(p.x - 5.0, 0, p.z + side * (half + 1.15)), Vector3(18.0, 3.0, 2.0))
	await _still(20)
	await _steps(&"move_left", 1)
	overlap = 0
	for n in 300:
		await _tick()
		if not bool(_follower.get(&"IsStoredForSpace")) and not bool(_follower.call(&"IsBodyClearNow")):
			overlap += 1
	print("  %s sin sitio: %s, a %.2f de %.0f" % [_label, "guardado" if bool(_follower.get(&"IsStoredForSpace")) else "fuera", _cells(), _rest()])
	_check(bool(_follower.get(&"IsStoredForSpace")) or _cells() > _rest() - 1.1, "encerrado: no se acerca a ella (%.2f)" % _cells())
	_check(overlap <= TURN_FRAMES, "encerrado: no se mete en las paredes (%d fotogramas)" % overlap)
	await _hold(&"move_right", 420)
	await _still(300)
	_check(bool(_follower.get(&"IsActive")) and _cells() < _rest() + 0.2, "encerrado: después la sigue (%.2f)" % _cells())
	_look("encerrado")


# ---------------------------------------------------------------- 2. media vuelta

func _test_turn_back() -> void:
	for pace in ["andando", "corriendo"]:
		if pace == "corriendo":
			Input.action_press(&"run")
		var speed := float(_player.get(&"RunSpeed" if pace == "corriendo" else &"WalkSpeed"))
		# Sigue hacia el otro lado.
		await _hold(&"move_right", 150)
		await _steps(&"move_left", 1, false)
		var from := _follower.global_position
		_reset_look()
		Input.action_press(&"move_left")
		var farthest := 0.0
		var waited := 0
		var gone := false
		for n in 330:
			await _tick()
			farthest = maxf(farthest, _follower.global_position.x - from.x)
			if not gone and _follower.global_position.x < from.x - 0.05:
				gone = true
			if not gone:
				waited += 1
		_check(farthest < 0.75, "vuelta %s: no recorre el camino viejo (%.2f m)" % [pace, farthest])
		_check(waited * DELTA > 0.9 and gone, "vuelta %s: espera al menos 1 s (%.2f)" % [pace, waited * DELTA])
		_check(absf(_cells() - float(_follower.get(&"WalkCellsBehind"))) < 0.25 and _offset().x > 0.0,
			"vuelta %s: la sigue por detrás a su distancia (%.2f)" % [pace, _cells()])
		_check(_fastest < speed * 1.5, "vuelta %s: sin acelerones (%.1f m/s)" % [pace, _fastest])
		Input.action_release(&"move_left")
		await _still(120)
		_look("vuelta " + pace)
		# Se detiene enseguida.
		await _hold(&"move_right", 0)
		await _hold(&"move_left", 90)
		await _steps(&"move_right", 1, false)
		from = _follower.global_position
		await _steps(&"move_right", 1)
		farthest = from.x - _follower.global_position.x
		for n in 59:
			await _tick()
			farthest = maxf(farthest, from.x - _follower.global_position.x)
		_check(farthest < 0.75, "vuelta corta %s: espera (%.2f m)" % [pace, farthest])
		await _still(240)
		_check(absf(_cells() - _rest()) < 0.4 and _faces_player() < 50.0, "vuelta corta %s: arregla su posición (%.2f, %.0f°)" % [pace, _cells(), _faces_player()])
		_look("vuelta corta " + pace)
		# En U, por el carril de al lado.
		await _hold(&"move_right", 150)
		await _steps(&"move_up", 1, false)
		await _hold(&"move_left", 260)
		_check(absf(_cells() - float(_follower.get(&"WalkCellsBehind"))) < 0.6 and _offset().x > 0.0, "en U %s: la sigue (%.2f)" % [pace, _cells()])
		await _still(150)
		_check(absf(_cells() - _rest()) < 0.4, "en U %s: acaba a su distancia (%.2f)" % [pace, _cells()])
		_look("en U " + pace)
		Input.action_release(&"run")


# ---------------------------------------------------------------- 3. esquinas y zigzags

func _test_corners() -> void:
	for pace in ["andando", "corriendo"]:
		if pace == "corriendo":
			Input.action_press(&"run")
		await _hold(&"move_right", 150)
		var stopped := 0
		for turn in [&"move_up", &"move_right", &"move_down", &"move_right"]:
			Input.action_press(turn)
			for n in 110:
				var before := _follower.global_position
				await _tick()
				if before.distance_to(_follower.global_position) < 0.002:
					stopped += 1
			Input.action_release(turn)
		_check(stopped <= 4, "esquinas %s: las sigue sin esperar (%d fotogramas parado)" % [pace, stopped])
		_look("esquinas " + pace)
		for n in 6:
			await _steps(&"move_up" if n % 2 == 0 else &"move_right", 1, false)
		await _hold(&"move_right", 150)
		_look("zigzag " + pace)
		for count in [1, 2, 3]:
			await _steps(&"move_up", count, false)
			await _steps(&"move_right", 1)
			await _still(80)
			await _steps(&"move_down", 1, false)
			await _hold(&"move_right", 100)
			await _still(10)
		_look("parar y arrancar " + pace)
		Input.action_release(&"run")
		await _still(90)
	# Alternar andar y correr a mitad de las esquinas.
	for n in 10:
		if n % 2 == 0:
			Input.action_press(&"run")
		else:
			Input.action_release(&"run")
		await _hold([&"move_right", &"move_up", &"move_right", &"move_down"][n % 4], 35 + n * 5)
	Input.action_release(&"run")
	await _still(120)
	_look("alternando el paso")


## Paseo al azar, siempre el mismo: aquí salen los casos que nadie piensa.
func _test_fuzz() -> void:
	var random := RandomNumberGenerator.new()
	random.seed = 29122026
	var jump := 0.0
	for n in 110:
		if random.randf() < 0.3:
			if Input.is_action_pressed(&"run"):
				Input.action_release(&"run")
			else:
				Input.action_press(&"run")
		var action: StringName = MOVES[random.randi() % 4]
		if random.randf() < 0.25:
			await _still(random.randi_range(2, 100))
		var before := _fastest
		await _hold(action, random.randi_range(2, 60))
		jump = maxf(jump, maxf(before, _fastest))
	Input.action_release(&"run")
	_check(jump < 8.5, "al azar: sin saltos de posición (%.1f m/s)" % jump)
	await _still(300)
	_check(_cells() > _rest() - 0.4 and _cells() < _rest() + 2.1, "al azar: acaba a su distancia (%.2f de %.0f)" % [_cells(), _rest()])
	_look("al azar")


## Bajar el desnivel de Ruta 201 y seguir: con giro antes y después.
func _test_ledge() -> void:
	await _still(60)
	await _steps(&"move_up", 1)
	await _hold(&"move_down", 330)	# la cámara no cuenta aquí: abajo es la acción que toque
	for action in [&"move_left", &"move_up", &"move_left", &"move_down"]:
		await _hold(action, 130)
	await _still(200)
	_look("en el terreno real")
	_check(bool(_follower.get(&"IsActive")), "en el terreno real: sigue a la vista")


# ---------------------------------------------------------------- 4. despegar, posarse, Poké Ball y zonas

## Ruge, pregunta y empieza a cambiar. Deja a Cynthia libre: termina en el fotograma en que recupera el control.
func _change_flight(what: String) -> void:
	var to_flight := not bool(_follower.get(&"IsFlying"))
	var asked := [false]
	var on_question := func(_name, _fly): asked[0] = true
	var done := [false]
	var on_changed := func(_flying): done[0] = true
	_follower.connect(&"FlightQuestionRequested", on_question)
	_follower.connect(&"FlightChanged", on_changed)
	await _still(1)
	var facing := {&"move_right": &"right", &"move_left": &"left", &"move_up": &"up", &"move_down": &"down"}
	for action: StringName in facing:	# se vuelve hacia él
		_player.call(&"SetFacing", facing[action])
		if (_player.call(&"GetFacingVector") as Vector3).dot(_offset()) > 0.3:
			break
	await _still(3)
	_check(bool(_follower.call(&"TryInteract")), "%s: atiende la tecla" % what)
	var at := _follower.global_position
	for n in 900:
		if asked[0]:
			break
		await _tick()
	_check(asked[0], "%s: pregunta" % what)
	await _still(150)
	_check(at.distance_to(_follower.global_position) < 0.001, "%s: no se aparta con la pregunta abierta" % what)
	_check(bool(_follower.call(&"AnswerFlightQuestion", true)), "%s: empieza" % what)
	for n in 600:
		if done[0]:
			break
		await _tick()
	_check(done[0] and bool(_follower.get(&"IsFlying")) == to_flight, "%s: termina" % what)
	_check(at.distance_to(_follower.global_position) < 0.001, "%s: no se aparta a mitad del salto" % what)
	_follower.disconnect(&"FlightQuestionRequested", on_question)
	_follower.disconnect(&"FlightChanged", on_changed)


func _test_flight_change() -> void:
	await _steps(&"move_right", 7)
	await _still(150)
	await _change_flight("a tierra")
	await _hold(&"move_right", 120)
	await _still(150)
	# Cynthia quieta: desde el reposo, y después de acercarse un paso y hablarle enseguida.
	for title: String in ["despegar", "posarse", "despegar de cerca", "posarse de cerca"]:
		var what := title
		if title.ends_with("cerca") and _rest() > 1.5:	# el que va a una casilla quedaría debajo de Cynthia, y ahí no se le puede hablar
			await _steps(_toward(), 1)
		var before := _rest()
		await _change_flight(what)
		var near := _cells()
		if near < _rest() - 0.35:
			var wait := await _until_moves(240)
			_check(absf(wait * DELTA - 1.0) < 0.12, "%s: se aparta al segundo (%.2f s; a %.1f de %.0f)" % [what, wait * DELTA, near, _rest()])
		else:
			_check(await _until_moves(200) < 0, "%s: cabe donde está y no se mueve (a %.1f de %.0f)" % [what, near, _rest()])
		await _still(240)
		_check(_cells() > _rest() - 0.12, "%s: queda a su distancia (%.2f de %.0f)" % [what, _cells(), _rest()])
		_check(_faces_player() < 5.0, "%s: acaba mirándola (%.0f°)" % [what, _faces_player()])
		var settled := _follower.global_position
		await _still(200)
		_check(settled.distance_to(_follower.global_position) < 0.01, "%s: y ahí se queda" % what)
		print("  %s %s: reposo de %.0f a %.0f casillas, estaba a %.1f y queda a %.2f" % [_label, what, before, _rest(), near, _cells()])
		_look(what)
	# Echa a andar en cuanto queda libre, en las cuatro direcciones.
	for action: StringName in MOVES:
		for what in ["despegar", "posarse"]:
			var title := "%s y andar (%s)" % [what, action]
			await _change_flight(title)
			await _hold(action, 150)
			await _still(200)
			_check(_cells() > _rest() - 0.4, "%s: acaba a su distancia (%.2f de %.0f)" % [title, _cells(), _rest()])
			_look(title)
	await _change_flight("al aire")


## Sale de la Poké Ball ya volando con Cynthia andando desde el primer fotograma.
func _test_out_flying() -> void:
	var partida := root.get_node(^"Partida")
	_summoning_too = true
	for action: StringName in MOVES:
		partida.call(&"SetFollower", "")
		for n in 600:
			await _tick()
			if not bool(_follower.get(&"IsActive")):
				break
		partida.call(&"SetFollower", "test0000")
		var limit := Time.get_ticks_msec() + 30000
		while Time.get_ticks_msec() < limit and not bool(_follower.get(&"IsActive")):
			await process_frame
		_last = _follower.global_position
		_reset_look()
		await _hold(action, 240)
		_check(bool(_follower.get(&"IsFlying")) and bool(_follower.get(&"IsActive")), "sale volando (%s)" % action)
		await _still(200)
		_look("al salir de la Poké Ball (%s)" % action)
	_summoning_too = false


func _open_map() -> void:
	_world = (load(MAP) as PackedScene).instantiate() as Node3D
	root.add_child(_world)
	current_scene = _world
	_player = _world.get_node(^"World/Player3D") as Node3D
	_follower = _player.get_node(^"PokemonFollower") as Node3D
	await _still_free(60)


func _still_free(frames: int) -> void:
	for n in frames:
		await process_frame


func _place_on_map(x: float, z: float) -> void:
	while bool(_player.get(&"IsStepping")):
		await process_frame
	var p := _player.global_position
	p.x += roundf(x - p.x)
	p.z += roundf(z - p.z)
	_player.global_position = _player.call(&"GroundPosition", p, true)
	_player.call(&"ResetVisualInterpolation")
	await _still_free(5)
	var limit := Time.get_ticks_msec() + 30000
	while Time.get_ticks_msec() < limit and (not bool(_follower.get(&"IsActive")) or bool(_follower.get(&"IsSummoning"))):
		await process_frame
	_last = _follower.global_position
	_reset_look()


## Cruza el límite de Hojaverde (x = 26,3) y vuelve, por la calle libre en la que cabe el Pokémon; andando y corriendo.
func _test_zones() -> void:
	var streamer := _world.get_node(^"World/Systems/ZoneStreamer")
	await _place_on_map(20.0, 8.0)
	var limit := Time.get_ticks_msec() + 60000
	while Time.get_ticks_msec() < limit and not (bool(streamer.call(&"IsZoneLoaded", &"Leaftown")) and bool(streamer.call(&"IsZoneLoaded", &"Route 201"))):
		await process_frame
	var lane := INF
	for z in range(0, 14):
		await _place_on_map(20.0, z)
		await _go_to(34.0, false)
		if _player.global_position.x > 33.0 and _moving > 150:
			lane = z
			break
	_check(lane != INF, "hay una calle libre entre las dos zonas")
	if lane == INF:
		return
	await _place_on_map(18.0, lane)
	for run in [false, true]:
		for x in [36.0, 16.0]:
			await _go_to(x, run)
			_check(absf(_player.global_position.x - x) < 1.6, "llega al otro lado (%.1f)" % _player.global_position.x)
			_check(_moving > 60, "se le ve cruzar (%d fotogramas)" % _moving)
			_look("al cruzar de zona%s hacia x = %.0f" % [" corriendo" if run else "", x])
	await _still(200)
	_check(bool(_follower.get(&"IsActive")) and _cells() < _rest() + 2.1, "sigue con ella (%.2f)" % _cells())
	_look("tras cruzar de zona")


## Anda en línea recta hasta esa x (o hasta que algo la pare).
func _go_to(x: float, run: bool) -> void:
	var direction := signf(x - _player.global_position.x)
	var action := &""
	for facing: StringName in [&"up", &"down", &"left", &"right"]:
		_player.call(&"SetFacing", facing)
		if (_player.call(&"GetFacingVector") as Vector3).x * direction > 0.9:
			action = StringName("move_" + facing)
	if run:
		Input.action_press(&"run")
	Input.action_press(action)
	var stuck := 0
	for n in 1500:
		var before := _player.global_position.x
		await _tick()
		stuck = stuck + 1 if absf(_player.global_position.x - before) < 0.001 else 0
		if (_player.global_position.x - x) * direction > -0.5 or stuck > 40:
			break
	Input.action_release(action)
	Input.action_release(&"run")
