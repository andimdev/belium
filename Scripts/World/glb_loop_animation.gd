class_name GlbLoopAnimation
extends Node

## Reproduce siempre, en bucle, una animación de un GLB importado (p. ej. el
## humo «Smoke» de la chimenea del laboratorio del profesor Rowan o el letrero
## «Sign_Spin» del Poké Mart).
##
## Usa un AnimationPlayer propio con una copia de la animación, para que las
## puertas (DoorEntrance usa el AnimationPlayer importado del GLB) no la corten.
## Ponlo como hijo de la instancia del GLB, o apunta `target_path` a ella.

## Instancia del GLB que contiene la animación.
@export_node_path("Node") var target_path: NodePath = ^".."
@export var animation_name: StringName = &"Smoke"
@export_range(0.05, 4.0, 0.05, "or_greater") var speed_scale := 1.0

var _loop_player: AnimationPlayer


func _ready() -> void:
	# La instancia aún está montando a sus hijos: se espera al final del frame.
	_setup.call_deferred()


func _setup() -> void:
	var target := get_node_or_null(target_path)
	if target == null:
		push_warning("GlbLoopAnimation '%s': revisa target_path." % name)
		return

	# Godot puede importar «Sign_Spin_loop» con o sin el sufijo: se prueban ambos.
	var names: Array[StringName] = [
		animation_name,
		StringName(String(animation_name) + "_loop"),
		StringName(String(animation_name).trim_suffix("_loop")),
	]
	for candidate: Node in target.find_children("*", "AnimationPlayer", true, false):
		var source := candidate as AnimationPlayer
		if source == _loop_player:
			continue
		var found_name := &""
		for candidate_name: StringName in names:
			if source.has_animation(candidate_name):
				found_name = candidate_name
				break
		if found_name == &"":
			continue

		var animation := source.get_animation(found_name).duplicate(true) as Animation
		animation.loop_mode = Animation.LOOP_LINEAR
		# Godot añade a cada animación importada pistas constantes de los demás
		# nodos animados del GLB (p. ej. las puertas dentro de Smoke o Sign_Spin).
		# Si se repitieran en bucle, dejarían las puertas cerradas para siempre.
		for track in range(animation.get_track_count() - 1, -1, -1):
			if not is_track_moving(animation, track):
				animation.remove_track(track)
		var library := AnimationLibrary.new()
		library.add_animation(animation_name, animation)

		_loop_player = AnimationPlayer.new()
		_loop_player.name = "%sLoopPlayer" % animation_name
		# Mismo padre y mismo root_node que el original: las pistas resuelven igual.
		source.get_parent().add_child(_loop_player)
		_loop_player.root_node = _loop_player.get_path_to(source.get_node(source.root_node))
		_loop_player.add_animation_library(&"", library)
		_loop_player.speed_scale = speed_scale
		_loop_player.play(animation_name)
		return

	push_warning("GlbLoopAnimation '%s': '%s' no tiene la animación '%s'." % [
		name, target.name, animation_name
	])


## true si la pista cambia de valor en algún momento (no es una pose fija).
static func is_track_moving(animation: Animation, track: int) -> bool:
	var count := animation.track_get_key_count(track)
	if count < 2:
		return false
	var first: Variant = animation.track_get_key_value(track, 0)
	for key in range(1, count):
		var value: Variant = animation.track_get_key_value(track, key)
		if typeof(value) != typeof(first):
			return true
		match typeof(value):
			TYPE_VECTOR3:
				if not (value as Vector3).is_equal_approx(first):
					return true
			TYPE_QUATERNION:
				if not (value as Quaternion).is_equal_approx(first):
					return true
			TYPE_FLOAT:
				if not is_equal_approx(value, first):
					return true
			_:
				if value != first:
					return true
	return false
