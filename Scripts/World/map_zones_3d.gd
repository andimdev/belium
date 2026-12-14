class_name MapZones3D
extends Node3D

## Raíz de un mapa 3D. Cada frame de física mira en qué zona está el jugador y
## publica el cambio con la misma señal y métodos que el mapa 2D. La escuchan
## MapMusic/WorldMusic, UIRoot y WorldEnvironment.
##
## Zonas: Area3D del grupo «camera_regions» con metadatos zone_id y
## display_name. Deciden música, clima, diálogos y guardado.
## Subregiones: Area3D del grupo «camera_subregions», hijas (directas o no) de
## una zona, con metadatos subregion_id y display_name. Solo cambian el nombre
## del cartel; mientras Cynthia está en una, la zona activa es su zona padre,
## aunque la caja de la subregión quede fuera de la caja de la zona.
##
## Las formas son los CollisionShape3D (BoxShape3D) hijos directos de cada
## Area3D. No usan física: Layer/Mask 0 y Monitoring apagado. Si dos zonas o
## dos subregiones se pisan, gana la de mayor Priority.

signal active_camera_zone_changed(zone_id: StringName, display_name: String)
## Cambió el nombre que debe mostrarse sin cambiar de zona (entrar o salir de
## una subregión). UIRoot lo usa para mostrar el cartel.
signal location_name_changed(display_name: String)

## Perfil de cámara de la zona activa. Las subregiones no lo modifican: solo
## actualizan el nombre mostrado por la interfaz.
##
## Cada CameraZone puede definir estos metadatos:
## - camera_offset: posición local de CameraRig/Camera3D respecto al punto de
##   seguimiento. X/Z controlan la distancia y Y la altura/perspectiva.
## - camera_fov: campo de visión en grados.
## - camera_transition_seconds: duración del cambio al entrar a la zona.
## Si faltan, se usan los valores del encuadre base de Pueblo Arena.

const ZONES_GROUP := &"camera_regions"
const SUBREGIONS_GROUP := &"camera_subregions"

@export var map_id: StringName = &"map_001_leaftown_201_verity_sandgem_town_202"
@export_node_path("Node3D") var player_path: NodePath
## Al salir de una subregión a su zona, volver a mostrar el nombre de la zona.
@export var show_zone_name_on_subregion_exit := true
## Segundos que Cynthia puede estar fuera de toda caja antes de dar por perdida
## la zona. Evita que un hueco pequeño entre cajas corte o reinicie la música.
@export_range(0.0, 2.0, 0.05) var exit_grace_time := 0.4

var _player: Node3D
var _zones: Array[Area3D] = []
var _subregions: Array[Area3D] = []
var _active_zone: Area3D
var _active_subregion: Area3D
var _outside_time := 0.0


func _ready() -> void:
	_player = get_node_or_null(player_path) as Node3D
	if _player == null:
		push_warning("MapZones3D: no se encontró el jugador configurado.")
	_zones = _collect(ZONES_GROUP)
	_subregions = _collect(SUBREGIONS_GROUP)
	for subregion in _subregions:
		if _get_parent_zone(subregion) == null:
			push_warning(
				"MapZones3D: la subregión «%s» no está dentro de ninguna zona."
				% subregion.name
			)
	_update_zone(0.0)


func _physics_process(delta: float) -> void:
	_update_zone(delta)


func _collect(group: StringName) -> Array[Area3D]:
	var result: Array[Area3D] = []
	for node in get_tree().get_nodes_in_group(group):
		if node is Area3D and is_ancestor_of(node):
			result.append(node)
	return result


func _update_zone(delta: float) -> void:
	if _player == null:
		return
	var point := _player.global_position
	var next_subregion := _find_best(_subregions, point)
	var next_zone: Area3D
	if next_subregion != null:
		next_zone = _get_parent_zone(next_subregion)
	if next_zone == null:
		next_subregion = null
		next_zone = _find_best(_zones, point)

	# En un hueco entre cajas se conserva la zona actual un momento.
	if next_zone == null and _active_zone != null:
		_outside_time += delta
		if _outside_time < exit_grace_time:
			return
	_outside_time = 0.0

	if next_zone != _active_zone:
		_active_zone = next_zone
		_active_subregion = next_subregion
		active_camera_zone_changed.emit(
			get_active_camera_zone_id(),
			get_active_camera_zone_display_name()
		)
		return

	if next_subregion != _active_subregion:
		var leaving_to_zone := next_subregion == null
		_active_subregion = next_subregion
		if leaving_to_zone and not show_zone_name_on_subregion_exit:
			return
		location_name_changed.emit(get_active_camera_zone_display_name())


func _find_best(areas: Array[Area3D], point: Vector3) -> Area3D:
	var best: Area3D
	for area in areas:
		if not is_instance_valid(area):
			continue
		if _area_contains(area, point):
			if best == null or area.priority > best.priority:
				best = area
	return best


func _get_parent_zone(node: Node) -> Area3D:
	var current := node.get_parent()
	while current != null and current != self:
		if current is Area3D and current.is_in_group(ZONES_GROUP):
			return current
		current = current.get_parent()
	return null


func _area_contains(area: Area3D, point: Vector3) -> bool:
	for child in area.get_children():
		var shape_node := child as CollisionShape3D
		if shape_node == null or shape_node.disabled:
			continue
		var box := shape_node.shape as BoxShape3D
		if box == null:
			continue
		var local := shape_node.global_transform.affine_inverse() * point
		if AABB(-box.size * 0.5, box.size).has_point(local):
			return true
	return false


func get_active_camera_zone_id() -> StringName:
	if _active_zone == null:
		return &""
	return StringName(str(_active_zone.get_meta(&"zone_id", "")))


## Nombre que debe verse ahora: el de la subregión si hay una, si no el de la zona.
func get_active_camera_zone_display_name() -> String:
	if _active_subregion != null:
		return str(_active_subregion.get_meta(&"display_name", ""))
	if _active_zone == null:
		return ""
	return str(_active_zone.get_meta(&"display_name", ""))


func get_active_subregion_id() -> StringName:
	if _active_subregion == null:
		return &""
	return StringName(str(_active_subregion.get_meta(&"subregion_id", "")))


func get_active_camera_profile() -> Dictionary:
	var profile := {
		"camera_offset": Vector3(-12.0, 12.0, 0.0),
		"camera_fov": 42.0,
		"camera_transition_seconds": 1.35,
	}
	if _active_zone == null:
		return profile
	var offset = _active_zone.get_meta(&"camera_offset", profile["camera_offset"])
	if offset is Vector3:
		profile["camera_offset"] = offset
	profile["camera_fov"] = float(_active_zone.get_meta(&"camera_fov", profile["camera_fov"]))
	profile["camera_transition_seconds"] = maxf(
		0.1,
		float(_active_zone.get_meta(&"camera_transition_seconds", profile["camera_transition_seconds"]))
	)
	return profile
