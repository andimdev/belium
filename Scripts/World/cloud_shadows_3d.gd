@tool
class_name CloudShadows3D
extends Node3D
## Sombras de nubes que siguen a las nubes de Sky3D.
##
## Crea un quad de pantalla completa (como la niebla de Sky3D) con Shaders/cloud_shadows.gdshader
## y cada frame le copia desde el material del cielo: forma del ruido, cobertura, grosor, absorcion,
## viento de cumulus y cirros, y la direccion/energia del sol y la luna. Asi la sombra cambia sola
## cuando cambian las nubes, la hora o el viento de Sky3D, de dia y de noche.

const SHADER: Shader = preload("res://Shaders/cloud_shadows.gdshader")

## WorldEnvironment con el script Sky3D.
@export_node_path("WorldEnvironment") var sky_path: NodePath = NodePath("../Sky"):
	set(value):
		sky_path = value
		_sky = null

@export var enabled: bool = true:
	set(value):
		enabled = value
		_update_visibility()

@export_group("Forma")
## Altura (m) de la capa de nubes. Mas alta = sombras mas grandes y mas desplazadas cuando el sol esta bajo.
@export_range(10.0, 400.0, 0.5, "suffix:m") var cloud_altitude: float = 60.0:
	set(v): cloud_altitude = v; _set_param("cloud_altitude", v)
## Multiplica el detalle del patron en el suelo (>1 nubes mas pequenas). 1 = escala fisica fiel a la altura; 2 se ve mejor con la camara del juego.
@export_range(0.1, 8.0, 0.01) var pattern_scale: float = 2.0:
	set(v): pattern_scale = v; _set_param("pattern_scale", v)
## Velocidad de las sombras respecto al viento de Sky3D (1 = igual que las nubes del cielo).
@export_range(0.0, 20.0, 0.01) var speed_multiplier: float = 1.0

@export_group("Aspecto")
## Oscurecimiento maximo de dia (0..1). Bajo = muy transparente.
@export_range(0.0, 1.0, 0.01) var day_strength: float = 0.50:
	set(v): day_strength = v; _set_param("day_strength", v)
## Oscurecimiento maximo con luz de luna.
@export_range(0.0, 1.0, 0.01) var night_strength: float = 0.30:
	set(v): night_strength = v; _set_param("night_strength", v)
## Tono de la sombra (azulado = estilo animado). Blanco = sombra gris neutra.
@export var shadow_tint: Color = Color(0.52, 0.60, 0.80):
	set(v): shadow_tint = v; _set_param("shadow_tint", v)
## 0 = difusa realista, 1 = mancha de borde limpio tipo dibujo animado.
@export_range(0.0, 1.0, 0.01) var stylize: float = 0.70:
	set(v): stylize = v; _set_param("stylize", v)
@export_range(0.0, 1.0, 0.01) var edge_low: float = 0.12:
	set(v): edge_low = v; _set_param("edge_low", v)
@export_range(0.0, 1.0, 0.01) var edge_high: float = 0.62:
	set(v): edge_high = v; _set_param("edge_high", v)
## Velo de los cirros (nubes altas y finas).
@export_range(0.0, 1.0, 0.01) var cirrus_strength: float = 0.12:
	set(v): cirrus_strength = v; _set_param("cirrus_strength", v)
## Cuanto oscurece las caras que no miran al sol (paredes de espaldas, sprite del personaje).
@export_range(0.0, 1.0, 0.01) var back_face_strength: float = 0.35:
	set(v): back_face_strength = v; _set_param("back_face_strength", v)
@export_range(10.0, 2000.0, 1.0, "suffix:m") var max_distance: float = 400.0:
	set(v): max_distance = v; _set_param("max_distance", v)
## Diagnostico: pinta de morado donde caen las sombras (amarillo = no encuentra sol ni luna activos).
@export var debug_mask: bool = false:
	set(v): debug_mask = v; _set_param("debug_mask", v)
## Prioridad del quad: despues del agua (0) y antes de la niebla de Sky3D (100).
@export_range(-128, 127) var render_priority: int = 90:
	set(v):
		render_priority = v
		if _material:
			_material.render_priority = v

var _sky: Node
var _mesh: MeshInstance3D
var _material: ShaderMaterial
var _wind_offset := Vector2.ZERO
var _last_sky_wind := Vector2.ZERO
var _has_last_wind := false
## La calidad «Bajo» de las Opciones las quita (autoload Graficos).
var _allowed := true

const COPIED_PARAMS: PackedStringArray = [
	"cumulus_visible", "cumulus_coverage", "cumulus_thickness", "cumulus_absorption",
	"cumulus_noise_freq", "cumulus_size", "cumulus_texture",
	"cirrus_visible", "cirrus_coverage", "cirrus_thickness", "cirrus_uv",
	"cirrus_position1", "cirrus_position2", "cirrus_texture",
]


func _ready() -> void:
	_build()
	var graphics := get_node_or_null(^"/root/Graficos")
	if graphics != null and not Engine.is_editor_hint():
		graphics.connect(&"QualityChanged", func(_id: String) -> void: _follow_quality(graphics))
		_follow_quality(graphics)


func _follow_quality(graphics: Node) -> void:
	_allowed = graphics.call(&"HasCloudShadows")
	_update_visibility()


func _update_visibility() -> void:
	if _mesh:
		_mesh.visible = enabled and _allowed


func _exit_tree() -> void:
	_has_last_wind = false


func _build() -> void:
	if _mesh:
		return
	_material = ShaderMaterial.new()
	_material.shader = SHADER
	_material.render_priority = render_priority
	var quad := QuadMesh.new()
	quad.size = Vector2(2.0, 2.0)
	_mesh = MeshInstance3D.new()
	_mesh.name = "_CloudShadowQuad"
	_mesh.mesh = quad
	_mesh.material_override = _material
	_mesh.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	_mesh.gi_mode = GeometryInstance3D.GI_MODE_DISABLED
	_mesh.custom_aabb = AABB(Vector3(-1e31, -1e31, -1e31), Vector3(2e31, 2e31, 2e31))
	_mesh.visible = enabled and _allowed
	add_child(_mesh, false, Node.INTERNAL_MODE_FRONT)
	# Vuelca los ajustes actuales al material.
	for p in ["cloud_altitude", "pattern_scale", "day_strength", "night_strength", "shadow_tint",
			"stylize", "edge_low", "edge_high", "cirrus_strength", "back_face_strength", "max_distance", "debug_mask"]:
		_set_param(p, get(p))


func _set_param(param: String, value: Variant) -> void:
	if _material:
		_material.set_shader_parameter(param, value)


func _get_sky() -> Node:
	if not is_instance_valid(_sky):
		_sky = get_node_or_null(sky_path)
	return _sky


func _process(delta: float) -> void:
	if not enabled or not _allowed or not _material:
		return
	var sky := _get_sky()
	if sky == null:
		_warn_once("CloudShadows: no encuentro el nodo Sky3D en sky_path (%s)." % sky_path)
		return
	var sky_mat: ShaderMaterial = sky.get("sky_material")
	if sky_mat == null and sky is WorldEnvironment and sky.environment and sky.environment.sky:
		sky_mat = sky.environment.sky.sky_material as ShaderMaterial
	if sky_mat == null:
		_warn_once("CloudShadows: Sky3D no tiene material de cielo todavia.")
		return

	# Forma de las nubes: exactamente los mismos parametros que el cielo.
	for p in COPIED_PARAMS:
		_material.set_shader_parameter(p, sky_mat.get_shader_parameter(p))
	var clouds_on: bool = sky.get("clouds_enabled") if sky.get("clouds_enabled") != null else true
	if not clouds_on:
		_material.set_shader_parameter("cumulus_visible", false)
		_material.set_shader_parameter("cirrus_visible", false)

	# Viento: se sigue el desplazamiento de Sky3D (con multiplicador opcional, sin saltos).
	var sky_wind = sky_mat.get_shader_parameter("cumulus_position")
	if sky_wind is Vector2:
		if not _has_last_wind:
			_wind_offset = sky_wind * speed_multiplier
			_has_last_wind = true
		else:
			_wind_offset += (sky_wind - _last_sky_wind) * speed_multiplier
		_last_sky_wind = sky_wind
	_material.set_shader_parameter("cumulus_position", _wind_offset)

	# Sol y luna: direccion hacia el astro y peso segun su energia actual.
	var sun: DirectionalLight3D = sky.get("sun")
	var moon: DirectionalLight3D = sky.get("moon")
	if sun == null:
		sun = sky.get_node_or_null("SunLight")
	if moon == null:
		moon = sky.get_node_or_null("MoonLight")
	_set_light(sun, "sun", _max_energy(sky, "sun_energy", 1.0))
	_set_light(moon, "moon", _max_energy(sky, "moon_energy", 0.3))


func _max_energy(sky: Node, prop: String, fallback: float) -> float:
	var v = sky.get(prop)
	return maxf(float(v) if v != null else fallback, 0.001)


func _set_light(light: DirectionalLight3D, prefix: String, max_energy: float) -> void:
	if light == null or not light.is_visible_in_tree():
		_material.set_shader_parameter(prefix + "_weight", 0.0)
		return
	var dir: Vector3 = light.global_transform.basis.z.normalized()
	var w: float = clampf(light.light_energy / max_energy, 0.0, 1.0)
	if dir.y <= 0.0:
		w = 0.0
	_material.set_shader_parameter(prefix + "_direction", dir)
	_material.set_shader_parameter(prefix + "_weight", w)


var _warned := false

func _warn_once(msg: String) -> void:
	if not _warned:
		_warned = true
		push_warning(msg)
