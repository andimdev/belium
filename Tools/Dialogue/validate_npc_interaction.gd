extends SceneTree

const MAP_SCENE := preload(
	"res://Maps/map_001_leaftown_201_sandtown_202.tscn"
)
## Carpeta temporal de Partida durante la prueba (se borra al terminar).
const TEST_DIR := "user://NpcInteractionTest"

var _real_save_dir := ""


func _init() -> void:
	call_deferred("_run_validation")


func _run_validation() -> void:
	var partida := root.get_node_or_null("Partida")
	if partida == null or root.get_node_or_null("SaveManager") == null:
		push_error("NpcInteractionValidation: faltan los autoloads Partida o SaveManager.")
		quit(1)
		return
	# El progreso de NPC va a la partida en memoria (SaveManager → Partida); nunca a la partida real.
	_real_save_dir = partida.call(&"GetSaveDirectory")
	partida.call(&"SetSaveDirectory", TEST_DIR)
	partida.call(&"DeleteSaveFiles")
	partida.call(&"LoadOrCreate")
	var map := MAP_SCENE.instantiate() as Node2D
	root.add_child(map)
	await process_frame
	await process_frame
	var player := map.get_node_or_null("Mapa/Casas/CynthiaPlayer") as Node2D
	var npc := map.get_node_or_null("Mapa/Casas/NPCs/OldMan") as Node2D
	if player == null or npc == null:
		_fail(map, "No se encontraron Cynthia y Harry dentro del mapa.")
		return
	if not npc.has_method("get_npc_id"):
		_fail(map, "Harry no implementa get_npc_id().")
		return
	if StringName(str(npc.call("get_npc_id"))) != &"Npc001OldManHarry":
		_fail(map, "La instancia de Harry perdió su npcId.")
		return
	if not npc.is_in_group(&"dialogue_interactable"):
		_fail(map, "Harry no pertenece al grupo dialogue_interactable.")
		return
	if player.has_method("set_movement_locked"):
		player.call("set_movement_locked", true)
	if npc.has_method("set_interaction_locked"):
		npc.call("set_interaction_locked", true)
	player.global_position = npc.global_position + Vector2(0.0, 20.0)
	player.set("last_cardinal_direction", Vector2.UP)
	var detected: Variant = map.call("get_interactable_in_front")
	if detected != npc:
		_fail(map, "Harry no fue detectado desde la celda adyacente.")
		return
	var ui_root := map.get_node_or_null("UIRoot") as CanvasLayer
	if ui_root == null:
		_fail(map, "No se encontró UIRoot dentro del mapa.")
		return
	ui_root.call("_on_active_camera_zone_changed", &"leaftown", "Pueblo Hojaverde")
	var started := bool(ui_root.call("_try_start_dialogue"))
	var runner := ui_root.get_node_or_null("DialogueRunner") as DialogueRunner
	if not started or runner == null or not runner.is_active():
		_fail(map, "UIRoot detectó a Harry pero no abrió el panel de diálogo.")
		return
	map.queue_free()
	_cleanup_test_files()
	print("NPC_DIALOGUE_INTERACTION_VALIDATED")
	quit()


func _fail(map: Node2D, reason: String) -> void:
	map.queue_free()
	_cleanup_test_files()
	push_error("NpcInteractionValidation: %s" % reason)
	quit(1)


func _cleanup_test_files() -> void:
	var partida := root.get_node_or_null("Partida")
	if partida == null or _real_save_dir.is_empty():
		return
	partida.call(&"DeleteSaveFiles")
	DirAccess.remove_absolute(ProjectSettings.globalize_path(TEST_DIR))
	partida.call(&"SetSaveDirectory", _real_save_dir)
	partida.call(&"LoadOrCreate")
