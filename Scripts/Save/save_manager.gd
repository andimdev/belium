extends Node

## Fachada de diálogos y NPC sobre el autoload C# Partida (Source/Save/SaveService.cs).
## No escribe nada a disco: el progreso narrativo vive en la partida en memoria (story.flags,
## story.dialogues, story.visited_zones) y solo llega a user://Saved/partida.dat al Guardar.
## Ese «pre-save» es solo memoria: si no se guarda, se pierde al cerrar el juego.
##
## story.dialogues:
##   areas.<area_id>: { map_id, area_type, characters.<character_id>.npcs.<npc_id>: {
##       interacted, first_interaction_at_utc, first_conversation_id,
##       chapters.<chapter_id>: { checkpointDialogueId, reward, resolved_at_utc } } }
##   history.<conversation_id>: { completion_count, last_completed_at_utc }
## Detalle: Docs/sistema_guardado.md §11.

signal save_updated(save_data: Dictionary)
signal save_failed(reason: String)
## El progreso narrativo cambió en memoria (sin escribir a disco).
signal pre_save_updated(pre_save_data: Dictionary)

const DEFAULT_CHAPTER_ID := "ChapterI"

## Contexto actual (área de diálogo y mapa); solo memoria.
var _context := {"area_id": "", "map_id": "", "area_type": ""}


func _ready() -> void:
	process_mode = Node.PROCESS_MODE_ALWAYS


# ------------------------------------------------------------------ partida

func has_save() -> bool:
	var partida := _partida()
	return partida != null and bool(partida.call(&"HasActiveGame"))


## Compatibilidad: vista de la partida activa con la forma del guardado antiguo (solo lectura).
func load_save(_emit_signal: bool = true) -> Dictionary:
	return get_active_save()


## Partida nueva desde la semilla, en memoria (Partida.StartNewGameFromSeed). No toca el disco.
func create_new_game() -> Dictionary:
	var partida := _partida()
	if partida == null or not bool(partida.call(&"StartNewGameFromSeed")):
		_fail("No se pudo crear la partida nueva.")
		return {}
	_context = {"area_id": "", "map_id": "", "area_type": ""}
	return get_active_save()


## El tiempo de juego lo cuenta Partida; se mantienen por compatibilidad.
func start_play_session(_save_data: Dictionary = {}) -> void:
	pass


func stop_play_session() -> void:
	pass


func get_play_time_seconds() -> int:
	var partida := _partida()
	return int(partida.call(&"GetPlayTimeSeconds")) if partida != null else 0


func get_current_chapter_id() -> StringName:
	var partida := _partida()
	var chapter := str(partida.call(&"GetChapterId")) if partida != null else ""
	return StringName(chapter if not chapter.is_empty() else DEFAULT_CHAPTER_ID)


func get_active_save() -> Dictionary:
	var partida := _partida()
	if partida == null or not bool(partida.call(&"HasActiveGame")):
		return {}
	var dialogues := _get_dialogues()
	return {
		"progress": {
			"chapter_id": str(get_current_chapter_id()),
			"play_time_seconds": get_play_time_seconds(),
			"current_map": _context.map_id,
			"current_area": _context_area(),
			"story_flags": partida.call(&"GetStoryFlags"),
			"dialogue_history": dialogues.get("history", {}),
			"dialogue_progress": {"areas": dialogues.get("areas", {})},
		},
	}


## Guardar desde el mapa 2D antiguo: escribe la partida en memoria en partida.dat.
## Los campos de progress_updates (posición 2D) se ignoran: la posición 3D la guarda Partida.SaveFromMap.
func save_progress(_progress_updates: Dictionary = {}) -> Dictionary:
	var partida := _partida()
	if partida == null or not bool(partida.call(&"WriteCurrent")):
		_fail("No se pudo guardar la partida.")
		return {}
	var data := get_active_save()
	save_updated.emit(data.duplicate(true))
	return data


func get_save_directory_absolute() -> String:
	var partida := _partida()
	return str(partida.call(&"GetSaveDirectory")) if partida != null else ""


# ------------------------------------------------------------------ contexto y NPC

func update_pre_save_context(
		area_id: StringName,
		map_id: StringName,
		area_type: StringName = &"") -> bool:
	if not has_save():
		return false
	if _context_matches(area_id, map_id, area_type):
		return true
	_set_context(area_id, map_id, area_type)
	var dialogues := _get_dialogues()
	if not area_id.is_empty():
		_set_area_metadata(dialogues, area_id, map_id, area_type)
		_partida().call(&"MarkZoneVisited", str(area_id))
	return _store_dialogues(dialogues)


func has_npc_contact(
		area_id: StringName,
		character_id: StringName,
		npc_id: StringName) -> bool:
	if area_id.is_empty() or character_id.is_empty() or npc_id.is_empty():
		return false
	var npc_state := _get_npc(_get_dialogues(), area_id, character_id, npc_id)
	return bool(npc_state.get("interacted", false))


func record_npc_contact(
		area_id: StringName,
		character_id: StringName,
		npc_id: StringName,
		chapter_id: StringName,
		conversation_id: StringName,
		map_id: StringName = &"",
		area_type: StringName = &"") -> bool:
	if area_id.is_empty() or character_id.is_empty() or npc_id.is_empty() or not has_save():
		return false
	_set_context(area_id, map_id, area_type)
	var dialogues := _get_dialogues()
	_set_area_metadata(dialogues, area_id, map_id, area_type)
	var npc_state := _get_npc(dialogues, area_id, character_id, npc_id)
	if not bool(npc_state.get("interacted", false)):
		npc_state["interacted"] = true
		npc_state["first_interaction_at_utc"] = _now()
	if not conversation_id.is_empty():
		npc_state["first_conversation_id"] = str(conversation_id)
	_set_chapter(npc_state, chapter_id, _get_chapter(npc_state, chapter_id))
	_set_npc(dialogues, area_id, character_id, npc_id, npc_state)
	return _store_dialogues(dialogues)


func get_story_checkpoint(
		area_id: StringName,
		character_id: StringName,
		npc_id: StringName,
		chapter_id: StringName) -> StringName:
	var npc_state := _get_npc(_get_dialogues(), area_id, character_id, npc_id)
	return StringName(str(_get_chapter(npc_state, chapter_id).get("checkpointDialogueId", "")))


func set_story_checkpoint(
		area_id: StringName,
		character_id: StringName,
		npc_id: StringName,
		chapter_id: StringName,
		dialogue_id: StringName) -> bool:
	if dialogue_id.is_empty() or not has_save():
		return false
	var dialogues := _get_dialogues()
	var npc_state := _get_npc(dialogues, area_id, character_id, npc_id)
	var chapter_state := _get_chapter(npc_state, chapter_id)
	chapter_state["checkpointDialogueId"] = str(dialogue_id)
	_set_chapter(npc_state, chapter_id, chapter_state)
	_set_npc(dialogues, area_id, character_id, npc_id, npc_state)
	return _store_dialogues(dialogues)


func get_story_reward_state(
		area_id: StringName,
		character_id: StringName,
		npc_id: StringName,
		chapter_id: StringName) -> Dictionary:
	var npc_state := _get_npc(_get_dialogues(), area_id, character_id, npc_id)
	var chapter_state := _get_chapter(npc_state, chapter_id)
	if not chapter_state.has("reward"):
		return {"has_value": false, "value": false}
	return {"has_value": true, "value": bool(chapter_state.reward)}


func resolve_story_reward(
		area_id: StringName,
		character_id: StringName,
		npc_id: StringName,
		chapter_id: StringName,
		value: bool) -> bool:
	if not has_save():
		return false
	var dialogues := _get_dialogues()
	var npc_state := _get_npc(dialogues, area_id, character_id, npc_id)
	var chapter_state := _get_chapter(npc_state, chapter_id)
	chapter_state["reward"] = value
	chapter_state.erase("checkpointDialogueId")
	chapter_state["resolved_at_utc"] = _now()
	_set_chapter(npc_state, chapter_id, chapter_state)
	_set_npc(dialogues, area_id, character_id, npc_id, npc_state)
	return _store_dialogues(dialogues)


func apply_dialogue_effects(
		effects: Array,
		_conversation_id: StringName = &"") -> void:
	for effect_value: Variant in effects:
		if effect_value is not Dictionary:
			continue
		var effect := effect_value as Dictionary
		match StringName(str(effect.get("type", ""))):
			&"set_flag":
				set_story_flag(
					StringName(str(effect.get("key", ""))),
					effect.get("value", true)
				)
			&"set_story_checkpoint":
				set_story_checkpoint(
					StringName(str(effect.get("area_id", ""))),
					StringName(str(effect.get("character_id", ""))),
					StringName(str(effect.get("npc_id", ""))),
					StringName(str(effect.get("chapter_id", DEFAULT_CHAPTER_ID))),
					StringName(str(effect.get("dialogue_id", "")))
				)
			&"resolve_story_reward":
				resolve_story_reward(
					StringName(str(effect.get("area_id", ""))),
					StringName(str(effect.get("character_id", ""))),
					StringName(str(effect.get("npc_id", ""))),
					StringName(str(effect.get("chapter_id", DEFAULT_CHAPTER_ID))),
					bool(effect.get("value", false))
				)


# ------------------------------------------------------------------ flags e historial

func set_story_flag(flag_id: StringName, value: Variant) -> bool:
	var partida := _partida()
	if flag_id.is_empty() or partida == null:
		return false
	if not bool(partida.call(&"SetStoryFlag", str(flag_id), value)):
		return false
	pre_save_updated.emit(get_active_save())
	return true


func get_story_flag(flag_id: StringName, default_value: Variant = null) -> Variant:
	var partida := _partida()
	if partida == null:
		return default_value
	return partida.call(&"GetStoryFlag", str(flag_id), default_value)


func record_dialogue_completed(conversation_id: StringName) -> void:
	if conversation_id.is_empty() or not has_save():
		return
	var dialogues := _get_dialogues()
	var history: Dictionary = Dictionary(dialogues.get("history", {})).duplicate(true)
	var key := str(conversation_id)
	var previous: Dictionary = history.get(key, {})
	history[key] = {
		"completion_count": int(previous.get("completion_count", 0)) + 1,
		"last_completed_at_utc": _now(),
	}
	dialogues["history"] = history
	_store_dialogues(dialogues)


func has_completed_dialogue(conversation_id: StringName) -> bool:
	var history: Dictionary = _get_dialogues().get("history", {})
	var entry: Dictionary = history.get(str(conversation_id), {})
	return int(entry.get("completion_count", 0)) > 0


# ------------------------------------------------------------------ internos

func _partida() -> Node:
	var tree := Engine.get_main_loop() as SceneTree
	return tree.root.get_node_or_null(^"Partida") if tree != null else null


func _get_dialogues() -> Dictionary:
	var partida := _partida()
	if partida == null:
		return {}
	var dialogues: Dictionary = partida.call(&"GetStoryDialogues")
	return dialogues.duplicate(true)


func _store_dialogues(dialogues: Dictionary) -> bool:
	var partida := _partida()
	if partida == null or not bool(partida.call(&"SetStoryDialogues", dialogues)):
		return false
	pre_save_updated.emit(get_active_save())
	return true


func _set_context(area_id: StringName, map_id: StringName, area_type: StringName) -> void:
	if not map_id.is_empty():
		_context.map_id = str(map_id)
	if not area_id.is_empty():
		_context.area_id = str(area_id)
		_context.area_type = str(area_type)


func _context_matches(area_id: StringName, map_id: StringName, area_type: StringName) -> bool:
	if not map_id.is_empty() and _context.map_id != str(map_id):
		return false
	if not area_id.is_empty() and _context.area_id != str(area_id):
		return false
	if not area_type.is_empty() and _context.area_type != str(area_type):
		return false
	return true


func _context_area() -> Dictionary:
	if str(_context.area_id).is_empty():
		return {}
	var area := {"id": _context.area_id}
	if not str(_context.area_type).is_empty():
		area["type"] = _context.area_type
	return area


func _set_area_metadata(
		dialogues: Dictionary,
		area_id: StringName,
		map_id: StringName,
		area_type: StringName) -> void:
	var areas: Dictionary = Dictionary(dialogues.get("areas", {})).duplicate(true)
	var area_data: Dictionary = Dictionary(areas.get(str(area_id), {})).duplicate(true)
	if not map_id.is_empty():
		area_data["map_id"] = str(map_id)
	if not area_type.is_empty():
		area_data["area_type"] = str(area_type)
	areas[str(area_id)] = area_data
	dialogues["areas"] = areas


func _get_npc(
		dialogues: Dictionary,
		area_id: StringName,
		character_id: StringName,
		npc_id: StringName) -> Dictionary:
	var areas: Dictionary = dialogues.get("areas", {})
	var area_data: Dictionary = areas.get(str(area_id), {})
	var characters: Dictionary = area_data.get("characters", {})
	var character_data: Dictionary = characters.get(str(character_id), {})
	var npcs: Dictionary = character_data.get("npcs", {})
	return Dictionary(npcs.get(str(npc_id), {})).duplicate(true)


func _set_npc(
		dialogues: Dictionary,
		area_id: StringName,
		character_id: StringName,
		npc_id: StringName,
		npc_state: Dictionary) -> void:
	var areas: Dictionary = Dictionary(dialogues.get("areas", {})).duplicate(true)
	var area_data: Dictionary = Dictionary(areas.get(str(area_id), {})).duplicate(true)
	var characters: Dictionary = Dictionary(area_data.get("characters", {})).duplicate(true)
	var character_data: Dictionary = Dictionary(
		characters.get(str(character_id), {})
	).duplicate(true)
	var npcs: Dictionary = Dictionary(character_data.get("npcs", {})).duplicate(true)
	npcs[str(npc_id)] = npc_state
	character_data["npcs"] = npcs
	characters[str(character_id)] = character_data
	area_data["characters"] = characters
	areas[str(area_id)] = area_data
	dialogues["areas"] = areas


func _get_chapter(npc_state: Dictionary, chapter_id: StringName) -> Dictionary:
	var chapters: Dictionary = npc_state.get("chapters", {})
	return Dictionary(chapters.get(str(chapter_id), {})).duplicate(true)


func _set_chapter(
		npc_state: Dictionary,
		chapter_id: StringName,
		chapter_state: Dictionary) -> void:
	var chapters: Dictionary = Dictionary(npc_state.get("chapters", {})).duplicate(true)
	chapters[str(chapter_id)] = chapter_state
	npc_state["chapters"] = chapters


func _now() -> String:
	return Time.get_datetime_string_from_system(true, true)


func _fail(reason: String) -> void:
	push_error("SaveManager: %s" % reason)
	save_failed.emit(reason)
