extends SceneTree
## Prueba del seguidor que camina o vuela (Docs/seguidor_volador.md), sobre el terreno real de Ruta 201 junto a su desnivel:
##   GODOT --headless --fixed-fps 60 --path . -s res://Tools/Pokemon/test_follower_flight.gd [-- --part 0/6] [--only pm0398] [--trace]
## De cada especie que puede elegir, y de la hembra si es distinta: pregunta tras el rugido, «No», «Sí», despegue, andar, correr, girar, parar,
## rugido en vuelo, desnivel, sueño, bajada y cancelaciones. Mide la malla para ver que no se hunde ni pega saltos. También que no preguntan los
## que solo caminan o solo vuelan. La interfaz se prueba en test_flight_ui.gd y el contacto con Cynthia en test_follower_contact.gd.
## Con --fixed-fps el tiempo es simulado. Trabaja con una copia de la partida, que borra. Todo seguido tarda unos 3 minutos: lanzar las 6 partes (un equipo admite 6).

const Party := preload("res://Tools/Pokemon/flight_party.gd")
const Measure := preload("res://Tools/Pokemon/measure_follower_reach.gd")
const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const EDGE := 46.0	# última casilla de arriba del desnivel (test_ledge_jump.gd)
const NEVER_ASK := ["pm0004", "pm0468", "pm0491", "pm0487_1", "pm0445_52", "pm0448", "pm0147", "pm0148", "pm0149_51", "pm0150_52", "pm0401"]
const LINE_FLIES := {"pm0147": "pm0149", "pm0148": "pm0149", "pm0401": "pm0402"}	# no vuelan, pero quien juega eligió volar con otro de su línea
const SLEEPERS := ["pm0398_female", "pm0006"]	# duermen 2 minutos simulados: con dos basta
const SINK := -0.12	# m que puede meterse en el suelo una punta de ala o de cola, en algún fotograma

var _ok := 0
var _fail := 0
var _label := ""
var _trace := false
var _player: Node3D
var _follower: Node3D
var _view: Node3D
var _parts := []
var _waist := []	# esqueleto a la vista y su hueso de la cintura
var _questions := []
var _changes := []
var _ledge_jumps := 0
# Lo visto desde _reset_watch().
var _phases: Array[String] = []
var _lowest := INF
var _body_jump := 0.0	# mayor salto vertical de la cintura en un fotograma
var _last_body := NAN
var _was_locked := true


func _initialize() -> void:
	_run.call_deferred(OS.get_cmdline_user_args())
	create_timer(3600.0).timeout.connect(func():
		print("Vuelo: tiempo agotado")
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
	var keys: Array = Party.FLYERS + NEVER_ASK
	if "--only" in args:
		keys = Array(_arg(args, "--only", "").split(","))
	var mine := []
	for i in keys.size():
		if i % int(part[1]) == int(part[0]):
			mine.append(keys[i])
	var partida := root.get_node(^"Partida")
	var real_dir := str(partida.call(&"GetSaveDirectory"))
	var folder := "user://_test_flight_%d" % OS.get_process_id()
	var error: String = Party.make(partida, folder, mine)
	_check(error.is_empty(), "copia de la partida (%s)" % error)
	await _open_world()
	for i in mine.size():
		_label = mine[i]
		if mine[i] in LINE_FLIES:
			partida.call(&"SetSpeciesFlying", LINE_FLIES[mine[i]], true)
			_check(bool(partida.call(&"IsSpeciesFlying", mine[i])), "su línea está apuntada como voladora")
		partida.call(&"SetFollower", "test%04d" % i)
		await _wait_out("test%04d" % i)
		_check(bool(_follower.get(&"IsActive")), "sale de la Poké Ball")
		_find_body()
		if mine[i] in NEVER_ASK:
			await _test_never_asks()
			if mine[i] in LINE_FLIES:
				await _go(&"move_up", 90)
				_check(_action() == "walk" and not bool(_follower.get(&"IsFlying")) and not "_20" in str(_clip()), "sigue por tierra (%s)" % _clip())
				partida.call(&"SetSpeciesFlying", LINE_FLIES[mine[i]], false)
		else:
			await _test_flyer(partida, mine[i], "test%04d" % i)
	Party.restore(partida, folder, real_dir)
	print("Seguidor volador: %d Pokémon, %d correctas, %d fallos" % [mine.size(), _ok, _fail])
	quit(0 if _fail == 0 else 1)


func _open_world() -> void:
	var world := Node3D.new()
	root.add_child(world)
	var terrain := ClassDB.instantiate(&"Terrain3D") as Node3D
	terrain.name = "Terrain"
	terrain.set(&"data_directory", "res://Maps/map_001_3d_data")
	terrain.set(&"collision_mode", 4)
	world.add_child(terrain)
	var camera := Camera3D.new()
	world.add_child(camera)
	camera.position = Vector3(EDGE - 10.0, 19.0, 0)
	camera.look_at(Vector3(EDGE, 10.5, 0))
	terrain.call(&"set_camera", camera)
	_player = (load(PLAYER_SCENE) as PackedScene).instantiate() as Node3D
	_player.position = Vector3(EDGE + 8.0, 10.5, 0)
	_player.set(&"TerrainPath", NodePath("../Terrain"))
	world.add_child(_player)
	await process_frame
	_follower = _player.get_node(^"PokemonFollower") as Node3D
	_view = _follower.get(&"View") as Node3D
	_follower.connect(&"FlightQuestionRequested", func(pokemon: String, to_fly: bool): _questions.append([pokemon, to_fly]))
	_follower.connect(&"FlightChanged", func(flying: bool): _changes.append(flying))
	_follower.connect(&"LedgeJumpStarted", func(_a, _b): _ledge_jumps += 1)


func _wait_out(uid: String) -> void:
	var limit := Time.get_ticks_msec() + 60000	# el modelo carga en tiempo real, no simulado
	while Time.get_ticks_msec() < limit:
		await process_frame
		if str(_follower.get(&"FollowerUid")) == uid and bool(_follower.get(&"IsActive")) and not bool(_follower.get(&"IsSummoning")) \
				and _action() == "wait":
			return


func _find_body() -> void:
	_parts = Measure._parts(_view)
	_waist = []
	for skeleton: Skeleton3D in _view.find_children("*", "Skeleton3D", true, false):
		if not skeleton.is_visible_in_tree():
			continue
		for bone in skeleton.get_bone_count():
			var parent := skeleton.get_bone_parent(bone)
			if _waist.is_empty() and parent >= 0 and skeleton.get_bone_name(parent).to_lower() == "origin":
				_waist = [skeleton, bone]


func _action() -> String:
	return str(_follower.get(&"CurrentAction"))


func _ground(at: Vector3) -> float:
	return (_player.call(&"GroundPosition", at, true) as Vector3).y


func _locked() -> bool:
	return bool(root.get_node(^"ControlJugador").call(&"IsLocked"))


func _place(x: float, facing := &"up") -> void:
	while bool(_player.get(&"IsStepping")):
		await process_frame
	_player.global_position = _player.call(&"GroundPosition", Vector3(x, 10.0, 0), true)
	_player.call(&"SetFacing", facing)
	_player.call(&"ResetVisualInterpolation")
	_follower.call(&"ResetTrail")
	await _watch(20)
	await _wait_out(str(_follower.get(&"FollowerUid")))


func _reset_watch() -> void:
	_phases.clear()
	_lowest = INF
	_body_jump = 0.0
	_last_body = NAN
	_was_locked = true


func _watch(frames: int, until := Callable()) -> void:
	for i in frames:
		await process_frame
		_was_locked = _was_locked and _locked()
		var phase := "%s/%s" % [_action(), _view.get(&"CurrentActionPhase")]
		if _phases.is_empty() or _phases[-1] != phase:
			_phases.append(phase)
		var body := _view.global_position.y
		if not _waist.is_empty() and is_instance_valid(_waist[0]):
			var skeleton: Skeleton3D = _waist[0]
			body = (skeleton.global_transform * skeleton.get_bone_global_pose(_waist[1])).origin.y
		if not is_nan(_last_body):
			_body_jump = maxf(_body_jump, absf(body - _last_body))
		_last_body = body
		for points in Measure._points(_parts):
			var low := INF
			var at := Vector3.ZERO
			for p: Vector3 in points:
				if p.y < low:
					low = p.y
					at = p
			_lowest = minf(_lowest, low - _ground(at))
		if _trace:
			print("  %-20s %s altura %.3f cuerpo %.3f bajo %.3f" % [phase, _clip(), _follower.get(&"FlightHeight"), body, _lowest])
		if until.is_valid() and until.call():
			return


func _go(action: StringName, frames: int, run := false) -> void:
	if run:
		Input.action_press(&"run")
	Input.action_press(action)
	await _watch(frames)
	Input.action_release(action)
	Input.action_release(&"run")


## Se vuelve hacia él y pulsa «hablar»: ruge. Devuelve si preguntó.
func _interact() -> bool:
	_player.call(&"SetFacing", &"down")
	await _watch(4)
	_questions.clear()
	_check(bool(_follower.call(&"TryInteract")), "atiende la tecla (Pokémon a %s, activo %s, saliendo %s, paso %s, desnivel %s, mira %s)" % [
		_follower.global_position - _player.global_position, _follower.get(&"IsActive"), _follower.get(&"IsSummoning"), _player.get(&"IsStepping"),
		_follower.get(&"IsLedgeJumping"), _player.call(&"GetFacingVector")])
	await _watch(3)
	_check(_action() == "roar", "ruge (%s)" % _action())
	_check(_questions.is_empty(), "no pregunta antes de acabar el rugido")
	await _watch(900, func(): return not _questions.is_empty() or _action() == "wait")
	await _watch(2)
	return not _questions.is_empty()


func _test_never_asks() -> void:
	_check(not bool(_follower.get(&"CanChooseFlight")) and float(_follower.get(&"FlightHeight")) == 0.0, "no puede elegir y va como siempre")
	await _place(EDGE + 8.0)
	_check(not await _interact(), "ruge y no pregunta")
	_check(_action() == "wait" and not _locked(), "vuelve a wait y Cynthia queda libre")


func _test_flyer(partida: Node, key: String, uid: String) -> void:
	var species: String = Party.species_of(key)
	var height := float(_follower.get(&"FlyHeight"))
	_check(height > 0.0 and not bool(_follower.get(&"IsFlying")) and float(_follower.get(&"FlightHeight")) == 0.0, "empieza en tierra")
	await _place(EDGE + 8.0)
	var ground_wait := str(_clip())

	# «No» no cambia nada.
	_check(await _interact(), "pregunta tras el rugido")
	_check(_questions == [[_name(key), true]], "pregunta por volar, con su nombre: %s" % [_questions])
	_check(bool(_follower.call(&"TryInteract")), "con la pregunta abierta la tecla no hace otra cosa")
	_check(not bool(_follower.call(&"AnswerFlightQuestion", false)), "«No» no cambia nada")
	await _watch(5)
	_check(not bool(_follower.get(&"IsFlying")) and not _locked() and not bool(partida.call(&"IsSpeciesFlying", species)), "sigue en tierra y Cynthia libre")

	# Si Cynthia echa a andar durante el rugido, no pregunta.
	_questions.clear()
	_follower.call(&"TryInteract")
	await _watch(2)
	root.get_node(^"ControlJugador").call(&"SetLocked", &"follower_cry", false)
	await _go(&"move_up", 30)
	await _watch(400)
	_check(_questions.is_empty(), "si Cynthia se va no pregunta")

	# «Sí»: despega.
	await _place(EDGE + 8.0)
	_check(await _interact(), "vuelve a preguntar")
	await _answer_and_watch(true)
	_check(_in_order(["jump_up/Start", "jump_up/Loop", "wait/Main"]), "despega con jump_up y queda en wait: %s" % [_phases])
	_check(is_equal_approx(float(_follower.get(&"FlightHeight")), height), "sube a su altura (%.2f)" % _follower.get(&"FlightHeight"))
	_check(bool(partida.call(&"IsSpeciesFlying", species)), "queda apuntado en la partida")
	_check(_clip() != ground_wait, "wait de vuelo (%s)" % _clip())

	# Volando puede necesitar más sitio: al segundo se aparta (test_follower_position.gd lo mide). Después, quieto en el aire.
	await _watch(300)
	_check(_cells_away() > float(_follower.get(&"RestCellsBehind")) - 0.36, "acaba a su distancia de volar (%.2f)" % _cells_away())
	_reset_watch()
	var at := _follower.global_position
	await _watch(240)
	_check(_follower.global_position.distance_to(at) < 0.001 and _body_jump < 0.03, "no se mueve solo")
	var hover := _lowest
	_check(_lowest > SINK, "no toca el suelo quieto (%.2f)" % _lowest)

	# Andar, girar, correr y parar.
	_reset_watch()
	await _go(&"move_up", 120)
	_check(_action() == "walk", "anda volando (%s)" % _action())
	_check(absf(float(_follower.get(&"CurrentCellsBehind")) - float(_follower.get(&"WalkCellsBehind"))) < 0.3, "a su distancia de andar")
	await _go(&"move_right", 90)
	await _go(&"move_down", 60)
	await _go(&"move_right", 60)
	await _go(&"move_up", 120, true)
	_check(_action() == "run", "corre volando (%s)" % _action())
	await _watch(120)
	_check(_action() == "wait", "para en wait (%s)" % _action())
	var moving := _lowest
	_check(_lowest > SINK, "no toca el suelo en marcha (%.2f)" % _lowest)
	_check(_body_jump < 0.12, "sin tirones de altura (%.3f)" % _body_jump)
	_check(is_equal_approx(float(_follower.get(&"FlightHeight")), height), "sigue a su altura")

	# Desnivel: pasa por encima, sin saltar.
	await _place(EDGE + 4.0, &"down")
	_ledge_jumps = 0
	_reset_watch()
	await _go(&"move_down", 330)
	await _watch(120)
	_check(_ledge_jumps == 0 and "jump_up/Start" not in _phases, "pasa el desnivel sin saltar")
	_check(_player.global_position.x < EDGE - 4.0 and _follower.global_position.x < EDGE - 1.0, "y llega abajo con Cynthia")
	_check(_lowest > SINK - 0.05, "sin rozar el borde (%.2f)" % _lowest)
	_check(_body_jump < 0.12, "baja con suavidad (%.3f)" % _body_jump)

	# Si cambia de seguidor con la pregunta abierta, la respuesta no hace nada.
	await _place(EDGE + 8.0)
	_reset_watch()
	_check(await _interact(), "en vuelo también pregunta")
	_check(_questions == [[_name(key), false]], "pregunta por caminar: %s" % [_questions])
	_check(_lowest > SINK - 0.05, "no toca el suelo al rugir (%.2f)" % _lowest)
	partida.call(&"SetFollower", "")
	await _watch(3)
	_check(not bool(_follower.call(&"AnswerFlightQuestion", true)), "si ya no está, la respuesta no hace nada")
	_check(bool(partida.call(&"IsSpeciesFlying", species)) and not _locked(), "sigue apuntado como volador y Cynthia libre")
	await _watch(400, func(): return not bool(_follower.get(&"IsActive")))	# vuelve a su Poké Ball
	partida.call(&"SetFollower", uid)
	await _wait_out(uid)
	_check(bool(_follower.get(&"IsFlying")) and is_equal_approx(float(_follower.get(&"FlightHeight")), height), "sale de la Poké Ball volando")
	_find_body()

	if key in SLEEPERS:
		await _place(EDGE + 8.0)
		await _watch(60 * 125, func(): return _action() == "sleep")
		_check(_action() != "sleep", "en el aire no se duerme")

	# «Sí» a caminar: baja.
	await _place(EDGE + 8.0)
	_check(await _interact(), "pregunta para bajar")
	await _answer_and_watch(false)
	_check(_in_order(["jump_down/Start", "jump_down/Loop", "jump_down/End", "wait/Main"]), "baja con jump_down y aterriza: %s" % [_phases])
	_check(float(_follower.get(&"FlightHeight")) == 0.0 and _clip() == ground_wait, "acaba en su wait de tierra (%s)" % _clip())
	_check(not bool(partida.call(&"IsSpeciesFlying", species)), "ya no está apuntado como volador")
	_reset_watch()
	await _watch(60)
	_check(absf(_lowest) < 0.12, "apoyado en el suelo (%.2f)" % _lowest)
	_ledge_jumps = 0
	await _go(&"move_up", 60)
	_check(_action() == "walk", "camina por tierra (%s)" % _action())
	await _watch(90)

	if key in SLEEPERS:
		await _watch(60 * 125, func(): return _action() == "sleep")
		_check(_action() == "sleep", "en tierra se duerme (%s)" % _action())
		_player.call(&"SetFacing", &"down")
		_questions.clear()
		_follower.call(&"TryInteract")
		await _watch(900, func(): return not _questions.is_empty())
		_check(not _questions.is_empty(), "dormido: se levanta, ruge y pregunta")
		_follower.call(&"AnswerFlightQuestion", false)
	print("%s: altura %.2f, punto más bajo quieto %.2f, en marcha %.2f" % [key, height, hover, moving])


func _answer_and_watch(up: bool) -> void:
	_reset_watch()
	_changes.clear()
	var node_at := _follower.global_position
	_check(bool(_follower.call(&"AnswerFlightQuestion", true)), "«Sí» empieza el cambio")
	await _watch(400, func(): return not _changes.is_empty())
	_check(_changes == [up], "termina el cambio: %s" % [_changes])
	_was_locked = true
	_check(not _locked(), "Cynthia queda libre al terminar")
	_check(_follower.global_position.distance_to(node_at) < 0.001, "sin cambiar de casilla")
	_check(_body_jump < 0.18, "sin saltos de altura (%.3f)" % _body_jump)
	_check(_lowest > -0.45, "sin hundirse (%.2f)" % _lowest)	# las puntas de las alas, al dar el impulso
	await _watch(40)
	_check(_follower.global_position.distance_to(node_at) < 0.001, "ni en el primer medio segundo")


func _cells_away() -> float:
	var d := _follower.global_position - _player.global_position
	return absf(d.x) + absf(d.z)


func _clip() -> StringName:
	return (_view.get(&"Animations") as AnimationPlayer).current_animation


func _name(key: String) -> String:
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string("res://Resources/Pokemon/species/%s.json" % key.trim_suffix("_female")))
	return str(data["display_name"])


## Esas fases, en ese orden (puede haber otras entre medias).
func _in_order(expected: Array) -> bool:
	var next := 0
	for phase in _phases:
		if next < expected.size() and phase == expected[next]:
			next += 1
	return next == expected.size()
