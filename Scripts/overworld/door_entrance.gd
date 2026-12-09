class_name DoorEntrance
extends Area3D

## Puerta de un edificio: se abre, Cynthia entra, la puerta se cierra y se pasa
## al mapa del interior.
##
## Animaciones: se buscan por sufijo, así que valen «Door_Open»/«Door_Close» y
## también variantes con prefijo («BRH Door_Open», «BRHO Door_Open»…). Si el GLB
## tiene varias variantes, se anima la que esté visible al entrar.
##
## Estructura: un DoorEntrance por puerta, con un CollisionShape3D hijo (caja)
## colocado sobre la baldosa que está justo frente a la puerta. Esa caja es el
## disparador: se ve en el editor y se mueve o redimensiona a mano.
##
## La secuencia empieza cuando Cynthia, con su centro dentro de la caja, empuja
## hacia la puerta. El paso lo bloquea la colisión del edificio (que NO se toca)
## y el jugador avisa con `StepBlocked`. Cynthia entra con un movimiento
## guionado (`WalkScripted`), que no pasa por la física y atraviesa la caja.
## El jugador es C# (Source/World/Movement/OverworldPlayer3D.cs): se le habla
## con nombres C# por connect/call/get.
## El Area3D no usa la física: se desactiva su monitoreo y solo se lee la forma.
##
## Mientras no exista el mapa del interior (`interior_scene_id` vacío) se usa la
## variante TEMPORAL: fundido a negro y cierre del juego. Ver
## `_temporary_fade_and_quit()`, que hay que borrar junto con su llamada.

signal entry_started
signal entry_finished

const ANIMATION_OPEN := "Door_Open"
const ANIMATION_CLOSE := "Door_Close"
const DOOR_LIBRARY := &"door_entrance"
const DOOR_LIBRARY_OPEN := &"door_entrance/open"
const DOOR_LIBRARY_CLOSE := &"door_entrance/close"
const DOOR_NODE_NAME := "Door"
const FALLBACK_WALK_DISTANCE := 1.6
# Miembros C# de OverworldPlayer3D.
const PLAYER_SIGNAL_STEP_BLOCKED := &"StepBlocked"
const PLAYER_SIGNAL_WALK_FINISHED := &"ScriptedWalkFinished"
const PLAYER_SET_CONTROL_ENABLED := &"SetControlEnabled"
const PLAYER_WALK_SCRIPTED := &"WalkScripted"
const PLAYER_SET_SPRITE_VISIBLE := &"SetSpriteVisible"
const PLAYER_WALK_SPEED := &"WalkSpeed"

## Cabaña (instancia del GLB) cuya puerta se anima.
@export_node_path("Node3D") var house_path: NodePath
@export_node_path("CharacterBody3D") var player_path: NodePath
## Dirección en la que se entra. +X es el «norte» de este mapa.
@export var enter_direction := Vector3.RIGHT
## Metros que camina Cynthia desde la caja hasta la puerta. 0 = automático:
## hasta el centro de la hoja de la puerta, medido en la dirección de entrada.
@export_range(0.0, 4.0, 0.01, "or_greater") var walk_distance := 0.0
## Mapa del interior registrado en SceneLoader. Vacío = variante temporal.
@export var interior_scene_id: StringName = &""
@export var interior_spawn: StringName = &"entrance"
## Escribe en la salida por qué la puerta no se abre (para depurar).
@export var debug_log := false

var _house: Node3D
var _player: CharacterBody3D
var _animation_player: AnimationPlayer
var _trigger_shape: CollisionShape3D
var _busy := false


func _ready() -> void:
	# Solo se lee la forma de la caja: sin monitoreo ni capas de física.
	monitoring = false
	monitorable = false
	collision_layer = 0
	collision_mask = 0

	_house = get_node_or_null(house_path) as Node3D
	_player = get_node_or_null(player_path) as CharacterBody3D
	if _house == null or _player == null:
		push_warning("DoorEntrance '%s': revisa house_path y player_path." % name)
		return
	if not _player.has_signal(PLAYER_SIGNAL_STEP_BLOCKED):
		push_warning("DoorEntrance '%s': el jugador no es OverworldPlayer3D (falta la señal %s)." % [
			name, PLAYER_SIGNAL_STEP_BLOCKED
		])
		_player = null
		return

	for child: Node in get_children():
		var shape_node := child as CollisionShape3D
		if shape_node != null and shape_node.shape is BoxShape3D:
			_trigger_shape = shape_node
			break
	if _trigger_shape == null:
		push_warning("DoorEntrance '%s': falta un CollisionShape3D hijo con BoxShape3D." % name)
		return

	for candidate: Node in _house.find_children("*", "AnimationPlayer", true, false):
		var player := candidate as AnimationPlayer
		if not _door_animation_pairs(player).is_empty():
			_animation_player = player
			break
	if _animation_player == null:
		push_warning("DoorEntrance '%s': '%s' no tiene animaciones *Door_Open/*Door_Close." % [name, _house.name])
		return

	_player.connect(PLAYER_SIGNAL_STEP_BLOCKED, _on_step_blocked)
	_debug("lista. AnimationPlayer: %s, animaciones: %s" % [
		_animation_player.get_path(), _animation_player.get_animation_list()
	])


func _on_step_blocked(from_position: Vector3, direction: Vector3) -> void:
	if _busy or direction.dot(enter_direction.normalized()) < 0.9:
		_debug("paso bloqueado en %s hacia %s: no es la dirección de entrada." % [from_position, direction])
		return
	if not _is_player_in_trigger():
		_debug("paso bloqueado en %s: Cynthia está fuera de la caja (centro %s)." % [
			from_position, _trigger_shape.global_position
		])
		return
	_debug("entrando por la puerta.")
	_enter()


func _debug(message: String) -> void:
	if debug_log:
		print("DoorEntrance '%s': %s" % [name, message])


## Compara el centro de Cynthia con la caja en el plano horizontal; la altura
## no cuenta, así que la caja puede ser tan baja o alta como se quiera.
func _is_player_in_trigger() -> bool:
	var box := _trigger_shape.shape as BoxShape3D
	if box == null:
		return false
	var local_position := _trigger_shape.global_transform.affine_inverse() * _player.global_position
	var half_size := box.size * 0.5
	return absf(local_position.x) <= half_size.x and absf(local_position.z) <= half_size.z


func _enter() -> void:
	_busy = true
	entry_started.emit()
	_player.call(PLAYER_SET_CONTROL_ENABLED, false)

	# Las animaciones y la distancia se preparan ahora, con la puerta aún cerrada.
	var door_nodes := prepare_door_animations()
	var direction := enter_direction.normalized()
	var distance := (
		walk_distance if walk_distance > 0.0
		else _distance_to_door_center(direction, door_nodes)
	)

	_animation_player.play(DOOR_LIBRARY_OPEN)
	await _animation_player.animation_finished

	var walk_time := distance / maxf(float(_player.get(PLAYER_WALK_SPEED)), 0.1)
	_player.call(PLAYER_WALK_SCRIPTED, _player.global_position + direction * distance, walk_time)
	await Signal(_player, PLAYER_SIGNAL_WALK_FINISHED)
	_player.call(PLAYER_SET_SPRITE_VISIBLE, false)

	_animation_player.play(DOOR_LIBRARY_CLOSE)
	await _animation_player.animation_finished

	await _finish_entry()
	entry_finished.emit()


## Pares [abrir, cerrar] que tiene `player`: cada «<prefijo>Door_Open» con su
## «<prefijo>Door_Close».
func _door_animation_pairs(player: AnimationPlayer) -> Array[PackedStringArray]:
	var pairs: Array[PackedStringArray] = []
	for animation_name: String in player.get_animation_list():
		if animation_name.begins_with(String(DOOR_LIBRARY) + "/"):
			continue
		if not animation_name.ends_with(ANIMATION_OPEN):
			continue
		var close_name := animation_name.trim_suffix(ANIMATION_OPEN) + ANIMATION_CLOSE
		if player.has_animation(close_name):
			pairs.append(PackedStringArray([animation_name, close_name]))
	return pairs


## Crea en el AnimationPlayer importado la biblioteca `door_entrance` con
## «open» y «close» limpias y devuelve los nodos de puerta que mueven.
##
## Por qué: al importar, Godot añade a CADA animación pistas constantes de todos
## los nodos animados del GLB (la puerta en Smoke, el letrero en Door_Open…).
## Esas pistas congelaban la puerta mientras el humo o el letrero se repetían en
## su propio AnimationPlayer. Aquí solo se copian las pistas que cambian.
## Si hay variantes visibles a la vez (BRH y BRHO), se animan todas juntas.
func prepare_door_animations() -> Array[Node3D]:
	var pairs := _door_animation_pairs(_animation_player)
	var chosen: Array[PackedStringArray] = []
	for pair: PackedStringArray in pairs:
		for node: Node3D in _moving_nodes(_animation_player.get_animation(pair[0])):
			if node.is_visible_in_tree():
				chosen.append(pair)
				break
	if chosen.is_empty() and not pairs.is_empty():
		chosen.append(pairs[0])

	var open_sources: Array[Animation] = []
	var close_sources: Array[Animation] = []
	for pair: PackedStringArray in chosen:
		open_sources.append(_animation_player.get_animation(pair[0]))
		close_sources.append(_animation_player.get_animation(pair[1]))
	var open_animation := _merge_moving_tracks(open_sources)
	var library := AnimationLibrary.new()
	library.add_animation(&"open", open_animation)
	library.add_animation(&"close", _merge_moving_tracks(close_sources))
	if _animation_player.has_animation_library(DOOR_LIBRARY):
		_animation_player.remove_animation_library(DOOR_LIBRARY)
	_animation_player.add_animation_library(DOOR_LIBRARY, library)
	_debug("animaciones de puerta: %s" % [chosen])
	return _moving_nodes(open_animation)


## Animación nueva con las pistas que cambian de todas las fuentes.
func _merge_moving_tracks(sources: Array[Animation]) -> Animation:
	var result := Animation.new()
	for source: Animation in sources:
		result.length = maxf(result.length, source.length)
		for track in source.get_track_count():
			if not GlbLoopAnimation.is_track_moving(source, track):
				continue
			var index := result.add_track(source.track_get_type(track))
			result.track_set_path(index, source.track_get_path(track))
			result.track_set_interpolation_type(index, source.track_get_interpolation_type(track))
			for key in source.track_get_key_count(track):
				result.track_insert_key(
					index,
					source.track_get_key_time(track, key),
					source.track_get_key_value(track, key),
					source.track_get_key_transition(track, key)
				)
	return result


## Nodos 3D que mueve de verdad una animación (pistas que cambian).
func _moving_nodes(animation: Animation) -> Array[Node3D]:
	var nodes: Array[Node3D] = []
	var root := _animation_player.get_node_or_null(_animation_player.root_node)
	if animation == null or root == null:
		return nodes
	for track in animation.get_track_count():
		if not GlbLoopAnimation.is_track_moving(animation, track):
			continue
		var track_path := animation.track_get_path(track)
		var node := root.get_node_or_null(NodePath(track_path.get_concatenated_names())) as Node3D
		if node != null and not nodes.has(node):
			nodes.append(node)
	return nodes


## Distancia, en la dirección de entrada, desde Cynthia hasta el centro de la
## puerta en reposo: caja envolvente de las mallas que mueve la animación de
## abrir (o, si no hay, de la malla `Door`).
func _distance_to_door_center(direction: Vector3, door_nodes: Array[Node3D]) -> float:
	var bounds := AABB()
	var found := false
	var meshes: Array[Node3D] = []
	meshes.append_array(door_nodes)
	if meshes.is_empty():
		var door := _house.find_child(DOOR_NODE_NAME, true, false) as Node3D
		if door != null:
			meshes.append(door)
	for node: Node3D in meshes:
		var mesh_instance := node as MeshInstance3D
		if mesh_instance == null or mesh_instance.mesh == null or not mesh_instance.is_visible_in_tree():
			continue
		var box := mesh_instance.global_transform * mesh_instance.get_aabb()
		bounds = bounds.merge(box) if found else box
		found = true
	if not found:
		push_warning("DoorEntrance '%s': no se encontró la malla de la puerta; se usa %.1f m." % [
			name, FALLBACK_WALK_DISTANCE
		])
		return FALLBACK_WALK_DISTANCE
	return clampf((bounds.get_center() - _player.global_position).dot(direction), 0.3, 4.0)


func _finish_entry() -> void:
	if interior_scene_id != &"":
		await SceneLoader.load_map(interior_scene_id, interior_spawn)
		return
	await _temporary_fade_and_quit()


## TEMPORAL — REMOVER cuando exista el mapa del interior.
## Fundido a negro y cierre del juego. Para sustituirlo basta con asignar
## `interior_scene_id` en cada puerta (y borrar esta función y su llamada en
## `_finish_entry`).
func _temporary_fade_and_quit() -> void:
	var layer := CanvasLayer.new()
	layer.layer = 125 # Por encima de la capa de transiciones de SceneLoader (120).
	var fade := ColorRect.new()
	fade.color = Color.BLACK
	fade.mouse_filter = Control.MOUSE_FILTER_IGNORE
	fade.modulate.a = 0.0
	layer.add_child(fade)
	fade.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	get_tree().root.add_child(layer)

	var tween := create_tween()
	tween.set_trans(Tween.TRANS_SINE).set_ease(Tween.EASE_IN_OUT)
	tween.tween_property(fade, "modulate:a", 1.0, 0.45)
	await tween.finished
	await get_tree().create_timer(0.3).timeout
	get_tree().quit()
