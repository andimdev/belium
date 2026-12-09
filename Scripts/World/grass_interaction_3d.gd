class_name GrassInteraction3D
extends Node3D

## Hace que la hierba alta reaccione a los pasos del personaje.
##
## - Cada fotograma publica la posición del personaje en el uniform global
##   `global_grass_actor`, y las últimas pisadas en `global_grass_step_0..7`.
##   `Shaders/grass_wind.gdshader` las usa para abrir, aplastar y hacer rebotar
##   la hierba (todo en la GPU; no se tocan las instancias de Terrain3D).
## - En cada paso sobre hierba alta lanza mini hojas: entre 0 y 4 por el lado
##   izquierdo y entre 0 y 4 por el derecho, sorteadas por separado.
##
## Para saber si un punto tiene hierba alta lee, al arrancar, las instancias de
## los mesh assets de hierba de Terrain3D (`grass_mesh_ids`).

const STEP_SLOTS := 8
const GLOBAL_ACTOR := &"global_grass_actor"
const GLOBAL_CLOCK := &"global_grass_clock"
const GLOBAL_STEP_PREFIX := "global_grass_step_"
const HASH_CELL := 1.0

@export_node_path("Node3D") var player_path: NodePath
@export_node_path("Terrain3D") var terrain_path: NodePath
## Ids de los mesh assets de Terrain3D que cuentan como hierba alta.
@export var grass_mesh_ids: PackedInt32Array = [0, 1, 2, 3]
## Distancia máxima a un mechón para considerar que se pisa hierba (m).
@export_range(0.1, 2.0, 0.05) var grass_detect_radius := 0.55
## Radio en que la hierba se abre bajo el personaje (m).
@export_range(0.1, 3.0, 0.05) var actor_radius := 0.6

@export_group("Pisadas")
## Pisadas por casilla al caminar y al correr (1 = una por casilla).
@export_range(1, 4) var steps_per_cell_walking := 2
@export_range(1, 4) var steps_per_cell_running := 1
## Separación lateral de los pies respecto al centro (m).
@export_range(0.0, 0.5, 0.01) var foot_offset := 0.12

@export_group("Mini hojas")
@export var leaves_enabled := true
## Máximo de hojas por lado en cada paso (cada lado sortea 0..max por separado).
@export_range(0, 8) var max_leaves_per_side := 4
## Hojas vivas a la vez (tamaño del MultiMesh).
@export_range(8, 256) var leaf_pool_size := 64
@export var leaf_size := Vector2(0.05, 0.14)
@export var leaf_lifetime := Vector2(0.55, 0.95)
## Velocidad hacia arriba (m/s).
@export var leaf_up_speed := Vector2(1.4, 2.6)
## Velocidad hacia el lado del paso (m/s).
@export var leaf_side_speed := Vector2(0.5, 1.4)
@export_range(0.0, 30.0, 0.1) var leaf_gravity := 7.5
@export_range(0.0, 10.0, 0.1) var leaf_drag := 1.6
## Colores de las hojas (de la base a la punta de la hierba alta).
@export var leaf_colors: PackedColorArray = [
	Color(0.11, 0.57, 0.17), Color(0.29, 0.78, 0.20), Color(0.62, 0.92, 0.31),
]

var _player: Node3D
var _terrain: Terrain3D
var _clock := 0.0
var _step_index := 0
var _grass_hash: Dictionary = {}   # Vector2i -> PackedVector2Array (XZ en el mundo)
var _rng := RandomNumberGenerator.new()
var _pending_steps: Array[Dictionary] = []

var _leaf_mmi: MultiMeshInstance3D
var _leaves: Array[Dictionary] = []


func _ready() -> void:
	_rng.randomize()
	_player = get_node_or_null(player_path) as Node3D
	_terrain = get_node_or_null(terrain_path) as Terrain3D
	_reset_globals()
	if _player == null:
		push_warning("GrassInteraction3D: asigna player_path.")
		return
	if _player.has_signal(&"grid_step_started"):
		_player.connect(&"grid_step_started", _on_grid_step_started)
	_build_grass_hash.call_deferred()
	if leaves_enabled:
		_create_leaf_pool()


func _exit_tree() -> void:
	_reset_globals()


func _process(delta: float) -> void:
	_clock += delta
	RenderingServer.global_shader_parameter_set(GLOBAL_CLOCK, _clock)
	if is_instance_valid(_player):
		var p := _player.global_position
		var radius := actor_radius if is_on_grass(p) else 0.0
		# El empuje continuo también sirve fuera de la hierba (no hay nada que mover).
		RenderingServer.global_shader_parameter_set(
			GLOBAL_ACTOR, Vector4(p.x, p.y, p.z, maxf(radius, 0.001)))
	_process_pending_steps()
	_update_leaves(delta)


## True si hay hierba alta de Terrain3D a menos de `grass_detect_radius` de `world_position`.
func is_on_grass(world_position: Vector3) -> bool:
	if _grass_hash.is_empty():
		return false
	var r2 := grass_detect_radius * grass_detect_radius
	var p := Vector2(world_position.x, world_position.z)
	var c := Vector2i(floori(p.x / HASH_CELL), floori(p.y / HASH_CELL))
	for dx in range(-1, 2):
		for dz in range(-1, 2):
			var key := Vector2i(c.x + dx, c.y + dz)
			if not _grass_hash.has(key):
				continue
			for q: Vector2 in _grass_hash[key]:
				if p.distance_squared_to(q) <= r2:
					return true
	return false


## Vuelve a leer las instancias de Terrain3D (por ejemplo, tras pintar hierba en ejecución).
func rebuild_grass_lookup() -> void:
	_build_grass_hash()


func _build_grass_hash() -> void:
	_grass_hash.clear()
	if _terrain == null or _terrain.data == null:
		push_warning("GrassInteraction3D: asigna terrain_path para detectar la hierba.")
		return
	var count := 0
	for region: Terrain3DRegion in _terrain.data.get_regions_active():
		var spacing: float = region.vertex_spacing
		var region_origin := Vector2(region.location) * float(region.region_size) * spacing
		var instances: Dictionary = region.instances
		for mesh_id in grass_mesh_ids:
			if not instances.has(mesh_id):
				continue
			var cells: Dictionary = instances[mesh_id]
			for cell in cells:
				var transforms: Array = cells[cell][0]
				for xf: Transform3D in transforms:
					var q := region_origin + Vector2(xf.origin.x, xf.origin.z)
					var key := Vector2i(floori(q.x / HASH_CELL), floori(q.y / HASH_CELL))
					if not _grass_hash.has(key):
						_grass_hash[key] = PackedVector2Array()
					var arr: PackedVector2Array = _grass_hash[key]
					arr.append(q)
					_grass_hash[key] = arr
					count += 1
	print_verbose("GrassInteraction3D: %d mechones de hierba indexados." % count)


func _on_grid_step_started(start_position: Vector3, target_position: Vector3, direction: Vector3) -> void:
	var running: bool = _player.get(&"_active_running") == true
	var steps := steps_per_cell_running if running else steps_per_cell_walking
	var speed: float = _player.get(&"run_speed" if running else &"walk_speed")
	var distance := Vector2(target_position.x - start_position.x, target_position.z - start_position.z).length()
	var duration := distance / maxf(speed, 0.01)
	var side := direction.cross(Vector3.UP).normalized()
	for i in steps:
		var f := (float(i) + 0.5) / float(steps)
		var foot_side := -1.0 if (_step_index + i) % 2 == 0 else 1.0
		_pending_steps.append({
			"time": _clock + duration * f,
			"position": start_position.lerp(target_position, f) + side * foot_side * foot_offset,
			"direction": direction,
			"running": running,
		})


func _process_pending_steps() -> void:
	var i := 0
	while i < _pending_steps.size():
		var s: Dictionary = _pending_steps[i]
		if s.time <= _clock:
			_pending_steps.remove_at(i)
			_footstep(s.position, s.direction, s.running)
		else:
			i += 1


func _footstep(position: Vector3, direction: Vector3, running: bool) -> void:
	if not is_on_grass(position):
		return
	var slot := _step_index % STEP_SLOTS
	_step_index += 1
	RenderingServer.global_shader_parameter_set(
		StringName(GLOBAL_STEP_PREFIX + str(slot)),
		Vector4(position.x, position.y, position.z, _clock))
	if leaves_enabled:
		var side := direction.cross(Vector3.UP).normalized()
		var boost := 1.2 if running else 1.0
		# Izquierda y derecha se sortean por separado: 0..max hojas cada una.
		for i in _rng.randi_range(0, max_leaves_per_side):
			_spawn_leaf(position, direction, -side, boost)
		for i in _rng.randi_range(0, max_leaves_per_side):
			_spawn_leaf(position, direction, side, boost)


func _reset_globals() -> void:
	RenderingServer.global_shader_parameter_set(GLOBAL_ACTOR, Vector4(0, -10000, 0, 0))
	for i in STEP_SLOTS:
		RenderingServer.global_shader_parameter_set(
			StringName(GLOBAL_STEP_PREFIX + str(i)), Vector4(0, -10000, 0, -1000))


# ---------------------------------------------------------------- Mini hojas

func _create_leaf_pool() -> void:
	var mm := MultiMesh.new()
	mm.transform_format = MultiMesh.TRANSFORM_3D
	mm.use_colors = true
	mm.mesh = _build_leaf_mesh()
	mm.instance_count = leaf_pool_size
	mm.visible_instance_count = 0
	_leaf_mmi = MultiMeshInstance3D.new()
	_leaf_mmi.name = "GrassStepLeaves"
	_leaf_mmi.multimesh = mm
	_leaf_mmi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	_leaf_mmi.top_level = true
	_leaf_mmi.extra_cull_margin = 4.0
	add_child(_leaf_mmi)


func _build_leaf_mesh() -> ArrayMesh:
	# Hoja en forma de rombo alargado con pliegue central, pivote en el centro.
	var w := 0.5
	var verts := PackedVector3Array([
		Vector3(0, -0.5, 0), Vector3(-w, -0.1, 0.06), Vector3(0, 0.0, -0.04),
		Vector3(w, -0.1, 0.06), Vector3(0, 0.5, 0),
	])
	var cols := PackedColorArray([
		Color(0.75, 0.75, 0.75), Color(0.95, 0.95, 0.95), Color(1, 1, 1),
		Color(0.95, 0.95, 0.95), Color(1.15, 1.15, 1.15),
	])
	var idx := PackedInt32Array([0, 1, 2, 0, 2, 3, 1, 4, 2, 2, 4, 3])
	var arrays := []
	arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_VERTEX] = verts
	arrays[Mesh.ARRAY_COLOR] = cols
	arrays[Mesh.ARRAY_INDEX] = idx
	var normals := PackedVector3Array()
	for v in verts:
		normals.append(Vector3(0, 0, 1))
	arrays[Mesh.ARRAY_NORMAL] = normals
	var mesh := ArrayMesh.new()
	mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
	var mat := StandardMaterial3D.new()
	mat.cull_mode = BaseMaterial3D.CULL_DISABLED
	mat.vertex_color_use_as_albedo = true
	mat.roughness = 0.8
	mesh.surface_set_material(0, mat)
	return mesh


func _spawn_leaf(position: Vector3, forward: Vector3, side: Vector3, boost: float) -> void:
	if _leaf_mmi == null:
		return
	if _leaves.size() >= leaf_pool_size:
		_leaves.pop_front()
	var spread := forward * _rng.randf_range(-0.35, 0.35)
	var velocity := (
		Vector3.UP * _rng.randf_range(leaf_up_speed.x, leaf_up_speed.y)
		+ side * _rng.randf_range(leaf_side_speed.x, leaf_side_speed.y)
		+ spread
	) * boost
	var color := leaf_colors[_rng.randi() % leaf_colors.size()] if not leaf_colors.is_empty() else Color.GREEN
	color = color * _rng.randf_range(0.85, 1.1)
	color.a = 1.0
	var size := Vector3(leaf_size.x, leaf_size.y, leaf_size.x) * _rng.randf_range(0.75, 1.25)
	_leaves.append({
		"pos": position + side * _rng.randf_range(0.05, 0.2) + Vector3.UP * _rng.randf_range(0.08, 0.3),
		"vel": velocity,
		"axis": Vector3(_rng.randf_range(-1, 1), _rng.randf_range(-1, 1), _rng.randf_range(-1, 1)).normalized(),
		"angle": _rng.randf() * TAU,
		"spin": _rng.randf_range(6.0, 14.0) * (1.0 if _rng.randf() < 0.5 else -1.0),
		"age": 0.0,
		"life": _rng.randf_range(leaf_lifetime.x, leaf_lifetime.y),
		"size": size,
		"color": color,
	})


func _update_leaves(delta: float) -> void:
	if _leaf_mmi == null:
		return
	var mm := _leaf_mmi.multimesh
	var i := 0
	while i < _leaves.size():
		var leaf: Dictionary = _leaves[i]
		leaf.age += delta
		if leaf.age >= leaf.life:
			_leaves.remove_at(i)
			continue
		var vel: Vector3 = leaf.vel
		vel.y -= leaf_gravity * delta
		vel *= 1.0 / (1.0 + leaf_drag * delta)
		leaf.vel = vel
		leaf.pos += vel * delta
		leaf.angle += leaf.spin * delta
		i += 1
	mm.visible_instance_count = _leaves.size()
	for n in _leaves.size():
		var leaf: Dictionary = _leaves[n]
		var t: float = leaf.age / leaf.life
		# Crece rápido al salir y se encoge al final (sin transparencias).
		var s: float = smoothstep(0.0, 0.12, t) * (1.0 - smoothstep(0.7, 1.0, t))
		var basis := Basis(leaf.axis, leaf.angle).scaled(leaf.size * maxf(s, 0.001))
		mm.set_instance_transform(n, Transform3D(basis, leaf.pos))
		mm.set_instance_color(n, leaf.color)
