extends Node

## Prueba headless de las puertas de Pueblo Arena (y una de Hojaverde como control).
## Uso: godot --headless --path . res://Tools/Overworld/test_sandgem_doors.tscn
## Para cada DoorEntrance: coloca a Cynthia en la caja, pulsa «arriba» (hacia la
## puerta) y comprueba paso bloqueado, dirección, caja y que la animación mueva la puerta.
## No llama a _enter() (eso cerraría el juego con la variante temporal).

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"

var _blocked: Array = []


func _ready() -> void:
	get_tree().create_timer(150.0).timeout.connect(_on_timeout)
	call_deferred(&"_run")


func _on_timeout() -> void:
	print("TIMEOUT")
	get_tree().quit(2)


func _frames(count: int) -> void:
	for i in count:
		await get_tree().physics_frame
		await get_tree().process_frame


func _run() -> void:
	var map := load(MAP).instantiate() as Node3D
	get_tree().root.add_child(map)
	await _frames(10)
	var player := map.get_node("World/CynthiaPlayer3D") as OverworldPlayer3D
	player.step_blocked.connect(func(from: Vector3, dir: Vector3): _blocked.append([from, dir]))

	var doors: Array[Node] = []
	doors.append_array(map.get_node("World/Leaftown/Doors/SandGem Town").get_children())
	doors.append(map.get_node("World/Leaftown/Doors/Leaftown/DoorLucasDawnHouse"))

	for node: Node in doors:
		var door := node as DoorEntrance
		if door == null:
			print("\n=== nodo nulo o sin DoorEntrance: ", node)
			continue
		print("\n=== ", door.name)
		var house := door.get("_house") as Node3D
		var anim := door.get("_animation_player") as AnimationPlayer
		var trigger := door.get("_trigger_shape") as CollisionShape3D
		print("house=", house, " anim_player=", anim.get_path() if anim else null, " trigger=", trigger)
		if anim:
			print("animaciones=", anim.get_animation_list(), " root_node=", anim.root_node)
			for c in house.find_children("*", "AnimationPlayer", true, false):
				print("  AnimationPlayer en la casa: ", c.get_path(), " ", (c as AnimationPlayer).get_animation_list())
		# Desconectar a la puerta para que no ejecute _enter() (que cerraría el juego).
		for door_node: Node in doors:
			var callable := Callable(door_node, &"_on_step_blocked")
			if player.step_blocked.is_connected(callable):
				player.step_blocked.disconnect(callable)
		if trigger == null:
			continue
		var center := trigger.global_position
		player.global_position = player.call("_ground_position", Vector3(roundf(center.x), center.y, roundf(center.z)))
		await _frames(20)
		print("Cynthia en ", player.global_position, " screen_right=", player.call("_screen_right_direction"))
		_blocked.clear()
		Input.action_press(&"move_up")
		await _frames(3)
		Input.action_release(&"move_up")
		await _frames(40)
		print("después de pulsar arriba: Cynthia en ", player.global_position, " bloqueos=", _blocked)
		var dir_ok := false
		for b in _blocked:
			dir_ok = dir_ok or (b[1] as Vector3).dot(door.enter_direction.normalized()) >= 0.9
		print("dirección ok=", dir_ok, " dentro de la caja=", door.call("_is_player_in_trigger"))
		if anim == null:
			continue
		var nodes: Array = door.call("prepare_door_animations")
		print("nodos de puerta=", nodes.map(func(n): return n.name), " animaciones ahora=", anim.get_animation_list())
		var before := nodes.map(func(n): return (n as Node3D).transform)
		anim.play(&"door_entrance/open")
		await _frames(70)
		var moved := []
		for i in nodes.size():
			moved.append(not (nodes[i] as Node3D).transform.is_equal_approx(before[i]))
		print("door_entrance/open: se movieron=", moved, " (con humo/letrero en bucle activos)")
		anim.play(&"door_entrance/close")
		await _frames(70)
		var back := true
		for i in nodes.size():
			back = back and (nodes[i] as Node3D).transform.is_equal_approx(before[i])
		print("door_entrance/close: volvieron a cerrarse=", back)
		# Volver a reubicar a Cynthia lejos para la siguiente puerta.
	print("\n=== Letrero del Poké Mart")
	var mart := map.get_node("World/Leaftown/Buildings/SandGem Town/poke_mart")
	var panel := mart.find_child("Sign Panel", true, false) as Node3D
	var loop_player := mart.find_child("Sign_SpinLoopPlayer", true, false) as AnimationPlayer
	print("panel=", panel, " loop_player=", loop_player)
	if panel and loop_player:
		var r0 := panel.transform
		await _frames(30)
		print("playing=", loop_player.is_playing(), " current=", loop_player.current_animation, " loop=", loop_player.get_animation(loop_player.current_animation).loop_mode if loop_player.is_playing() else -1, " el panel giró=", not panel.transform.is_equal_approx(r0))
	print("\n=== Humo del lab")
	var lab := map.get_node("World/Leaftown/Buildings/SandGem Town/prof_rowan_lab")
	var smoke := lab.find_child("SmokeLoopPlayer", true, false) as AnimationPlayer
	print("smoke_player=", smoke, " playing=", smoke.is_playing() if smoke else false)
	print("\nFIN")
	get_tree().quit()
