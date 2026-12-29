extends SceneTree

const CONVERSATION_PATH := (
	"res://Resources/Dialogue/Compiled/Conversations/leaftown/"
	+ "0001_Npc001OldManHarry_01Cynthia_ChapterI.res"
)
const INDEX_PATH := "res://Resources/Dialogue/Compiled/Indexes/leaftown.res"
## Carpeta temporal de Partida durante la prueba (se borra al terminar).
const TEST_DIR := "user://DialogueTest"


func _init() -> void:
	call_deferred(&"_run")


func _run() -> void:
	var error_message := _validate_compiled_graph()
	if error_message.is_empty():
		error_message = _validate_pre_save_model()
	if not error_message.is_empty():
		push_error("DialogueValidation: %s" % error_message)
		quit(1)
		return
	print("DIALOGUE_SYSTEM_VALIDATED")
	quit()


func _validate_compiled_graph() -> String:
	var conversation := load(CONVERSATION_PATH) as Resource
	if conversation == null:
		return "No se pudo cargar la conversación compilada."
	if StringName(str(conversation.get("character_id"))) != &"01Cynthia":
		return "La conversación no pertenece a 01Cynthia."
	if StringName(str(conversation.get("chapter_id"))) != &"ChapterI":
		return "La conversación no pertenece a ChapterI."
	var checkpoint_entry: StringName = conversation.call(
		"get_story_entry_node", &"I_Content002"
	)
	if checkpoint_entry != &"story_I_Content002_npc":
		return "El checkpoint I_Content002 no resuelve al nodo correcto."
	var first_node: Dictionary = conversation.call(
		"get_node_data", &"first_contact_npc"
	)
	if StringName(str(first_node.get("next_node_id", ""))) != \
			&"first_contact_character":
		return "El primer saludo no encadena la respuesta del personaje."
	var first_reply: Dictionary = conversation.call(
		"get_node_data", &"first_contact_character"
	)
	if StringName(str(first_reply.get("next_node_id", ""))) != \
			&"story_I_Content001_npc":
		return "La Story no comienza después del primer contacto."
	var choice_node: Dictionary = conversation.call(
		"get_node_data", &"story_I_Content002_npc"
	)
	var choices: Array = choice_node.get("choices", [])
	if choices.size() != 3:
		return "I_Content002 no contiene sus tres choices."
	var checkpoint_effects: Array = choice_node.get("effects", [])
	if checkpoint_effects.is_empty() or str(
		(checkpoint_effects[0] as Dictionary).get("type", "")
	) != "set_story_checkpoint":
		return "I_Content002 no registra checkpointDialogueId."
	var rejection: Dictionary = conversation.call(
		"get_node_data", &"branch_I_Content002_I_Content005_npc"
	)
	var rejection_effects: Array = rejection.get("effects", [])
	if rejection_effects.is_empty():
		return "I_Content005 no resuelve reward=false."
	var rejection_effect := rejection_effects[0] as Dictionary
	if str(rejection_effect.get("type", "")) != "resolve_story_reward":
		return "I_Content005 usa un efecto incorrecto."
	if bool(rejection_effect.get("value", true)):
		return "I_Content005 no conserva reward=false."
	var index := load(INDEX_PATH) as Resource
	if index == null:
		return "No se pudo cargar el índice de leaftown."
	var resolved_path := str(index.call(
		"find_conversation_path",
		&"Npc001OldManHarry",
		&"01Cynthia",
		&"ChapterI"
	))
	if resolved_path != CONVERSATION_PATH:
		return "El índice no discrimina NPC, personaje y capítulo."
	var random_entry: StringName = conversation.call("get_random_entry_node")
	var random_ids: Array = conversation.get("random_entry_node_ids")
	const FIRST_RANDOM := &"random_I_Random001_npc"
	# get_random_entry_node() elige uno al azar: vale cualquiera de los compilados.
	if not random_ids.has(FIRST_RANDOM) or not random_ids.has(random_entry):
		return "El diálogo random compilado no está disponible."
	var random_node: Dictionary = conversation.call(
		"get_node_data", FIRST_RANDOM
	)
	if not str(random_node.get("text", "")).contains("girasoles"):
		return "El contenido del diálogo random no coincide con el JSON."
	return ""


## El progreso de diálogos y NPC vive en la partida en memoria (Partida, story.dialogues) vía SaveManager
## y solo se escribe en partida.dat al guardar. Se prueba en una carpeta temporal.
func _validate_pre_save_model() -> String:
	var partida := root.get_node_or_null(^"Partida")
	var manager := root.get_node_or_null(^"SaveManager")
	if partida == null or manager == null:
		return "Faltan los autoloads Partida o SaveManager."
	var real_dir: String = partida.call(&"GetSaveDirectory")
	partida.call(&"SetSaveDirectory", TEST_DIR)
	partida.call(&"DeleteSaveFiles")
	var error_message := _check_pre_save_model(partida, manager)
	partida.call(&"DeleteSaveFiles")
	DirAccess.remove_absolute(ProjectSettings.globalize_path(TEST_DIR))
	partida.call(&"SetSaveDirectory", real_dir)
	partida.call(&"LoadOrCreate")
	return error_message


func _check_pre_save_model(partida: Node, manager: Node) -> String:
	if partida.call(&"LoadOrCreate") != "created":
		return "No se creó la partida de prueba."
	var dat_before := FileAccess.get_file_as_bytes(partida.call(&"GetDatPath"))
	if not manager.update_pre_save_context(&"leaftown", &"map_test", &"town"):
		return "No se actualizó el contexto de área."
	if not manager.record_npc_contact(
		&"leaftown",
		&"01Cynthia",
		&"Npc001OldManHarry",
		&"ChapterI",
		&"leaftown.Npc001OldManHarry.01Cynthia.ChapterI"
	):
		return "No se registró el primer contacto."
	if not manager.has_npc_contact(
		&"leaftown", &"01Cynthia", &"Npc001OldManHarry"
	):
		return "El primer contacto no se puede consultar."
	manager.set_story_checkpoint(
		&"leaftown",
		&"01Cynthia",
		&"Npc001OldManHarry",
		&"ChapterI",
		&"I_Content002"
	)
	if manager.get_story_checkpoint(
		&"leaftown", &"01Cynthia", &"Npc001OldManHarry", &"ChapterI"
	) != &"I_Content002":
		return "El checkpoint no persistió."
	var pending: Dictionary = manager.get_story_reward_state(
		&"leaftown", &"01Cynthia", &"Npc001OldManHarry", &"ChapterI"
	)
	if bool(pending.has_value):
		return "reward ausente dejó de ser un estado pendiente."
	manager.resolve_story_reward(
		&"leaftown",
		&"01Cynthia",
		&"Npc001OldManHarry",
		&"ChapterI",
		false
	)
	var rejected: Dictionary = manager.get_story_reward_state(
		&"leaftown", &"01Cynthia", &"Npc001OldManHarry", &"ChapterI"
	)
	if not bool(rejected.has_value) or bool(rejected.value):
		return "reward=false no se conservó como resultado terminal."
	# Un segundo personaje y otro capítulo deben mantener estados independientes.
	manager.record_npc_contact(
		&"leaftown", &"02Belium", &"Npc001OldManHarry", &"ChapterII", &"test"
	)
	manager.resolve_story_reward(
		&"leaftown",
		&"02Belium",
		&"Npc001OldManHarry",
		&"ChapterII",
		true
	)
	var other_result: Dictionary = manager.get_story_reward_state(
		&"leaftown", &"02Belium", &"Npc001OldManHarry", &"ChapterII"
	)
	if not bool(other_result.has_value) or not bool(other_result.value):
		return "El estado no distingue personaje y capítulo."
	var untouched: Dictionary = manager.get_story_reward_state(
		&"leaftown", &"02Belium", &"Npc001OldManHarry", &"ChapterI"
	)
	if bool(untouched.has_value):
		return "El resultado se filtró entre capítulos."
	if FileAccess.get_file_as_bytes(partida.call(&"GetDatPath")) != dat_before:
		return "El pre-save escribió en disco antes de guardar."
	var saved: Dictionary = manager.save_progress()
	if saved.is_empty():
		return "Guardar no escribió la partida."
	if partida.call(&"LoadOrCreate") != "loaded":
		return "No se pudo releer la partida guardada."
	var dialogues: Dictionary = partida.call(&"GetStoryDialogues")
	if not (dialogues.get("areas", {}) as Dictionary).has("leaftown"):
		return "El guardado definitivo perdió el progreso narrativo."
	var files := DirAccess.get_files_at(ProjectSettings.globalize_path(TEST_DIR))
	var expected := PackedStringArray(["partida.dat"])
	if partida.call(&"IsJsonMirrorEnabled"):	# solo con el editor: su copia legible
		expected.append("partida.json")
	if files != expected:
		return "La carpeta de guardado contiene otros archivos: %s" % str(files)
	return ""
