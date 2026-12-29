extends SceneTree

## Prueba headless (26-12-2026): un toque suave hacia el lado contrario solo gira al jugador (OverworldPlayer3D.TapTurnSeconds)
## y el grito del seguidor no se repite hasta que termina el rugido y pasan 0,3 s (PokemonFollower3D.CryCooldownSeconds).
## Uso: godot --headless --path . --script res://Tools/Overworld/test_tap_turn.gd
## No escribe en la partida. Sale con código 0 si todo pasa, 1 si algo falla.

const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const OPPOSITE := {&"left": &"right", &"right": &"left", &"up": &"down", &"down": &"up"}
const CROSS := {&"left": &"up", &"right": &"down", &"up": &"right", &"down": &"left"}

var _failures: Array[String] = []
var _count := 0
var _started := 0
var _blocked := 0
var _player: CharacterBody3D
var _wall: StaticBody3D


func _init() -> void:
	call_deferred(&"_run")
	create_timer(240.0).timeout.connect(func():
		print("RESULTADO: tiempo agotado")
		quit(2))


func _check(ok: bool, message: String) -> void:
	_count += 1
	print(("OK   " if ok else "FAIL ") + message)
	if not ok:
		_failures.append(message)


func _ticks(count: int) -> void:
	for i in count:
		await physics_frame


func _facing() -> StringName:
	return _player.get(&"FacingDirection")


func _action(facing: StringName) -> StringName:
	return StringName("move_" + facing)


## Deja al jugador quieto, en su casilla y mirando a [param facing].
func _rest(facing: StringName) -> void:
	while bool(_player.get(&"IsStepping")):
		await physics_frame
	await _ticks(2)
	_player.call(&"SetFacing", facing)
	_started = 0
	_blocked = 0


## Mantiene [param facing] pulsada [param ticks] ticks y espera a que acabe lo que haya empezado.
func _press(facing: StringName, ticks: int) -> void:
	Input.action_press(_action(facing))
	await _ticks(ticks)
	Input.action_release(_action(facing))
	await _ticks(2)
	while bool(_player.get(&"IsStepping")):
		await physics_frame


func _moved(from: Vector3) -> float:
	return Vector2(_player.global_position.x - from.x, _player.global_position.z - from.z).length()


func _run() -> void:
	var world := Node3D.new()
	root.add_child(world)
	var camera := Camera3D.new()
	world.add_child(camera)
	camera.position = Vector3(0, 8, 8)
	camera.look_at(Vector3.ZERO)
	_player = (load(PLAYER_SCENE) as PackedScene).instantiate() as CharacterBody3D
	world.add_child(_player)
	await _ticks(5)
	_player.connect(&"GridStepStarted", func(_a: Vector3, _b: Vector3, _c: Vector3): _started += 1)
	_player.connect(&"StepBlocked", func(_a: Vector3, _b: Vector3): _blocked += 1)
	var sprite := _player.get_node(^"AnimatedSprite3D") as AnimatedSprite3D
	_check(absf(float(_player.get(&"TapTurnSeconds")) - 0.15) < 0.001, "TapTurnSeconds = 0,15 s")

	for from: StringName in OPPOSITE:
		var to: StringName = OPPOSITE[from]
		var at := _player.global_position
		# Toque de un tick y de unos 80 ms (5 ticks): gira y no anda.
		for ticks: int in [1, 5]:
			await _rest(from)
			await _press(to, ticks)
			_check(_facing() == to and _started == 0 and _moved(at) < 0.001, "%s → %s, toque de %d ticks: solo gira" % [from, to, ticks])
			_check(sprite.animation == StringName("idle_" + to), "%s → %s: animación de reposo (%s)" % [from, to, sprite.animation])
		# Pulsada y soltada entre dos ticks.
		await _rest(from)
		await process_frame
		Input.action_press(_action(to))
		Input.action_release(_action(to))
		await _ticks(3)
		_check(_facing() == to and _started == 0, "%s → %s, pulsada y soltada entre dos ticks: solo gira" % [from, to])
		# Un segundo toque hacia donde ya mira da un paso.
		_started = 0
		await _press(to, 2)
		_check(_started == 1 and absf(_moved(at) - 1.0) < 0.01, "%s: segundo toque, un paso (%d)" % [to, _started])
		# Mantener 400 ms: gira en el acto y echa a andar a los 0,15 s.
		await _rest(from)
		at = _player.global_position
		Input.action_press(_action(to))
		await _ticks(3)
		_check(_facing() == to and _started == 0, "%s → %s, mantenida: gira antes de andar" % [from, to])
		var waited := 3
		while _started == 0 and waited < 60:
			await physics_frame
			waited += 1
		_check(waited >= 9 and waited <= 12, "%s → %s, mantenida: anda a los %.2f s" % [from, to, waited / 60.0])
		await _ticks(24 - waited)
		Input.action_release(_action(to))
		await _rest(to)
		_check(_moved(at) > 0.99, "%s → %s, mantenida 400 ms: avanza (%.1f m)" % [from, to, _moved(at)])
		# Misma dirección y en cruz: el toque corto da un paso inmediato, como siempre.
		for same: StringName in [to, CROSS[to]]:
			await _rest(to)
			at = _player.global_position
			Input.action_press(_action(same))
			await _ticks(2)
			_check(_started == 1, "mirando a %s, toque a %s: paso inmediato" % [to, same])
			Input.action_release(_action(same))
			await _rest(same)
			_check(absf(_moved(at) - 1.0) < 0.01, "mirando a %s, toque a %s: una casilla" % [to, same])

	# Otra dirección durante la espera: manda la nueva.
	await _rest(&"right")
	Input.action_press(&"move_left")
	await _ticks(4)
	Input.action_press(&"move_up")
	await _ticks(2)
	_check(_started == 1 and _facing() == &"up", "otra dirección durante la espera: manda la nueva (%s)" % _facing())
	Input.action_release(&"move_up")
	Input.action_release(&"move_left")

	# Dar la vuelta sin soltar: la tecla se pulsa durante el paso y su tiempo ya cuenta.
	for run: bool in [false, true]:
		await _rest(&"right")
		if run:
			Input.action_press(&"run")
		var total := 0
		var worst := 0
		const TRIES := 18
		for i in TRIES:
			var go: StringName = &"move_right" if i % 2 == 0 else &"move_left"
			var back: StringName = &"move_left" if i % 2 == 0 else &"move_right"
			Input.action_press(go)
			while not bool(_player.get(&"IsStepping")):
				await physics_frame
			await _ticks(20 + i)	# la vuelta cae en distintos momentos del paso
			await process_frame	# como una tecla de verdad: llega entre dos ticks
			Input.action_release(go)
			Input.action_press(back)
			var stopped := 0
			var turned := false
			for t in 60:
				await physics_frame
				if not bool(_player.get(&"IsStepping")):
					stopped += 1
				elif stopped > 0 or String(_facing()) == String(back).trim_prefix("move_"):
					turned = true
					break
			if not turned:
				worst = 60
			Input.action_release(back)
			while bool(_player.get(&"IsStepping")):
				await physics_frame
			await _ticks(2)
			total += stopped
			worst = maxi(worst, stopped)
		Input.action_release(&"run")
		var what := "corriendo" if run else "caminando"
		print("   vuelta %s: quieta %.0f ms de media, %.0f ms como mucho" % [what, total * 1000.0 / 60.0 / TRIES, worst * 1000.0 / 60.0])
		_check(worst <= 9, "dar la vuelta %s: nunca se para más de 0,15 s" % what)

	# Contra una pared: el toque gira sin chocar; mantenida, choca como siempre.
	await _rest(&"right")
	_wall = StaticBody3D.new()
	var shape := CollisionShape3D.new()
	shape.shape = BoxShape3D.new()
	(shape.shape as BoxShape3D).size = Vector3(0.6, 3, 3)
	_wall.add_child(shape)
	world.add_child(_wall)
	_wall.global_position = _player.global_position + Vector3(-1, 0, 0)
	_wall.collision_layer = 0xFFFF
	await _ticks(3)
	var here := _player.global_position
	await _press(&"left", 4)
	_check(_facing() == &"left" and _blocked == 0, "toque hacia una pared: gira sin chocar")
	await _rest(&"right")
	await _press(&"left", 20)
	_check(_blocked > 0 and _started == 0 and _moved(here) < 0.001, "mantenida contra la pared: StepBlocked, sin moverse")
	_wall.queue_free()

	# Control bloqueado: ni gira ni anda; y bloquearlo durante la espera la cancela.
	await _rest(&"right")
	_player.call(&"SetControlEnabled", false)
	await _press(&"left", 20)
	_check(_facing() == &"right" and _started == 0, "con el control bloqueado no gira ni anda")
	_player.call(&"SetControlEnabled", true)
	var control := root.get_node(^"ControlJugador")
	Input.action_press(&"move_left")
	await _ticks(4)
	control.call(&"SetLocked", &"menu", true)
	await _ticks(20)
	Input.action_release(&"move_left")
	control.call(&"SetLocked", &"menu", false)
	await _ticks(20)
	_check(_started == 0 and _facing() == &"left", "abrir el menú durante la espera: no anda")

	await _check_follower()
	world.queue_free()
	await process_frame
	print("\nRESULTADO: %d comprobaciones, %s" % [_count, "OK" if _failures.is_empty() else "FALLOS %s" % [_failures]])
	quit(0 if _failures.is_empty() else 1)


# ---------------------------------------------------------------- seguidor y grito

var _follower: Node3D
var _cry: AudioStreamPlayer


## Pulsa Enter/F: true si lo atiende el seguidor (el menú no se abre). Cuenta los gritos que empiezan.
func _interact() -> bool:
	return bool(_follower.call(&"TryInteract"))


func _roaring() -> bool:
	return str(_follower.get(&"CurrentAction")) == "roar"


func _check_follower() -> void:
	_follower = _player.get_node(^"PokemonFollower") as Node3D
	_cry = _follower.get_node(^"Cry") as AudioStreamPlayer
	await _rest(&"right")
	for i in 1200:
		if bool(_follower.get(&"IsActive")) and not bool(_follower.get(&"IsSummoning")):
			break
		await process_frame
	_check(bool(_follower.get(&"IsActive")), "el seguidor aparece")
	# Camina para que quede justo detrás, a la izquierda.
	await _press(&"right", 90)
	await create_timer(1.5).timeout
	var at := _follower.global_position
	var yaw := _follower.rotation.y
	_check(not _interact(), "de espaldas no lo atiende")
	await _press(&"left", 4)
	await create_timer(0.5).timeout
	_check(_facing() == &"left" and _follower.global_position.distance_to(at) < 0.001 and is_equal_approx(_follower.rotation.y, yaw), "al girar el jugador, el seguidor ni se mueve ni gira")

	# Pulsaciones seguidas durante todo el rugido: un solo grito y la animación no vuelve a empezar.
	var anims := (_follower.get(&"View") as Node).get(&"Animations") as AnimationPlayer
	_check(_interact() and _roaring() and _cry.playing, "girado hacia él: ruge con su grito")
	var length := anims.current_animation_length
	var handled := true
	var restarts := 0
	var last := 0.0
	var begin := Time.get_ticks_msec()
	while _roaring():
		await process_frame
		handled = handled and _interact()
		if _roaring():
			if anims.current_animation_position < last - 0.01:
				restarts += 1
			last = anims.current_animation_position
	var took := (Time.get_ticks_msec() - begin) / 1000.0
	_check(handled, "durante el rugido lo sigue atendiendo (el menú no se abre)")
	_check(restarts == 0 and absf(took - length) < 0.25, "el rugido no se reinicia (%.2f s de %.2f)" % [took, length])
	await create_timer(0.1).timeout
	_check(_interact() and not _roaring() and bool(_follower.get(&"IsCryBlocked")), "a 100 ms del final: atendido, sin grito")
	_follower.call(&"AnswerFlightQuestion", false)	# si puede volar, ya ha preguntado
	await create_timer(0.25).timeout
	_check(_interact() and _roaring(), "a 350 ms del final: ruge otra vez")

	# Cortarlo andando: el descanso cuenta desde el corte. Un paso hacia el lado y de vuelta a mirarlo.
	await create_timer(0.3).timeout
	Input.action_press(&"move_right")
	while _roaring():
		await process_frame
	_check(bool(_follower.get(&"IsCryBlocked")), "cortado al andar: empieza el descanso")
	begin = Time.get_ticks_msec()
	Input.action_release(&"move_right")
	while bool(_follower.get(&"IsCryBlocked")):
		_follower.call(&"Roar")
		if _roaring():
			break
		await process_frame
	var rest := (Time.get_ticks_msec() - begin) / 1000.0
	_check(not _roaring() and absf(rest - 0.3) < 0.08, "tras el corte espera 0,3 s (%.2f s)" % rest)
