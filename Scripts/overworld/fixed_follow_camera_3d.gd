class_name FixedFollowCamera3D
extends Node3D

## Sigue únicamente la traslación del personaje. La orientación permanece fija,
## por lo que la cámara nunca orbita ni hereda giros del actor.
##
## Fluidez (09-12-2026): el jugador se mueve en la física (60 ticks/s), pero la
## pantalla dibuja a su propio ritmo. La cámara se mueve en _process y sigue la
## posición VISUAL del jugador (`get_visual_position()`, interpolada entre los
## dos últimos ticks), así no da «tumbos» aunque un fotograma reciba 0 o 2 ticks.
## No usa la interpolación de física del motor (con ella la cámara se
## descolocaba en algunos casos).

@export_node_path("Node3D") var target_path: NodePath
@export var focus_offset := Vector3(0.0, 0.85, 0.0)
@export_range(0.1, 30.0, 0.1, "or_greater") var follow_smoothing := 8.0
@export var snap_on_ready := true

var _target: Node3D


func _ready() -> void:
	_target = get_node_or_null(target_path) as Node3D
	if _target != null and snap_on_ready:
		snap_now()


func _process(delta: float) -> void:
	if _target == null:
		return
	var weight := 1.0 - exp(-follow_smoothing * delta)
	global_position = global_position.lerp(_desired_position(), weight)


## Coloca la cámara sobre el objetivo sin suavizado.
## Llamarla tras teletransportar al jugador (cargar partida, salir de una casa).
func snap_now() -> void:
	if _target != null:
		global_position = _desired_position()


func _desired_position() -> Vector3:
	if _target.has_method(&"get_visual_position"):
		return _target.call(&"get_visual_position") + focus_offset
	return _target.global_position + focus_offset
