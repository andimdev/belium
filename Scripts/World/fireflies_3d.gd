@tool
class_name Fireflies3D
extends Node3D
## Luciernagas nocturnas que siguen la hora de Sky3D.
##
## - Aparecen poco a poco desde [member start_hour] (19:00) y se van hacia [member end_hour] (06:00).
## - Son algo mas abundantes cuando no hay luna (luna nueva o bajo el horizonte): se lee la energia
##   real de MoonLight, que Sky3D ya calcula con la altura y la fase de la luna.
## - Todas se dibujan en un solo MultiMesh (un draw call). Cada una proyecta un decal emisivo sobre
##   el suelo (capa de render 20 "Ground Decals", la misma del camino de tierra), que es casi gratis.
##   Solo las [member real_light_count] mas cercanas al jugador llevan una OmniLight3D sin sombra,
##   para iluminar tambien la hierba, las paredes y a Cynthia.
## - Movimiento: deriva suave en x/y/z + piruetas ocasionales + tirones breves, combinables.
## - Brillo: sube y baja suavemente en ciclos aleatorios de [member pulse_min_seconds] a
##   [member pulse_max_seconds] segundos (3 a 15 s).
##
## Se mueven en una caja de [member area_size] m alrededor del jugador: cuando una sale por un borde
## entra por el opuesto, asi parece que hay luciernagas en todo el mapa con un numero fijo.

const SHADER: Shader = preload("res://Shaders/fireflies.gdshader")
const GROUND_LAYER_MASK := 1 << 19 # capa 20 "Ground Decals"
const FIREFLY_GLOW_LAYER := 1 << 18 # capa 19 "Firefly Glow": recibe solo el brillo de las luciernagas

@export var enabled: bool = true:
	set(v):
		enabled = v
		if is_inside_tree():
			_apply_visibility()

## WorldEnvironment con el script Sky3D (hora, sol y luna).
@export_node_path("WorldEnvironment") var sky_path: NodePath = NodePath("../Sky")
## Centro de la nube de luciernagas (normalmente Cynthia).
@export_node_path("Node3D") var player_path: NodePath = NodePath("../World/CynthiaPlayer3D")
@export_node_path("Terrain3D") var terrain_path: NodePath = NodePath("../Terrain")
## Formas de colision donde NO deben aparecer (interior de las casas).
@export var avoid_shapes: Array[NodePath] = []
## Modelos de suelo que no son Terrain3D (estanque, Lago Veraz...). Al empezar se les anade la capa 19
## "Firefly Glow" para que el brillo del suelo pase del terreno al modelo sin corte. No cambia los .glb.
@export var glow_receivers: Array[NodePath] = []
## Superficies de agua (MeshInstance3D). Sobre ellas las luciernagas vuelan por encima del agua y no
## del fondo hundido del terreno. Solo se leen, nunca se modifican.
@export var water_surfaces: Array[NodePath] = []

@export_group("Horario")
## Hora (Sky3D) en que empiezan a salir.
@export_range(0.0, 23.99, 0.01) var start_hour: float = 19.0
## Hora en que ya no queda ninguna.
@export_range(0.0, 23.99, 0.01) var end_hour: float = 6.0
## Horas de juego durante las que van saliendo (o yendose) una a una.
@export_range(0.0, 3.0, 0.05) var stagger_hours: float = 0.6
## Segundos reales que tarda cada una en encenderse o apagarse al llegar o irse.
@export_range(0.1, 10.0, 0.1) var appear_seconds: float = 2.5

@export_group("Cantidad")
## Luciernagas en una noche con luna llena alta.
@export_range(0, 300) var base_count: int = 60:
	set(v):
		base_count = v
		_needs_rebuild = true
## Multiplicador en noches sin luna (1.35 = 35 % mas).
@export_range(1.0, 3.0, 0.01) var moonless_multiplier: float = 1.35:
	set(v):
		moonless_multiplier = v
		_needs_rebuild = true
## Lado de la caja (m) alrededor del jugador donde vuelan.
@export_range(10.0, 200.0, 1.0, "suffix:m") var area_size: float = 56.0

@export_group("Vuelo")
## Altura minima y maxima sobre el suelo.
@export_range(0.1, 5.0, 0.05, "suffix:m") var min_height: float = 0.35
@export_range(0.2, 8.0, 0.05, "suffix:m") var max_height: float = 2.0
## Velocidad con la que se desplaza su punto de paseo.
@export_range(0.0, 3.0, 0.01, "suffix:m/s") var wander_speed: float = 0.35
## Amplitud de la deriva suave (x/z y y).
@export_range(0.0, 3.0, 0.01, "suffix:m") var drift_amplitude: float = 0.7
@export_range(0.0, 2.0, 0.01, "suffix:m") var drift_vertical: float = 0.3
## Cada cuantos segundos (rango) hace una pirueta. 0 en ambos = nunca.
@export var pirouette_interval: Vector2 = Vector2(5.0, 16.0)
@export var pirouette_radius: Vector2 = Vector2(0.18, 0.5)
## Cada cuantos segundos (rango) da un tiron.
@export var dart_interval: Vector2 = Vector2(2.5, 9.0)
## Fuerza del tiron (m/s iniciales).
@export var dart_strength: Vector2 = Vector2(1.6, 3.6)
## Cuanto las empuja el viento del autoload Viento (0 = nada).
@export_range(0.0, 1.0, 0.01) var wind_influence: float = 0.12

@export_group("Brillo")
## Duracion minima y maxima de cada subida y bajada de brillo.
@export_range(0.5, 30.0, 0.1, "suffix:s") var pulse_min_seconds: float = 3.0
@export_range(0.5, 30.0, 0.1, "suffix:s") var pulse_max_seconds: float = 15.0
## Brillo en reposo (entre pulsos) y en el pico.
@export var rest_brightness: Vector2 = Vector2(0.05, 0.25)
@export var peak_brightness: Vector2 = Vector2(0.65, 1.0)
## Brillo extra en noches sin luna.
@export_range(1.0, 2.0, 0.01) var moonless_brightness: float = 1.15
@export var glow_color: Color = Color(0.74, 1.0, 0.20):
	set(v):
		glow_color = v
		_set_param("glow_color", v)
		_needs_textures = true
@export_range(0.0, 32.0, 0.1) var sprite_energy: float = 7.0:
	set(v):
		sprite_energy = v
		_set_param("energy", v)
@export_range(0.05, 2.0, 0.01, "suffix:m") var sprite_size: float = 0.42

@export_group("Luz sobre el suelo")
## Decal emisivo bajo cada luciernaga (solo afecta a la capa 20: terreno y camino).
@export var ground_glow: bool = true:
	set(v):
		ground_glow = v
		_needs_rebuild = true
@export_range(0.0, 8.0, 0.01) var ground_glow_energy: float = 1.1
## Radio del circulo de luz con la luciernaga pegada al suelo y cuanto crece por metro de altura.
@export_range(0.1, 5.0, 0.01, "suffix:m") var ground_glow_radius: float = 1.1
@export_range(0.0, 3.0, 0.01) var ground_glow_spread: float = 0.55
## Capas que reciben el brillo del suelo.
@export_flags_3d_render var ground_glow_layers: int = GROUND_LAYER_MASK | FIREFLY_GLOW_LAYER

@export_group("Luces reales")
## Cuantas luciernagas (las mas cercanas al jugador) llevan una OmniLight3D sin sombra.
@export_range(0, 16) var real_light_count: int = 5:
	set(v):
		real_light_count = v
		_needs_rebuild = true
@export_range(0.0, 8.0, 0.01) var real_light_energy: float = 0.9
@export_range(0.5, 10.0, 0.1, "suffix:m") var real_light_range: float = 3.2

@export_group("Depuracion")
## Ignora la hora y las muestra siempre (para ajustarlas de dia).
@export var debug_force_night: bool = false
## Fuerza "noche sin luna" (cantidad maxima).
@export var debug_force_moonless: bool = false
## Mostrar en el editor (si no, solo se ven al jugar).
@export var preview_in_editor: bool = false:
	set(v):
		preview_in_editor = v
		if is_inside_tree():
			_apply_visibility()

## Estado leido de Sky3D (solo lectura, util para depurar).
var night_factor: float = 0.0
var moonless_factor: float = 0.0
var active_count: int = 0

var _sky: Node
var _tod: Node
var _moon: DirectionalLight3D
var _player: Node3D
var _terrain: Node
var _wind: Node

var _mm_instance: MultiMeshInstance3D
var _mm: MultiMesh
var _material: ShaderMaterial
var _decals: Array[Decal] = []
var _decal_tex: GradientTexture2D
var _lights: Array[OmniLight3D] = []
var _light_slot_idx: PackedInt32Array = PackedInt32Array()
var _light_slot_fade: PackedFloat32Array = PackedFloat32Array()
var _light_timer := 0.0

var _needs_rebuild := true
var _needs_textures := true
var _time := 0.0
var _frame := 0
var _avoid_aabbs: Array[AABB] = []
var _rng := RandomNumberGenerator.new()

# Datos por luciernaga (arrays paralelos, mas rapido que objetos en GDScript).
var _n := 0
var _home: PackedVector3Array # x, z = punto de paseo; y = altura deseada sobre el suelo
var _heading: PackedFloat32Array
var _ground: PackedFloat32Array
var _phase: PackedVector3Array
var _freq: PackedVector3Array
var _rank: PackedFloat32Array # orden de aparicion por cantidad (0..1)
var _in_offset: PackedFloat32Array # horas tras start_hour en que llega
var _out_offset: PackedFloat32Array # horas antes de end_hour en que se va
var _presence: PackedFloat32Array # 0..1 suavizado
var _personality: PackedVector3Array # x = gusto por piruetas, y = por tirones, z = calidez del tono
var _pulse_t: PackedFloat32Array
var _pulse_len: PackedFloat32Array
var _pulse_from: PackedFloat32Array
var _pulse_to: PackedFloat32Array
var _pulse_peak: PackedFloat32Array
var _brightness: PackedFloat32Array
var _pir_timer: PackedFloat32Array
var _pir_t: PackedFloat32Array # <0 = sin pirueta
var _pir_len: PackedFloat32Array
var _pir_radius: PackedFloat32Array
var _pir_turns: PackedFloat32Array
var _pir_a: PackedVector3Array
var _pir_b: PackedVector3Array
var _dart_timer: PackedFloat32Array
var _dart_off: PackedVector3Array
var _dart_vel: PackedVector3Array
var _pos: PackedVector3Array


func _ready() -> void:
	_rng.seed = hash(get_path()) if is_inside_tree() else 1
	_collect_avoid_shapes()
	_collect_water()
	_setup_glow_receivers()
	_rebuild()
	_apply_visibility()


func _exit_tree() -> void:
	_needs_rebuild = true


func _active() -> bool:
	return enabled and (not Engine.is_editor_hint() or preview_in_editor)


func _apply_visibility() -> void:
	var on := _active()
	if _mm_instance:
		_mm_instance.visible = on
	for d in _decals:
		d.visible = on and ground_glow
	for l in _lights:
		l.visible = on
	set_process(true)


# --- Construccion -------------------------------------------------------------------------

func _set_param(param: String, value: Variant) -> void:
	if _material:
		_material.set_shader_parameter(param, value)


func _max_count() -> int:
	return int(ceil(base_count * moonless_multiplier))


func _rebuild() -> void:
	_needs_rebuild = false
	for c in get_children(true):
		if c.name.begins_with("_Firefl"):
			remove_child(c)
			c.queue_free()
	_decals.clear()
	_lights.clear()

	_n = _max_count()
	_alloc(_n)

	_material = ShaderMaterial.new()
	_material.shader = SHADER
	# Despues del multiplicado de CloudShadows (90) y antes de la niebla de Sky3D (100).
	_material.render_priority = 95
	_set_param("glow_color", glow_color)
	_set_param("energy", sprite_energy)

	var quad := QuadMesh.new()
	quad.size = Vector2(1.0, 1.0)
	_mm = MultiMesh.new()
	_mm.transform_format = MultiMesh.TRANSFORM_3D
	_mm.use_custom_data = true
	_mm.mesh = quad
	_mm.instance_count = _n
	_mm.visible_instance_count = 0

	_mm_instance = MultiMeshInstance3D.new()
	_mm_instance.name = "_FirefliesSprites"
	_mm_instance.multimesh = _mm
	_mm_instance.material_override = _material
	_mm_instance.top_level = true
	_mm_instance.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	_mm_instance.gi_mode = GeometryInstance3D.GI_MODE_DISABLED
	_mm_instance.custom_aabb = AABB(Vector3(-1e5, -1e5, -1e5), Vector3(2e5, 2e5, 2e5))
	add_child(_mm_instance, false, Node.INTERNAL_MODE_FRONT)
	_mm_instance.global_transform = Transform3D.IDENTITY

	_make_textures()
	if ground_glow:
		for i in _n:
			var d := Decal.new()
			d.name = "_FireflyGlow%d" % i
			d.top_level = true
			d.texture_emission = _decal_tex
			d.modulate = Color.WHITE
			d.albedo_mix = 0.0
			d.normal_fade = 0.35
			d.upper_fade = 0.6
			d.lower_fade = 0.6
			d.cull_mask = ground_glow_layers
			d.distance_fade_enabled = true
			d.distance_fade_begin = 45.0
			d.distance_fade_length = 15.0
			d.sorting_offset = 1.0
			d.visible = false
			add_child(d, false, Node.INTERNAL_MODE_FRONT)
			_decals.append(d)

	_light_slot_idx.resize(real_light_count)
	_light_slot_fade.resize(real_light_count)
	for s in real_light_count:
		var l := OmniLight3D.new()
		l.name = "_FireflyLight%d" % s
		l.top_level = true
		l.light_color = glow_color
		l.light_energy = 0.0
		l.light_specular = 0.15
		l.omni_range = real_light_range
		l.omni_attenuation = 1.6
		l.shadow_enabled = false
		l.distance_fade_enabled = true
		l.distance_fade_begin = 30.0
		l.distance_fade_length = 10.0
		l.visible = false
		add_child(l, false, Node.INTERNAL_MODE_FRONT)
		_lights.append(l)
		_light_slot_idx[s] = -1
		_light_slot_fade[s] = 0.0

	var center := _center()
	for i in _n:
		_spawn(i, center, true)
	_apply_visibility()


func _make_textures() -> void:
	_needs_textures = false
	if _decal_tex == null:
		_decal_tex = GradientTexture2D.new()
		_decal_tex.width = 64
		_decal_tex.height = 64
		_decal_tex.fill = GradientTexture2D.FILL_RADIAL
		_decal_tex.fill_from = Vector2(0.5, 0.5)
		_decal_tex.fill_to = Vector2(1.0, 0.5)
	# La emision del decal usa el RGB (no el alfa): el color va horneado y se apaga a negro.
	var g := Gradient.new()
	var c := glow_color
	g.offsets = PackedFloat32Array([0.0, 0.25, 0.6, 1.0])
	g.colors = PackedColorArray([c, c * 0.55, c * 0.14, Color.BLACK])
	for k in g.colors.size():
		g.colors[k].a = 1.0
	_decal_tex.gradient = g
	for l in _lights:
		l.light_color = glow_color


func _alloc(n: int) -> void:
	for a in ["_home", "_phase", "_freq", "_personality", "_pir_a", "_pir_b", "_dart_off", "_dart_vel", "_pos"]:
		var arr := PackedVector3Array()
		arr.resize(n)
		set(a, arr)
	for a in ["_heading", "_ground", "_rank", "_in_offset", "_out_offset", "_presence", "_pulse_t",
			"_pulse_len", "_pulse_from", "_pulse_to", "_pulse_peak", "_brightness", "_pir_timer",
			"_pir_t", "_pir_len", "_pir_radius", "_pir_turns", "_dart_timer"]:
		var arr := PackedFloat32Array()
		arr.resize(n)
		set(a, arr)
	# Rango de aparicion repartido de forma uniforme (asi la cantidad sube de forma estable).
	var ranks := []
	for i in n:
		ranks.append((float(i) + _rng.randf()) / maxf(float(n), 1.0))
	ranks.shuffle()
	for i in n:
		_rank[i] = ranks[i]


func _spawn(i: int, center: Vector3, first: bool) -> void:
	var half := area_size * 0.5
	var p := Vector3.ZERO
	for _attempt in 8:
		p = Vector3(center.x + _rng.randf_range(-half, half), 0.0, center.z + _rng.randf_range(-half, half))
		if not _is_avoided(p):
			break
	_home[i] = Vector3(p.x, _rng.randf_range(min_height, max_height), p.z)
	_heading[i] = _rng.randf() * TAU
	_ground[i] = _sample_ground(p, center.y)
	_phase[i] = Vector3(_rng.randf() * TAU, _rng.randf() * TAU, _rng.randf() * TAU)
	_freq[i] = Vector3(_rng.randf_range(0.25, 0.6), _rng.randf_range(0.35, 0.9), _rng.randf_range(0.25, 0.6))
	_personality[i] = Vector3(_rng.randf_range(0.3, 1.0), _rng.randf_range(0.3, 1.0), _rng.randf())
	if first:
		_in_offset[i] = _rng.randf() * stagger_hours
		_out_offset[i] = _rng.randf() * stagger_hours
		_presence[i] = 0.0
		var rest := _rng.randf_range(rest_brightness.x, rest_brightness.y)
		_pulse_from[i] = rest
		_brightness[i] = rest
		_new_pulse(i)
		_pulse_t[i] = _rng.randf() * _pulse_len[i]
	_pir_t[i] = -1.0
	_pir_timer[i] = _rand_range(pirouette_interval) / _personality[i].x
	_dart_timer[i] = _rand_range(dart_interval) / _personality[i].y
	_dart_off[i] = Vector3.ZERO
	_dart_vel[i] = Vector3.ZERO


func _rand_range(r: Vector2) -> float:
	return _rng.randf_range(minf(r.x, r.y), maxf(r.x, r.y))


func _new_pulse(i: int) -> void:
	_pulse_t[i] = 0.0
	_pulse_len[i] = _rng.randf_range(minf(pulse_min_seconds, pulse_max_seconds), maxf(pulse_min_seconds, pulse_max_seconds))
	_pulse_to[i] = _rand_range(rest_brightness)
	_pulse_peak[i] = _rand_range(peak_brightness)


func _collect_avoid_shapes() -> void:
	_avoid_aabbs.clear()
	for path in avoid_shapes:
		var cs := get_node_or_null(path) as CollisionShape3D
		if cs == null or cs.shape == null:
			continue
		var box := cs.shape.get_debug_mesh().get_aabb()
		var aabb: AABB = cs.global_transform * box
		_avoid_aabbs.append(aabb.grow(0.4))


func _setup_glow_receivers() -> void:
	# Solo en juego: en el editor no se toca nada que pueda acabar guardado en la escena.
	if Engine.is_editor_hint():
		return
	for path in glow_receivers:
		var n := get_node_or_null(path)
		if n:
			_add_glow_layer(n)


func _add_glow_layer(n: Node) -> void:
	if n is VisualInstance3D:
		var vi := n as VisualInstance3D
		vi.layers = vi.layers | FIREFLY_GLOW_LAYER
	for c in n.get_children():
		_add_glow_layer(c)


var _water_rects: Array[AABB] = []

func _collect_water() -> void:
	_water_rects.clear()
	for path in water_surfaces:
		var w := get_node_or_null(path) as VisualInstance3D
		if w == null:
			continue
		var aabb: AABB = w.global_transform * w.get_aabb()
		_water_rects.append(aabb)


func _is_avoided(p: Vector3) -> bool:
	for a in _avoid_aabbs:
		if p.x > a.position.x and p.x < a.end.x and p.z > a.position.z and p.z < a.end.z:
			return true
	return false


# --- Lectura del mundo --------------------------------------------------------------------

func _center() -> Vector3:
	if not is_instance_valid(_player):
		_player = get_node_or_null(player_path) as Node3D
	if _player:
		return _player.global_position
	return global_position


func _sample_ground(p: Vector3, fallback: float) -> float:
	if not is_instance_valid(_terrain):
		_terrain = get_node_or_null(terrain_path)
	if _terrain:
		var data = _terrain.get("data")
		if data:
			var h: float = data.get_height(Vector3(p.x, 0.0, p.z))
			if not is_nan(h) and absf(h) < 1e6:
				return _over_water(p, h)
	return _over_water(p, fallback)


## Si el punto esta sobre un agua, el "suelo" es la superficie del agua (no el fondo).
func _over_water(p: Vector3, h: float) -> float:
	for a in _water_rects:
		if p.x > a.position.x and p.x < a.end.x and p.z > a.position.z and p.z < a.end.z:
			h = maxf(h, a.end.y)
	return h


func _read_sky() -> void:
	if not is_instance_valid(_sky):
		_sky = get_node_or_null(sky_path)
		_tod = null
		_moon = null
	if _sky == null:
		night_factor = 1.0 if debug_force_night else 0.0
		moonless_factor = 1.0
		return
	if not is_instance_valid(_tod):
		_tod = _sky.get("tod")
		if _tod == null:
			_tod = _sky.get_node_or_null("TimeOfDay")
	if not is_instance_valid(_moon):
		_moon = _sky.get("moon")
		if _moon == null:
			_moon = _sky.get_node_or_null("MoonLight")
	var hour: float = 0.0
	if _tod:
		hour = float(_tod.get("current_time"))
	else:
		hour = float(_sky.get("current_time"))
	_hour = hour

	# Luz de luna 0..1: Sky3D ya multiplica la energia por la altura y la fase de la luna.
	var moon_light := 0.0
	if _moon and _moon.is_visible_in_tree():
		var max_e := 0.3
		var dome = _sky.get("sky")
		if dome and dome.get("moon_light_energy") != null:
			max_e = float(dome.get("moon_light_energy"))
		elif _sky.get("moon_energy") != null:
			max_e = float(_sky.get("moon_energy"))
		moon_light = clampf(_moon.light_energy / maxf(max_e, 0.001), 0.0, 1.0)
	moonless_factor = 1.0 - smoothstep(0.05, 0.6, moon_light)
	if debug_force_moonless:
		moonless_factor = 1.0

var _hour := 0.0


## Horas transcurridas desde start_hour y duracion total de la noche.
func _night_clock() -> Vector2:
	var length := fposmod(end_hour - start_hour, 24.0)
	var since := fposmod(_hour - start_hour, 24.0)
	return Vector2(since, length)


# --- Simulacion ---------------------------------------------------------------------------

func _process(delta: float) -> void:
	if _needs_rebuild or _mm == null:
		_rebuild()
	if _needs_textures:
		_make_textures()
	if not _active():
		return
	delta = minf(delta, 0.1)
	_time += delta
	_frame += 1
	_read_sky()
	if not is_instance_valid(_wind):
		_wind = get_node_or_null("/root/Viento")

	var clock := _night_clock()
	var desired := lerpf(float(base_count), float(base_count) * moonless_multiplier, moonless_factor)
	var rank_limit := desired / maxf(float(_n), 1.0)
	var bright_mult := lerpf(1.0, moonless_brightness, moonless_factor)
	var center := _center()
	var half := area_size * 0.5
	var wind := Vector3.ZERO
	if _wind and _wind.has_method("get_wind_vector"):
		wind = _wind.get_wind_vector() * wind_influence
	var appear_step := delta / maxf(appear_seconds, 0.01)

	var count := 0
	var nf := 0.0
	for i in _n:
		# Presencia: cada una llega y se va a su propia hora, y la cantidad depende de la luna.
		var wants := _rank[i] < rank_limit
		if not debug_force_night:
			wants = wants and clock.x >= _in_offset[i] and clock.x <= clock.y - _out_offset[i]
		var pres := move_toward(_presence[i], 1.0 if wants else 0.0, appear_step)
		_presence[i] = pres
		if pres <= 0.0:
			continue
		nf = maxf(nf, pres)
		_step_firefly(i, delta, center, half, wind)

		var b := _pulse(i, delta) * pres * bright_mult
		_brightness[i] = b
		var p := _pos[i]
		_mm.set_instance_transform(count, Transform3D(Basis.IDENTITY, p))
		_mm.set_instance_custom_data(count, Color(b, float(i % 97) / 97.0,
				sprite_size * (0.85 + 0.3 * _personality[i].z), _personality[i].z))
		if ground_glow and i < _decals.size():
			_update_decal(_decals[i], p, _ground[i], b)
		count += 1
	_mm.visible_instance_count = count
	active_count = count
	night_factor = nf

	# Decals de las que no estan.
	if ground_glow:
		for i in mini(_n, _decals.size()):
			if _presence[i] <= 0.0 and _decals[i].visible:
				_decals[i].visible = false

	_update_lights(delta, center)


func _step_firefly(i: int, dt: float, center: Vector3, half: float, wind: Vector3) -> void:
	var t := _time
	var home := _home[i]

	# 1) Paseo: el punto de paseo avanza con un rumbo que gira poco a poco.
	_heading[i] += (sin(t * 0.37 + _phase[i].x * 3.0) * 0.9 + _rng.randf_range(-0.6, 0.6)) * dt
	var speed := wander_speed * (0.6 + 0.4 * sin(t * 0.21 + _phase[i].y))
	home.x += cos(_heading[i]) * speed * dt + wind.x * dt
	home.z += sin(_heading[i]) * speed * dt + wind.z * dt
	# Altura deseada que sube y baja muy lento dentro del rango.
	var hmid := (min_height + max_height) * 0.5
	var hamp := (max_height - min_height) * 0.5
	home.y = hmid + hamp * sin(t * 0.07 * _freq[i].y + _phase[i].z)

	# Si sale de la caja alrededor del jugador, entra por el lado opuesto.
	var wrapped := false
	if home.x - center.x > half: home.x -= area_size; wrapped = true
	elif home.x - center.x < -half: home.x += area_size; wrapped = true
	if home.z - center.z > half: home.z -= area_size; wrapped = true
	elif home.z - center.z < -half: home.z += area_size; wrapped = true
	if wrapped and _is_avoided(home):
		home.x += _rng.randf_range(-3.0, 3.0)
		home.z += _rng.randf_range(-3.0, 3.0)
	_home[i] = home

	# Suelo: se consulta cada 4 frames (repartido) o al envolver.
	if wrapped or (i + _frame) % 4 == 0:
		var g := _sample_ground(home, center.y)
		_ground[i] = g if wrapped else lerpf(_ground[i], g, 0.5)

	# 2) Deriva suave en x/y/z (dos armonicos por eje).
	var ph := _phase[i]
	var fr := _freq[i]
	var drift := Vector3(
		sin(t * fr.x + ph.x) + 0.4 * sin(t * fr.x * 2.3 + ph.y),
		(sin(t * fr.y + ph.y) + 0.35 * sin(t * fr.y * 2.7 + ph.z)) * (drift_vertical / maxf(drift_amplitude, 0.001)),
		sin(t * fr.z + ph.z) + 0.4 * sin(t * fr.z * 1.9 + ph.x)
	) * drift_amplitude

	# 3) Pirueta: un bucle completo en un plano inclinado, que empieza y termina en el sitio.
	var pir := Vector3.ZERO
	if _pir_t[i] >= 0.0:
		_pir_t[i] += dt
		var u := clampf(_pir_t[i] / _pir_len[i], 0.0, 1.0)
		var e := u * u * (3.0 - 2.0 * u)
		var ang := TAU * _pir_turns[i] * e
		pir = (_pir_a[i] * (cos(ang) - 1.0) + _pir_b[i] * sin(ang)) * _pir_radius[i]
		if u >= 1.0:
			_pir_t[i] = -1.0
			_pir_timer[i] = _rand_range(pirouette_interval) / _personality[i].x
	elif pirouette_interval.y > 0.0:
		_pir_timer[i] -= dt
		if _pir_timer[i] <= 0.0:
			_start_pirouette(i)

	# 4) Tiron: impulso corto con muelle amortiguado (sale disparada y se frena).
	if dart_interval.y > 0.0:
		_dart_timer[i] -= dt
		if _dart_timer[i] <= 0.0:
			var dir := Vector3(_rng.randf_range(-1, 1), _rng.randf_range(-0.5, 0.7), _rng.randf_range(-1, 1)).normalized()
			_dart_vel[i] += dir * _rand_range(dart_strength)
			# Parte del tiron se queda: cambia de sitio de verdad.
			_home[i] += Vector3(dir.x, 0.0, dir.z) * 0.25
			_dart_timer[i] = _rand_range(dart_interval) / _personality[i].y
	var off := _dart_off[i]
	var vel := _dart_vel[i]
	var acc := -off * 38.0 - vel * 8.5
	vel += acc * dt
	off += vel * dt
	_dart_off[i] = off
	_dart_vel[i] = vel

	var p := Vector3(home.x, _ground[i] + home.y, home.z) + drift + pir + off
	p.y = maxf(p.y, _ground[i] + 0.15)
	_pos[i] = p


func _start_pirouette(i: int) -> void:
	_pir_t[i] = 0.0
	_pir_len[i] = _rng.randf_range(0.9, 2.2)
	_pir_turns[i] = 1.0 if _rng.randf() < 0.7 else 2.0
	_pir_radius[i] = _rand_range(pirouette_radius)
	# Plano del bucle: entre horizontal y vertical, con orientacion aleatoria.
	var yaw := _rng.randf() * TAU
	var tilt := _rng.randf_range(0.2, 1.4)
	var a := Vector3(cos(yaw), 0.0, sin(yaw))
	var side := Vector3(-sin(yaw), 0.0, cos(yaw))
	var b := (side * cos(tilt) + Vector3.UP * sin(tilt)).normalized()
	if _rng.randf() < 0.5:
		b = -b
	_pir_a[i] = a
	_pir_b[i] = b


## Brillo: sube y baja suavemente una vez por ciclo; cada ciclo dura entre 3 y 15 s.
func _pulse(i: int, dt: float) -> float:
	_pulse_t[i] += dt
	var plen := _pulse_len[i]
	if _pulse_t[i] >= plen:
		_pulse_from[i] = _pulse_to[i]
		_new_pulse(i)
		plen = _pulse_len[i]
	var u := clampf(_pulse_t[i] / plen, 0.0, 1.0)
	var rest := lerpf(_pulse_from[i], _pulse_to[i], u * u * (3.0 - 2.0 * u))
	var bump := sin(PI * u)
	bump *= bump
	return rest + (maxf(_pulse_peak[i] - rest, 0.0)) * bump


func _update_decal(d: Decal, p: Vector3, ground: float, b: float) -> void:
	var h := maxf(p.y - ground, 0.0)
	var r := ground_glow_radius + h * ground_glow_spread
	# Mas cerca del suelo = mas intenso; la luz se reparte al subir.
	var e := ground_glow_energy * b * (1.0 / (1.0 + h * 0.6))
	if e < 0.004:
		if d.visible:
			d.visible = false
		return
	if not d.visible:
		d.visible = true
	d.size = Vector3(r * 2.0, 3.0, r * 2.0)
	d.global_position = Vector3(p.x, ground + 0.4, p.z)
	d.emission_energy = e


func _update_lights(delta: float, center: Vector3) -> void:
	if _lights.is_empty():
		return
	# Cada 0.3 s se revisa que luciernagas son las mas cercanas al jugador.
	_light_timer -= delta
	if _light_timer <= 0.0:
		_light_timer = 0.3
		var cand: Array = []
		for i in _n:
			if _presence[i] > 0.2:
				var dp := _pos[i] - center
				cand.append([dp.length_squared(), i])
		cand.sort_custom(func(a, b): return a[0] < b[0])
		var keep := {}
		var limit := mini(cand.size(), _lights.size() + 2)
		for k in limit:
			keep[cand[k][1]] = true
		var used := {}
		for s in _lights.size():
			var idx := _light_slot_idx[s]
			if idx >= 0 and not keep.has(idx):
				_light_slot_idx[s] = -(idx + 2) # marcado para apagarse
			elif idx >= 0:
				used[idx] = true
		for s in _lights.size():
			if _light_slot_idx[s] == -1:
				for k in mini(cand.size(), _lights.size()):
					var ci: int = cand[k][1]
					if not used.has(ci):
						_light_slot_idx[s] = ci
						used[ci] = true
						break

	for s in _lights.size():
		var l := _lights[s]
		var idx := _light_slot_idx[s]
		var target := 1.0 if idx >= 0 else 0.0
		_light_slot_fade[s] = move_toward(_light_slot_fade[s], target, delta * 2.5)
		var fi := idx if idx >= 0 else (-idx - 2 if idx <= -2 else -1)
		if idx <= -2 and _light_slot_fade[s] <= 0.0:
			_light_slot_idx[s] = -1
			fi = -1
		if fi < 0 or fi >= _n or _light_slot_fade[s] <= 0.0:
			if l.visible:
				l.visible = false
			continue
		if not l.visible:
			l.visible = true
		l.global_position = _pos[fi]
		l.omni_range = real_light_range
		l.light_energy = real_light_energy * _brightness[fi] * _light_slot_fade[s]
