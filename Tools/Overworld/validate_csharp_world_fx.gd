extends SceneTree
## Comprueba en headless que GrassInteraction3D y Fireflies3D (C#) cargan en el mapa y funcionan.
## godot --headless --path . -s res://Tools/Overworld/validate_csharp_world_fx.gd

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
var _fails := 0

func _check(ok: bool, msg: String) -> void:
	print(("OK   " if ok else "FAIL ") + msg)
	if not ok:
		_fails += 1

func _frames(n: int) -> void:
	for i in n:
		await process_frame

## Pasea a Cynthia 20 m a velocidad de caminar por una zona libre y cuenta luciérnagas a < 0.5 m de ella.
func _walk_through(flies: Node, player: Node3D, flee_radius: float) -> int:
	flies.set("FleeRadius", flee_radius)
	flies.set("AreaSize", 12.0)
	flies.set("BaseCount", 120)
	flies.set("MinHeight", 0.4)
	flies.set("MaxHeight", 1.2)
	var start := Vector3(30.0, 10.0, 40.0)
	player.global_position = start
	await _frames(90)
	var near := 0
	var speed := 3.4
	var t := 0.0
	while t < 20.0 / speed:
		await process_frame
		var dt := 1.0 / 60.0
		t += dt
		player.global_position = start + Vector3(0, 0, speed * t)
		var pp := player.global_position
		for q: Vector3 in flies.call("GetActivePositions"):
			if Vector2(q.x - pp.x, q.z - pp.z).length() < 0.5 and q.y < pp.y + 2.2:
				near += 1
	return near

func _initialize() -> void:
	_run.call_deferred()

func _run() -> void:
	var packed := load(MAP) as PackedScene
	_check(packed != null, "carga el mapa")
	var map := packed.instantiate()
	root.add_child(map)
	await _frames(3)

	var grass := map.get_node_or_null("World/Shaders/GrassInteraction")
	var flies := map.get_node_or_null("World/Shaders/Fireflies")
	_check(grass != null and String(grass.get_script().resource_path).ends_with("GrassInteraction3D.cs"), "GrassInteraction usa C#")
	_check(flies != null and String(flies.get_script().resource_path).ends_with("Fireflies3D.cs"), "Fireflies usa C#")
	_check(grass.get("PlayerPath") == NodePath("../../CynthiaPlayer3D"), "GrassInteraction.PlayerPath leído de la escena")
	_check((flies.get("AvoidShapes") as Array).size() == 4, "Fireflies.AvoidShapes leído de la escena")
	_check((flies.get("WaterSurfaces") as Array).size() == 2, "Fireflies.WaterSurfaces leído de la escena")

	# Hierba: reloj global y detección sobre mechones reales.
	var c0: float = grass.get("Clock")
	await _frames(10)
	var c1: float = grass.get("Clock")
	_check(c1 > c0, "reloj de hierba avanza (%.3f -> %.3f)" % [c0, c1])
	var terrain := map.get_node_or_null("Terrain")
	var tuft := Vector3.INF
	if terrain and terrain.data:
		for region in terrain.data.get_regions_active():
			var inst: Dictionary = region.instances
			for mid in [0, 1, 2, 3]:
				if inst.has(mid) and tuft == Vector3.INF:
					for cell in inst[mid]:
						var xf: Transform3D = inst[mid][cell][0][0]
						var origin: Vector2 = Vector2(region.location) * float(region.region_size) * region.vertex_spacing
						tuft = Vector3(origin.x + xf.origin.x, 0, origin.y + xf.origin.z)
						break
	_check(tuft != Vector3.INF, "hay mechones de hierba en Terrain3D")
	_check(int(grass.get("IndexedTufts")) > 0, "mechones indexados: %d" % int(grass.get("IndexedTufts")))
	if tuft != Vector3.INF:
		_check(grass.call("IsOnGrass", tuft), "IsOnGrass true sobre un mechón %s" % tuft)
	_check(not grass.call("IsOnGrass", Vector3(5000, 0, 5000)), "IsOnGrass false lejos de la hierba")
	# Pisada simulada sobre el mechón: debe escribir global_grass_step_0.
	var player := map.get_node("World/CynthiaPlayer3D")
	if tuft != Vector3.INF:
		player.emit_signal(&"grid_step_started", tuft - Vector3(0.5, 0, 0), tuft + Vector3(0.5, 0, 0), Vector3(1, 0, 0))
		await _frames(20)
		var leaves := int(grass.get("ActiveLeaves"))
		_check(leaves >= 2, "la pisada lanza mini hojas (%d vivas)" % leaves)
		_check(grass.get("LeafSize") == Vector2(0.10, 0.28), "hojas al doble de tamaño: %s" % grass.get("LeafSize"))
		await _frames(40)
		_check(int(grass.get("StepsOnGrass")) > 0, "pisadas sobre la hierba publicadas: %d" % int(grass.get("StepsOnGrass")))

	# Luciérnagas: horario 19-06 h con Sky3D.
	flies.set("AppearSeconds", 0.1)
	var sky := map.get_node_or_null("Sky")
	var tod: Node = sky.get("tod") if sky else null
	_check(tod != null, "Sky3D TimeOfDay encontrado")
	if tod:
		tod.set("system_sync", false)
		tod.set("current_time", 12.0)
		await _frames(40)
		_check(int(flies.get("ActiveCount")) == 0, "12:00 -> 0 luciérnagas (%d)" % int(flies.get("ActiveCount")))
		tod.set("current_time", 23.0)
		await _frames(40)
		var n := int(flies.get("ActiveCount"))
		_check(n > 0, "23:00 -> %d luciérnagas (moonless=%.2f)" % [n, float(flies.get("MoonlessFactor"))])
		tod.set("current_time", 6.5)
		await _frames(40)
		_check(int(flies.get("ActiveCount")) == 0, "06:30 -> 0 luciérnagas")
	flies.set("DebugForceNight", true)
	await _frames(40)
	_check(int(flies.get("ActiveCount")) > 0, "DebugForceNight muestra luciérnagas (%d)" % int(flies.get("ActiveCount")))

	# Obstáculos: edificios, farolas y buzones bloquean; los árboles no.
	var obstacles := int(flies.get("ObstacleCount"))
	_check(obstacles == 17, "obstáculos sólidos (sin árboles): %d" % obstacles)
	flies.set("AreaSize", 30.0)
	player.global_position = Vector3(2.13, 10.0, 19.03) + Vector3(-7, 0, 0)
	var boxes: Array[AABB] = []
	for body in map.get_node("World/Leaftown/Collisions").get_children():
		for cs in body.get_children():
			if cs is CollisionShape3D and not String(cs.name).begins_with("Trees"):
				var size: Vector3 = (cs.shape as BoxShape3D).size
				boxes.append(cs.global_transform * AABB(-size * 0.5, size))
	var inside := 0
	var samples := 0
	for f in 300:
		await process_frame
		for p: Vector3 in flies.call("GetActivePositions"):
			samples += 1
			for b in boxes:
				if b.has_point(p):
					inside += 1
	_check(samples > 0 and inside == 0, "ninguna luciérnaga dentro de un edificio (%d muestras, %d dentro)" % [samples, inside])

	# Huida: Cynthia camina en línea recta entre luciérnagas; con huida deben quedar menos cerca de ella.
	var near_with := await _walk_through(flies, player, 1.6)
	var near_without := await _walk_through(flies, player, 0.0)
	_check(near_with * 3 < near_without, "las luciérnagas se apartan al paso (cerca de Cynthia: %d con huida, %d sin huida)" % [near_with, near_without])

	print("RESULTADO: %s (%d fallos)" % ["OK" if _fails == 0 else "FALLO", _fails])
	quit(0 if _fails == 0 else 1)
