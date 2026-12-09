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
## Uso desde el futuro sistema de clima:
##     Viento.set_state(Viento.State.STORM)
##     Viento.set_direction_degrees(135.0)
##
## Las líneas de viento (WindLines3D) leen `get_value()` y `line_distance`.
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
## Segundos que tarda en pasar de un estado a otro.
var transition_time := 4.0
## Segundos que tarda en girar la dirección del viento.
var direction_transition_time := 6.0
## Teclas de prueba (solo en builds de depuración): F2 brisa nocturna,
## F3 brisa moderada, F4 tormenta.
var debug_hotkeys := true

## Distancia acumulada que han recorrido las líneas de viento (m).
var line_distance := 0.0
## Tiempo real acumulado para las líneas (s).
var line_time := 0.0
## Tiempo del viento: avanza más rápido cuanto más fuerte es el viento.
var wind_time := 0.0
## Ráfaga actual (ya multiplicada por gust_strength).
var gust := 0.0

var _state: State = State.MODERATE_BREEZE
var _presets: Dictionary = {}
var _current: Dictionary = {}
var _target: Dictionary = {}
var _direction_angle := deg_to_rad(45.0)
var _target_direction_angle := deg_to_rad(45.0)


func _ready() -> void:
	process_mode = Node.PROCESS_MODE_ALWAYS
	_load_presets()
	_ensure_global_parameters()
	_state = initial_state
	_target = _preset_values(_state)
	_current = _target.duplicate()
	_publish()


func _process(delta: float) -> void:
	var blend := 1.0 - exp(-delta * 3.0 / maxf(transition_time, 0.01))
	for key: StringName in _target:
		_current[key] = lerpf(_current[key], _target[key], blend)

	var turn := 1.0 - exp(-delta * 3.0 / maxf(direction_transition_time, 0.01))
	var previous_angle := _direction_angle
	_direction_angle = lerp_angle(_direction_angle, _target_direction_angle, turn)
	if not is_equal_approx(previous_angle, _direction_angle):
		direction_changed.emit(get_direction())

	line_time += delta
	line_distance += delta * get_value(&"line_speed")
	wind_time += delta * get_value(&"speed")
	gust = _compute_gust(line_time)
	_publish()


func _unhandled_input(event: InputEvent) -> void:
	if not debug_hotkeys or not OS.is_debug_build():
		return
	var key := event as InputEventKey
	if key == null or not key.pressed or key.echo:
		return
	match key.keycode:
		KEY_F2:
			set_state(State.NIGHT_BREEZE)
		KEY_F3:
			set_state(State.MODERATE_BREEZE)
		KEY_F4:
			set_state(State.STORM)
		_:
			return
	print("Viento: ", get_state_name())


## Cambia el estado del viento. Con `instant` salta sin transición.
func set_state(new_state: State, instant := false) -> void:
	var old_state := _state
	_state = new_state
	_target = _preset_values(new_state)
	if instant:
		_current = _target.duplicate()
		_publish()
	if old_state != new_state:
		state_changed.emit(new_state, old_state)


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
	var preset := _presets.get(state) as WindPreset
	if preset == null:
		preset = WindPreset.new()
	return preset.to_dictionary()


## Dos o tres ondas lentas superpuestas: ráfagas que suben y bajan sin saltos.
func _compute_gust(time: float) -> float:
	var frequency := get_value(&"gust_frequency") * TAU
	var wave := (
		sin(time * frequency) * 0.55
		+ sin(time * frequency * 2.37 + 1.3) * 0.3
		+ sin(time * frequency * 5.1 + 4.2) * 0.15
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
