class_name WindLines3D
extends Node3D

## Líneas de viento alrededor del jugador: trazos blanquecinos, finos, ondulados
## y transparentes que siguen la dirección del viento global.
##
## Cantidad, velocidad, largo, ondulación y brusquedad salen del estado actual
## del autoload `Viento` (Resources/Wind/*.tres), así que cambian solas al pasar
## de brisa nocturna a brisa moderada o a tormenta. Aquí solo se ajusta lo que
## depende del mapa: el área, la altura, el color y multiplicadores.
##
## Todo el movimiento ocurre en `Shaders/wind_lines.gdshader` (una MultiMesh,
## una llamada de dibujo). Se pone una vez por mapa, como hijo de la raíz.

const SHADER_PATH := "res://Shaders/wind_lines.gdshader"
const SEGMENTS := 32

## Nodo al que siguen las líneas (normalmente el jugador). Vacío = cámara activa.
@export var target_path: NodePath
## Tamaño del área con líneas alrededor del objetivo (X, Z del mundo), en metros.
## Debe ser algo mayor que lo que ve la cámara para que no se note el reciclaje.
@export var area_size := Vector2(40.0, 40.0)
## Altura de las líneas sobre el objetivo (mín., máx.), en metros.
@export var height_range := Vector2(0.6, 3.2)
## Máximo de líneas que se pueden dibujar (el estado pide menos).
@export_range(1, 256, 1) var max_lines := 96
@export var line_color := Color(0.93, 0.97, 1.0, 1.0)
## Brillo propio (para que se lean de noche). 0 = solo luz de la escena.
@export_range(0.0, 2.0, 0.01) var emission_strength := 0.25
## Multiplicadores para este mapa (1 = lo que diga el estado del viento).
@export_range(0.0, 3.0, 0.01) var amount_multiplier := 1.0
@export_range(0.0, 3.0, 0.01) var opacity_multiplier := 1.0
@export_range(0.0, 3.0, 0.01) var width_multiplier := 1.0
## Distancia entre dos crestas de la onda, en metros. Es la misma con cualquier viento: si cambiara con él, las líneas
## se retorcerían durante la transición.
@export_range(0.5, 20.0, 0.1) var wave_length := 8.0
## Las líneas se desvanecen al acercarse a menos de esta distancia de la cámara.
@export_range(0.0, 20.0, 0.1) var near_fade := 4.0

var _instance: MultiMeshInstance3D
var _material: ShaderMaterial
var _target: Node3D


func _ready() -> void:
	top_level = true
	_material = ShaderMaterial.new()
	_material.shader = load(SHADER_PATH) as Shader
	var multimesh := MultiMesh.new()
	multimesh.transform_format = MultiMesh.TRANSFORM_3D
	multimesh.mesh = _build_strip_mesh()
	multimesh.instance_count = max_lines
	for i in max_lines:
		multimesh.set_instance_transform(i, Transform3D.IDENTITY)
	_instance = MultiMeshInstance3D.new()
	_instance.name = "Lines"
	_instance.multimesh = multimesh
	_instance.material_override = _material
	_instance.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	_instance.gi_mode = GeometryInstance3D.GI_MODE_DISABLED
	# El shader coloca los vértices en el mundo: la caja de culling cubre el área.
	_instance.custom_aabb = AABB(
		Vector3(-area_size.x, -2.0, -area_size.y),
		Vector3(area_size.x * 2.0, height_range.y + 6.0, area_size.y * 2.0)
	)
	add_child(_instance)
	_target = get_node_or_null(target_path) as Node3D


func _process(_delta: float) -> void:
	var center := _get_center()
	global_position = center
	# Sin tipo: el autoload es un script sin class_name.
	var wind = get_node_or_null(^"/root/Viento")
	if wind == null:
		_instance.visible = false
		return
	_instance.visible = wind.line_visibility > 0.01
	if not _instance.visible:
		return
	var amount := minf(wind.get_value(&"line_count") * amount_multiplier, float(max_lines))
	_material.set_shader_parameter(&"line_amount", amount)
	_material.set_shader_parameter(&"line_length", wind.get_value(&"line_length"))
	_material.set_shader_parameter(&"line_width", wind.get_value(&"line_width") * width_multiplier)
	_material.set_shader_parameter(&"line_opacity", wind.get_value(&"line_opacity") * opacity_multiplier * wind.line_visibility)
	_material.set_shader_parameter(&"line_cycles", wind.line_cycles)
	_material.set_shader_parameter(&"wave_amplitude", wind.get_value(&"line_wave_amplitude"))
	_material.set_shader_parameter(&"wave_length", wave_length)
	_material.set_shader_parameter(&"wave_phase", wind.line_wave_phase)
	_material.set_shader_parameter(&"jitter", wind.get_value(&"line_jitter"))
	_material.set_shader_parameter(&"line_offset", wind.line_offset)
	_material.set_shader_parameter(&"line_time", wind.line_time)
	_material.set_shader_parameter(&"area_center", center)
	_material.set_shader_parameter(&"area_size", area_size)
	_material.set_shader_parameter(&"height_range", height_range)
	_material.set_shader_parameter(&"line_color", line_color)
	_material.set_shader_parameter(&"emission_strength", emission_strength)
	_material.set_shader_parameter(&"near_fade", near_fade)


func _get_center() -> Vector3:
	if _target != null and is_instance_valid(_target):
		return _target.global_position
	var camera := get_viewport().get_camera_3d()
	if camera != null:
		return camera.global_position
	return global_position


## Tira de 2 × (SEGMENTS + 1) vértices. UV.x = a lo largo (0 cola, 1 cabeza),
## UV.y = a lo ancho. La posición real la calcula el shader.
func _build_strip_mesh() -> ArrayMesh:
	var vertices := PackedVector3Array()
	var uvs := PackedVector2Array()
	var normals := PackedVector3Array()
	var indices := PackedInt32Array()
	for i in SEGMENTS + 1:
		var u := float(i) / float(SEGMENTS)
		for side in 2:
			vertices.append(Vector3(u, 0.0, float(side)))
			uvs.append(Vector2(u, float(side)))
			normals.append(Vector3.UP)
	for i in SEGMENTS:
		var a := i * 2
		indices.append_array(PackedInt32Array([a, a + 1, a + 2, a + 1, a + 3, a + 2]))
	var arrays := []
	arrays.resize(Mesh.ARRAY_MAX)
	arrays[Mesh.ARRAY_VERTEX] = vertices
	arrays[Mesh.ARRAY_NORMAL] = normals
	arrays[Mesh.ARRAY_TEX_UV] = uvs
	arrays[Mesh.ARRAY_INDEX] = indices
	var mesh := ArrayMesh.new()
	mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
	return mesh
