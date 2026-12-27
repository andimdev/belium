extends Node

## Viento global de Belium. Autoload «Viento».
##
## Tiene tres estados (brisa nocturna, brisa moderada y tormenta). Al cambiar de
## estado mezcla suavemente todos los valores durante `transition_time` segundos.
## Cada fotograma publica el viento en uniforms globales de shader, así que
## cualquier material puede leerlo sin conocer este script:
##
##     global uniform vec2 global_wind_direction;  // dirección XZ normalizada
##     global uniform float global_wind_strength;  // amplitud (1 = brisa moderada)
##     global uniform float global_wind_time;      // tiempo del viento (avanza a `speed`)
##     global uniform float global_wind_gust;      // ráfaga actual (0 = calma)
##     global uniform float global_wind_turbulence;
##
## El autoload «Clima» (Source/Weather) lo lleva según la estación, el tramo del
## día y el clima, con un nivel continuo: 0 brisa nocturna, 1 moderada, 2 tormenta:
##     Viento.set_level(1.6)
##     Viento.set_direction_degrees(135.0)
##
## Las líneas de viento (WindLines3D) leen `get_value()`, `line_offset`, `line_cycles` y `line_wave_phase`.
## Los valores de cada estado se editan en Resources/Wind/*.tres.

signal state_changed(new_state: State, old_state: State)
signal direction_changed(direction: Vector2)

enum State { NIGHT_BREEZE, MODERATE_BREEZE, STORM }

const PRESET_PATHS := {
	State.NIGHT_BREEZE: "res://Resources/Wind/wind_night_breeze.tres",
	State.MODERATE_BREEZE: "res://Resources/Wind/wind_moderate_breeze.tres",
	State.STORM: "res://Resources/Wind/wind_storm.tres",
}

const GLOBAL_DIRECTION := &"global_wind_direction"
const GLOBAL_STRENGTH := &"global_wind_strength"
const GLOBAL_TIME := &"global_wind_time"
const GLOBAL_GUST := &"global_wind_gust"
const GLOBAL_TURBULENCE := &"global_wind_turbulence"

## Estado inicial al arrancar el juego.
var initial_state: State = State.MODERATE_BREEZE
## Segundos que tarda en pasar de un estado a otro. Regla de Andi: entre 2,5 y 5.
var transition_time := 4.0
## Segundos que tarda en girar la dirección del viento.
var direction_transition_time := 4.5

## Camino acumulado de las líneas de viento en el plano XZ (m).
var line_offset := Vector2.ZERO
## Vidas de línea transcurridas: cada unidad renueva todas las líneas una vez.
var line_cycles := 0.0
## Avance acumulado de la onda que recorre cada línea (radianes).
var line_wave_phase := 0.0
## Tiempo real acumulado para las líneas (s).
var line_time := 0.0
## Cuánto se ven las líneas de viento, por encima del estado (0-1). La arena las oculta.
var line_visibility := 1.0
## Tiempo del viento: avanza más rápido cuanto más fuerte es el viento.
var wind_time := 0.0
## Ráfaga actual (ya multiplicada por gust_strength).
var gust := 0.0

var _state: State = State.MODERATE_BREEZE
var _presets: Dictionary = {}
var _current: Dictionary = {}
var _preset_cache: Dictionary = {}
var _level := 1.0
var _level_speed := 0.0
var _target_level := 1.0
var _gust_phase := 0.0
var _direction_angle := deg_to_rad(45.0)
var _target_direction_angle := deg_to_rad(45.0)


func _ready() -> void:
	process_mode = Node.PROCESS_MODE_ALWAYS
	_load_presets()
	_ensure_global_parameters()
	_state = initial_state
	_target_level = float(_state)
	_level = _target_level
	_blend_presets()
	_publish()


func _process(delta: float) -> void:
	_approach_level(delta)

	var turn := 1.0 - exp(-delta * 3.0 / maxf(direction_transition_time, 0.01))
	var previous_angle := _direction_angle
	_direction_angle = lerp_angle(_direction_angle, _target_direction_angle, turn)
	if not is_equal_approx(previous_angle, _direction_angle):
		direction_changed.emit(get_direction())

	# Todo lo que avanza se acumula aquí. Multiplicar un tiempo ya largo por un valor que está cambiando
	# (tiempo × ritmo, tiempo ÷ duración) daría un acelerón enorme durante la transición.
	line_offset += get_direction() * get_value(&"line_speed") * delta
	line_cycles += delta / maxf(get_value(&"line_lifetime"), 0.1)
	line_wave_phase = fposmod(line_wave_phase + delta * get_value(&"line_wave_speed"), TAU * 100.0)
	line_time += delta
	wind_time += delta * get_value(&"speed")
	_gust_phase += delta * get_value(&"gust_frequency") * TAU
	gust = _compute_gust(_gust_phase)
	_publish()


## Cambia el estado del viento. Con `instant` salta sin transición.
func set_state(new_state: State, instant := false) -> void:
	set_level(float(new_state), instant)


## Mezcla los tres estados: 0 = brisa nocturna, 1 = moderada, 2 = tormenta.
## Los valores intermedios quedan entre dos estados (1.6 = ventoso). Se puede llamar en cada fotograma.
func set_level(level: float, instant := false) -> void:
	_target_level = clampf(level, 0.0, 2.0)
	if instant:
		_level = _target_level
		_level_speed = 0.0
		_blend_presets()
		_publish()
	var old_state := _state
	_state = roundi(_target_level) as State
	if old_state != _state:
		state_changed.emit(_state, old_state)


## Nivel actual, a mitad de camino durante una transición.
func get_level() -> float:
	return _level


## Muelle amortiguado: arranca y llega despacio, sin pasarse, y completa el 98 % del cambio en `transition_time`.
func _approach_level(delta: float) -> void:
	if is_equal_approx(_level, _target_level) and absf(_level_speed) < 0.0001:
		return
	var rate := 5.83 / maxf(transition_time, 0.01)
	var gap := _level - _target_level
	var push := (_level_speed + rate * gap) * delta
	var decay := exp(-rate * delta)
	_level_speed = (_level_speed - rate * push) * decay
	_level = _target_level + (gap + push) * decay
	_blend_presets()


func _blend_presets() -> void:
	var lower := mini(floori(_level), 1)
	var from := _preset_values(lower as State)
	var to := _preset_values((lower + 1) as State)
	for key: StringName in from:
		_current[key] = lerpf(from[key], to[key], _level - lower)


func get_state() -> State:
	return _state


func get_state_name() -> String:
	var preset := _presets.get(_state) as WindPreset
	if preset != null and not preset.display_name.is_empty():
		return preset.display_name
	return State.keys()[_state]


## Pasa al siguiente estado (útil para pruebas).
func cycle_state() -> void:
	set_state(((_state + 1) % State.size()) as State)


## Dirección en grados en el plano XZ: 0° = +X (norte del mapa), 90° = +Z.
func set_direction_degrees(degrees: float, instant := false) -> void:
	_target_direction_angle = deg_to_rad(degrees)
	if instant:
		_direction_angle = _target_direction_angle
		_publish()
		direction_changed.emit(get_direction())


## Dirección como vector XZ (x = X del mundo, y = Z del mundo).
func set_direction(direction: Vector2, instant := false) -> void:
	if direction.length_squared() < 0.000001:
		return
	set_direction_degrees(rad_to_deg(direction.angle()), instant)


func get_direction() -> Vector2:
	return Vector2.from_angle(_direction_angle)


func get_direction_degrees() -> float:
	return rad_to_deg(_direction_angle)


## Viento en 3D (dirección × fuerza actual), para partículas, nubes, etc.
func get_wind_vector() -> Vector3:
	var direction := get_direction()
	return Vector3(direction.x, 0.0, direction.y) * get_value(&"strength")


## Valor mezclado actual de una propiedad de WindPreset (p. ej. &"line_count").
func get_value(property: StringName) -> float:
	return float(_current.get(property, 0.0))


func get_preset(state: State) -> WindPreset:
	return _presets.get(state) as WindPreset


func _load_presets() -> void:
	for state: State in PRESET_PATHS:
		var preset := load(PRESET_PATHS[state]) as WindPreset
		if preset == null:
			push_warning("Viento: no se pudo cargar %s; uso valores por defecto." % PRESET_PATHS[state])
			preset = WindPreset.new()
		_presets[state] = preset


func _preset_values(state: State) -> Dictionary:
	if not _preset_cache.has(state):
		var preset := _presets.get(state) as WindPreset
		_preset_cache[state] = (preset if preset != null else WindPreset.new()).to_dictionary()
	return _preset_cache[state]


## Dos o tres ondas lentas superpuestas: ráfagas que suben y bajan sin saltos.
func _compute_gust(phase: float) -> float:
	var wave := (
		sin(phase) * 0.55
		+ sin(phase * 2.37 + 1.3) * 0.3
		+ sin(phase * 5.1 + 4.2) * 0.15
	)
	return get_value(&"gust_strength") * clampf(0.5 + 0.5 * wave, 0.0, 1.0)


## Si project.godot no declara los uniforms globales, se crean aquí para que
## el juego no falle (los shaders sí necesitan que estén en project.godot).
func _ensure_global_parameters() -> void:
	var needed := {
		GLOBAL_DIRECTION: [RenderingServer.GLOBAL_VAR_TYPE_VEC2, get_direction()],
		GLOBAL_STRENGTH: [RenderingServer.GLOBAL_VAR_TYPE_FLOAT, 1.0],
		GLOBAL_TIME: [RenderingServer.GLOBAL_VAR_TYPE_FLOAT, 0.0],
		GLOBAL_GUST: [RenderingServer.GLOBAL_VAR_TYPE_FLOAT, 0.0],
		GLOBAL_TURBULENCE: [RenderingServer.GLOBAL_VAR_TYPE_FLOAT, 0.0],
	}
	for parameter: StringName in needed:
		if not ProjectSettings.has_setting("shader_globals/%s" % parameter):
			push_warning("Viento: falta '%s' en Project Settings > Shader Globals." % parameter)
			RenderingServer.global_shader_parameter_add(
				parameter, needed[parameter][0], needed[parameter][1]
			)


func _publish() -> void:
	RenderingServer.global_shader_parameter_set(GLOBAL_DIRECTION, get_direction())
	RenderingServer.global_shader_parameter_set(GLOBAL_STRENGTH, get_value(&"strength"))
	RenderingServer.global_shader_parameter_set(GLOBAL_TIME, wind_time)
	RenderingServer.global_shader_parameter_set(GLOBAL_GUST, gust)
	RenderingServer.global_shader_parameter_set(GLOBAL_TURBULENCE, get_value(&"turbulence"))
