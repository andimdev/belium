extends SceneTree

## Prueba headless del jugador y la cámara en C# (09-12-2026).
## Uso: godot --headless --path . --script res://Tools/Overworld/test_csharp_movement.gd
## Sale con código 0 si todo pasa, 1 si algo falla.

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"

var _failures: Array[String] = []
var _started := 0
var _completed := 0
var _blocked := 0
var _walk_done := false


func _init() -> void:
	call_deferred(&"_run")


func _check(ok: bool, message: String) -> void:
	print(("OK   " if ok else "FAIL ") + message)
	if not ok:
		_failures.append(message)


func _frames(count: int) -> void:
	for i in count:
		await physics_frame
		await process_frame


func _run() -> void:
	var map := (load(MAP) as PackedScene).instantiate() as Node3D
	root.add_child(map)
	await _frames(30)
	var player := map.get_node("World/Player3D") as CharacterBody3D
	var rig := map.get_node("CameraRig") as Node3D
	_check(player.get_script() != null and String(player.get_script().resource_path).ends_with("OverworldPlayer3D.cs"), "Cynthia usa OverworldPlayer3D.cs")
	_check(rig.get_script() != null and String(rig.get_script().resource_path).ends_with("FixedFollowCamera3D.cs"), "CameraRig usa FixedFollowCamera3D.cs")
	_check(rig.get_node(rig.get(&"TargetPath")) == player, "TargetPath de la cámara apunta a Cynthia")
	_check(player.get_node(player.get(&"CameraPath")) is Camera3D, "CameraPath conservado")
	_check(player.get_node_or_null(player.get(&"TerrainPath")) != null, "TerrainPath conservado")
	_check(player.is_in_group(&"grid_movement_actor_3d"), "grupo grid_movement_actor_3d")
	var sprite := player.get_node("AnimatedSprite3D") as AnimatedSprite3D
	_check(sprite.top_level, "sprite top_level (interpolación visual manual)")
	_check(bool(player.get(&"ControlEnabled")), "control activo (Cynthia sobre el terreno)")
	var offset: Vector3 = rig.get(&"FocusOffset")
	var visual: Vector3 = player.call(&"GetVisualPosition")
	_check(rig.global_position.distance_to(visual + offset) < 0.05, "cámara sobre Cynthia al arrancar (%s)" % rig.global_position.distance_to(visual + offset))

	player.connect(&"GridStepStarted", func(_a: Vector3, _b: Vector3, _c: Vector3): _started += 1)
	player.connect(&"GridStepCompleted", func(_a: Vector3, _b: Vector3): _completed += 1)
	player.connect(&"StepBlocked", func(_a: Vector3, _b: Vector3): _blocked += 1)

	# Nunca hacia el lado contrario al que mira: ese toque solo gira (test_tap_turn.gd).
	player.call(&"SetFacing", &"down")
	# Un toque en cada dirección: un paso de una casilla (o un bloqueo si hay pared).
	for action: StringName in [&"move_down", &"move_left", &"move_up", &"move_right"]:
		var start := player.global_position
		var s0 := _started
		var c0 := _completed
		var b0 := _blocked
		Input.action_press(action)
		await _frames(2)
		Input.action_release(action)
		for i in 120:
			await _frames(1)
			if not bool(player.get(&"IsStepping")):
				break
		var moved := Vector2(player.global_position.x - start.x, player.global_position.z - start.z).length()
		if _blocked > b0:
			_check(moved < 0.01, "%s: paso bloqueado, no se mueve" % action)
		else:
			_check(_started == s0 + 1 and _completed == c0 + 1, "%s: un paso iniciado y completado" % action)
			_check(absf(moved - 1.0) < 0.01, "%s: avanza una casilla (%.3f m)" % [action, moved])
		print("   facing=", player.get(&"FacingDirection"), " pos=", player.global_position)

	# Mantener corriendo: varios pasos seguidos sin parar (sobrante entre casillas).
	var held_start := player.global_position
	var c1 := _completed
	Input.action_press(&"run")
	Input.action_press(&"move_down")
	await _frames(40)
	_check(bool(player.get(&"ActiveRunning")), "corre con Shift")
	Input.action_release(&"move_down")
	Input.action_release(&"run")
	for i in 120:
		await _frames(1)
		if not bool(player.get(&"IsStepping")):
			break
	print("   pasos encadenados=", _completed - c1, " bloqueos=", _blocked, " de ", held_start, " a ", player.global_position)
	await _frames(60)
	visual = player.call(&"GetVisualPosition")
	_check(rig.global_position.distance_to(visual + offset) < 0.05, "la cámara alcanza a Cynthia tras moverse")
	_check(visual.distance_to(player.global_position) < 0.01, "posición visual = física en reposo")
	_check(sprite.global_position.distance_to(visual + Vector3(0, 0.72588664, 0)) < 0.01, "sprite dibujado en la posición visual")

	# Caminata guionada (puertas): sin control, espera la señal y oculta el sprite.
	player.call(&"SetControlEnabled", false)
	var walk_start := player.global_position
	player.connect(&"ScriptedWalkFinished", func(): _walk_done = true, CONNECT_ONE_SHOT)
	player.call(&"WalkScripted", walk_start + Vector3(1, 0, 0), 0.3)
	for i in 120:
		await _frames(1)
		if _walk_done:
			break
	_check(_walk_done, "WalkScripted emite ScriptedWalkFinished")
	_check(absf(player.global_position.x - walk_start.x - 1.0) < 0.01, "WalkScripted llega al destino")
	player.call(&"SetSpriteVisible", false)
	_check(not sprite.visible, "SetSpriteVisible(false)")
	player.call(&"SetSpriteVisible", true)
	player.global_position = walk_start
	player.call(&"ResetVisualInterpolation")
	rig.call(&"SnapNow")
	await _frames(2)
	_check(rig.global_position.distance_to(walk_start + offset) < 0.01, "ResetVisualInterpolation + SnapNow colocan la cámara al instante")
	player.call(&"SetControlEnabled", true)

	# Puertas cargadas: conectadas a StepBlocked del jugador C#.
	var doors := 0
	var connected := 0
	for node: Node in map.find_children("*", "Area3D", true, false):
		if node.get_script() != null and String(node.get_script().resource_path).ends_with("door_entrance.gd"):
			doors += 1
			if player.is_connected(&"StepBlocked", Callable(node, &"_on_step_blocked")):
				connected += 1
	print("   puertas en zonas cargadas=", doors, " conectadas=", connected)
	_check(connected == doors, "todas las puertas cargadas escuchan StepBlocked")

	print("\nRESULTADO: ", "OK" if _failures.is_empty() else "FALLOS %s" % [_failures])
	quit(0 if _failures.is_empty() else 1)
