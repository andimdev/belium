extends SceneTree

## Prueba headless del guardado v1 (autoload Partida, Source/Save). Trabaja en user://SaveTest_v1 y la borra al
## terminar; no toca user://Saved salvo que el autoload lo cree al arrancar si no existía.
## Uso: GODOT --headless --path . -s res://Tools/Save/test_save_v1.gd
## Sale con 0 si todo pasa, 1 si algo falla.
##  1) semilla → .dat → releer: Cynthia, pm0350, nivel, movimientos; ida y vuelta .dat ⇄ .json
##  2) un byte cambiado en el .dat → corrupto (y se regenera desde la semilla)
##  3) mapa ejecutado solo (como F6): posición, orientación y CameraZone guardadas; zona cargada
##  4) guardar en otra posición, «reiniciar» (releer el .dat) y volver a abrir el mapa
##  5) mismo mapa por SceneLoader (Continuar) y mapa con otro map_id (aparición por defecto)
##  6) diálogos y NPC (SaveManager → Partida): contacto, checkpoint, recompensa, flag e historial solo en memoria
##     hasta Guardar; tras guardar todo está en partida.dat
##  8) IDs y personajes: trainer_id de 8 dígitos y secret_trainer_id de 64 hex, distintos entre dos partidas nuevas,
##     iguales en original_trainer; player_character/story_id inválidos o cruzados rechazados (json2dat y
##     SetPlayerCharacter); time lapse válido (cynthia_young ↔ cynthia_grown) aceptado
##  9) partida incluida en la build (Resources/Save/partida_incluida.dat): es válida, sin .dat se empieza con ella y
##     un .dat existente nunca se sustituye; «Partida nueva» sigue saliendo de la semilla
## 10) medallas y Prestigio: una partida sin ellas recibe las 8 sin obtener; ida y vuelta de una obtenida; se
##     rechazan una obtenida sin fecha y un Prestigio negativo
##  7) espejo partida.json (solo desarrollo): la condición es OS.has_feature("editor"); con el binario del editor la
##     carpeta contiene exactamente partida.dat y partida.json tras cada escritura y el .json coincide con el .dat.
##     Una build exportada (sin «editor») no se puede probar aquí: allí la carpeta debe tener solo partida.dat.

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
const TEST_DIR := "user://SaveTest_v1"
const SEED := "res://Resources/Save/partida_inicial.json"
const BUNDLED := "res://Resources/Save/partida_incluida.dat"
const MAP_ID := &"map_001_leaftown_201_verity_sandgem_town_202"

var _failures: Array[String] = []
var _partida: Node


func _init() -> void:
	call_deferred(&"_run")


func _check(ok: bool, message: String) -> void:
	print(("OK   " if ok else "FAIL ") + message)
	if not ok:
		_failures.append(message)


func _frames(count: int) -> void:
	for i in count:
		await physics_frame
		await process_frame


func _run() -> void:
	_partida = root.get_node_or_null(^"Partida")
	_check(_partida != null, "existe el autoload Partida")
	if _partida == null:
		_finish()
		return
	var real_dir: String = _partida.call(&"GetSaveDirectory")
	print("Partida al arrancar: %s (%s)" % [_partida.get(&"LastLoadStatus"), real_dir])
	_test_mirror_condition()
	_partida.call(&"SetSaveDirectory", TEST_DIR)
	_partida.call(&"DeleteSaveFiles")

	_test_seed_roundtrip()
	_test_trainer_ids_and_characters()
	_test_corruption()
	_test_bundled_save()
	await _test_isolated_map()
	await _test_save_and_restart()
	await _test_scene_loader_and_other_map()
	await _test_dialogue_state_in_dat()

	_partida.call(&"DeleteSaveFiles")
	DirAccess.remove_absolute(ProjectSettings.globalize_path(TEST_DIR + "/roundtrip.json"))
	DirAccess.remove_absolute(ProjectSettings.globalize_path(TEST_DIR + "/roundtrip.dat"))
	DirAccess.remove_absolute(ProjectSettings.globalize_path(TEST_DIR))
	_check(not DirAccess.dir_exists_absolute(ProjectSettings.globalize_path(TEST_DIR)), "carpeta de prueba borrada")
	_partida.call(&"SetSaveDirectory", real_dir)
	_partida.call(&"LoadOrCreate")
	_finish()


func _finish() -> void:
	print("")
	if _failures.is_empty():
		print("TODAS LAS PRUEBAS PASARON")
		quit(0)
	else:
		print("FALLARON %d: %s" % [_failures.size(), "; ".join(_failures)])
		quit(1)


func _test_seed_roundtrip() -> void:
	print("\n== 1. Semilla → .dat → releer")
	_check(_partida.call(&"LoadOrCreate") == "created", "sin .dat se crea desde la semilla")
	var dat: String = _partida.call(&"GetDatPath")
	_check_mirror("tras crear desde la semilla")
	_check(FileAccess.file_exists(dat), ".dat escrito: " + dat)
	var bytes := FileAccess.get_file_as_bytes(dat)
	_check(bytes.slice(0, 4).get_string_from_ascii() == "BLM1", "cabecera BLM1 (%d bytes)" % bytes.size())
	_check(bytes.hex_encode().find("pm0350".to_utf8_buffer().hex_encode()) < 0, "el .dat no contiene texto legible (pm0350)")
	_check(_partida.call(&"LoadOrCreate") == "loaded", "se relee el .dat existente")
	_check(_partida.call(&"GetPlayerCharacter") == "cynthia_grown", "personaje cynthia_grown")
	_check(_partida.call(&"GetStoryId") == "cynthia", "historia cynthia")
	var party: Array = _partida.call(&"GetPartySummary")
	_check(party.size() == 1, "equipo de 1 Pokémon")
	if party.size() == 1:
		var milotic: Dictionary = party[0]
		_check(milotic.species == "pm0350", "especie pm0350")
		_check(int(milotic.level) == 35 and int(milotic.hp) == 129, "nivel 35, PS 129")
		_check(Array(milotic.moves) == ["surf", "recover", "ice_beam", "aqua_ring"], "movimientos " + str(milotic.moves))
	var loc: Dictionary = _partida.call(&"GetLocationSummary")
	_check(loc.map_id == String(MAP_ID) and loc.zone_id == "sandgem_town", "ubicación de la semilla " + str(loc))
	# .dat → .json → .dat: el JSON es el de la semilla con fechas, trainer_id y 32 cajas completadas.
	var rt_json := TEST_DIR + "/roundtrip.json"
	var rt_dat := TEST_DIR + "/roundtrip.dat"
	_check(_partida.call(&"ConvertDatToJson", dat, rt_json) == "", "dat2json")
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(rt_json))
	var seed: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(SEED))
	_check(data.character.party[0].species == seed.character.party[0].species and data.character.party[0].moves == seed.character.party[0].moves, "JSON exportado = semilla (equipo)")
	_check(int(data.character.party[0].original_trainer.trainer_id) == int(data.character.trainer_id) and data.character.party[0].original_trainer.secret_trainer_id == data.character.secret_trainer_id, "IDs del personaje también en original_trainer del Milotic")
	_check(not data.character.party[0].original_trainer.has("character"), "original_trainer sin campo character")
	_check(data.character.boxes.size() == 32 and data.character.boxes[31].slots.size() == 30, "32 cajas de 30 plazas")
	_check_seed_boxes(data, seed)
	_check(int(data.character.unlocked_boxes) == 16 and int(data.character.hp) == 100, "16 cajas abiertas y 100 de vida al empezar")
	_check(_partida.call(&"UnlockBoxes", 4) == 20 and _partida.call(&"UnlockBoxes", 50) == 32, "la historia abre cajas, 32 como máximo")
	_partida.call(&"SetCharacterHp", 250)
	_check(_partida.call(&"GetCharacterHp") == 100, "la vida no pasa de 100")
	_partida.call(&"SetCharacterHp", -5)
	_check(_partida.call(&"GetCharacterHp") == 0, "la vida no baja de 0")
	_partida.call(&"SetCharacterHp", 100)
	_check(_partida.call(&"ConvertJsonToDat", rt_json, rt_dat) == "", "json2dat")
	_check(_partida.call(&"VerifyDat", rt_dat) == "", "el .dat reconvertido es válido")
	_test_old_boxes(data, rt_json, rt_dat)
	_test_full_boxes(data, rt_json, rt_dat)
	_test_medals(rt_json, rt_dat)
	FileAccess.open(rt_json, FileAccess.WRITE).store_string(FileAccess.get_file_as_string(rt_json).replace("\"level\": 35", "\"level\": 900"))
	_check(_partida.call(&"ConvertJsonToDat", rt_json, rt_dat) != "", "json2dat rechaza un nivel 900")
	DirAccess.remove_absolute(ProjectSettings.globalize_path(rt_json))
	DirAccess.remove_absolute(ProjectSettings.globalize_path(rt_dat))


## La partida nueva trae en las cajas todos los demás Pokémon del juego, sin repetir uid y con el entrenador nuevo.
func _check_seed_boxes(data: Dictionary, seed: Dictionary) -> void:
	var expected: Array = []
	for box: Dictionary in seed.character.boxes:
		expected.append_array(box.slots.map(func(p: Dictionary) -> String: return p.uid))
	var found: Array = []
	var own := true
	for box: Dictionary in data.character.boxes:
		for p: Variant in box.slots:
			if p != null:
				found.append(p.uid)
				own = own and p.original_trainer.secret_trainer_id == data.character.secret_trainer_id
	_check(found == expected and found.size() == 59, "los %d Pokémon de las cajas de la semilla, en orden" % found.size())
	_check(own, "todos con el entrenador de la partida nueva")
	var uids := {}
	for uid: String in found + [data.character.party[0].uid]:
		uids[uid] = true
	_check(uids.size() == found.size() + 1, "ningún uid repetido")


## Guarda `boxes` ([caja, plaza, uid]) en cajas de otro tamaño, la carga y devuelve dónde queda cada uid, o el error.
func _convert_boxes(current: Dictionary, box_count: int, slot_count: int, places: Array, json_path: String, dat_path: String) -> Variant:
	var old := current.duplicate(true)
	var boxes: Array = []
	for i in box_count:
		var slots: Array = []
		slots.resize(slot_count)
		boxes.append({"name": "Caja %d" % (i + 1), "slots": slots})
	for place: Array in places:
		var stored: Dictionary = old.character.party[0].duplicate(true)
		stored.uid = place[2]
		boxes[place[0]].slots[place[1]] = stored
	old.character.boxes = boxes
	var original := FileAccess.get_file_as_string(json_path)
	# JSON.stringify escribe los enteros como «35.0», y la partida espera «35».
	var whole := RegEx.create_from_string("(?<=\\d)\\.0(?=[,\\]}])")
	FileAccess.open(json_path, FileAccess.WRITE).store_string(whole.sub(JSON.stringify(old), "", true))
	var error: String = _partida.call(&"ConvertJsonToDat", json_path, dat_path)
	if not error.is_empty():
		FileAccess.open(json_path, FileAccess.WRITE).store_string(original)
		return error
	_partida.call(&"ConvertDatToJson", dat_path, json_path)
	var new_boxes: Array = JSON.parse_string(FileAccess.get_file_as_string(json_path)).character.boxes
	var found := {}
	for i in new_boxes.size():
		if new_boxes[i].slots.size() != 30:
			_check(false, "la caja %d queda en 30 plazas" % (i + 1))
		for j in new_boxes[i].slots.size():
			if new_boxes[i].slots[j] != null:
				found[new_boxes[i].slots[j].uid] = [i, j]
	_check(new_boxes.size() == 32, "queda en 32 cajas")
	FileAccess.open(json_path, FileAccess.WRITE).store_string(original)
	return found


## Las partidas de 36 cajas de 30 plazas y las de 32 de 36 pasan a 32 de 30 sin perder ni mover lo que ya cabía.
func _test_old_boxes(current: Dictionary, json_path: String, dat_path: String) -> void:
	var found: Variant = _convert_boxes(current, 36, 30, [[0, 21, "a"], [31, 29, "b"], [35, 7, "c"]], json_path, dat_path)
	_check(found == {"a": [0, 21], "b": [31, 29], "c": [0, 0]}, "36×30: el de la caja 36 pasa a la 1 y los demás no se mueven " + str(found))
	found = _convert_boxes(current, 32, 36, [[0, 0, "a"], [0, 29, "b"], [0, 30, "c"], [4, 35, "d"], [31, 33, "e"]], json_path, dat_path)
	_check(found == {"a": [0, 0], "b": [0, 29], "c": [0, 1], "d": [0, 2], "e": [0, 3]}, "32×36: los de las plazas 31-36 pasan a huecos libres " + str(found))


## Cajas llenas: si lo que sobra cabe justo, se carga entero; con uno más, no se carga y no se escribe nada.
func _test_full_boxes(current: Dictionary, json_path: String, dat_path: String) -> void:
	var places: Array = []
	for box in 32:
		for slot in 36:
			if places.size() < 960:
				places.append([box, slot, "p%d" % places.size()])
	var found: Variant = _convert_boxes(current, 32, 36, places, json_path, dat_path)
	_check(found is Dictionary and found.size() == 960, "960 Pokémon con plazas 31-36 ocupadas: caben todos")
	places.append([31, 35, "uno_mas"])
	DirAccess.remove_absolute(ProjectSettings.globalize_path(dat_path))
	found = _convert_boxes(current, 32, 36, places, json_path, dat_path)
	_check(found is String and "no caben" in found, "961 Pokémon: no se carga («%s»)" % str(found).left(120))
	_check(not FileAccess.file_exists(dat_path), "y no se escribe ningún .dat")
	_partida.call(&"ConvertJsonToDat", json_path, dat_path)


## Trabaja sobre el texto del .json para no convertir sus enteros en decimales.
func _test_medals(json: String, dat: String) -> void:
	var original := FileAccess.get_file_as_string(json)
	var ids: Array = JSON.parse_string(original).character.medals.map(func(b: Dictionary) -> String: return b.id)
	_check(ids == ["coal", "forest", "cobble", "fen", "relic", "mine", "icicle", "beacon"], "la semilla, sin «medals», recibe las 8 medallas")
	_check(int(_partida.call(&"GetContinueSummary")["badges"]) == 0, "ninguna obtenida al empezar")
	var empty := "\"obtained\": false,\n        \"obtained_at\": null,\n        \"points\": 0,"
	var won := "\"obtained\": true,\n\"obtained_at\": {\"year\": 1, \"season\": \"winter\", \"day\": 8, \"minute\": 980},\n\"points\": 50,"
	var at := original.find(empty)
	_check(at > 0, "formato de una medalla sin obtener")
	var tail := original.substr(at + empty.length())
	var cases := {
		"una medalla obtenida": [original.left(at) + won + tail, true],
		"una obtenida sin fecha": [original.left(at) + empty.replace("false", "true") + tail, false],
		"un Prestigio negativo": [original.replace("\"prestige\": 0", "\"prestige\": -1"), false],
	}
	for what: String in cases:
		FileAccess.open(json, FileAccess.WRITE).store_string(cases[what][0])
		var error: String = _partida.call(&"ConvertJsonToDat", json, dat)
		_check(error.is_empty() == cases[what][1], "%s: %s" % [what, "se acepta" if error.is_empty() else error])
		if cases[what][1]:
			_partida.call(&"ConvertDatToJson", dat, json)
			var medal: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(json)).character.medals[0]
			_check(medal.obtained and int(medal.points) == 50 and int(medal.obtained_at.day) == 8, "y se lee igual")
	FileAccess.open(json, FileAccess.WRITE).store_string(original)


func _test_corruption() -> void:
	print("\n== 2. Un byte cambiado → corrupto")
	var dat: String = _partida.call(&"GetDatPath")
	var original := FileAccess.get_file_as_bytes(dat)
	for offset in [5, 20, original.size() / 2, original.size() - 1]:
		var bytes := original.duplicate()
		bytes[offset] = bytes[offset] ^ 0x01
		var f := FileAccess.open(dat, FileAccess.WRITE)
		f.store_buffer(bytes)
		f.close()
		var error: String = _partida.call(&"VerifyDat", dat)
		_check(not error.is_empty(), "byte %d cambiado → «%s»" % [offset, error])
	_check(_partida.call(&"LoadOrCreate") == "corrupt_regenerated", "al cargar se trata como corrupto y se regenera desde la semilla")
	_check(_partida.call(&"VerifyDat", dat) == "", "el .dat regenerado es válido")
	_check_mirror("tras regenerar el corrupto")


func _test_bundled_save() -> void:
	print("\n== 9. Partida incluida en la build")
	_check(_partida.get(&"UseBundledSave") == not OS.has_feature("editor"), "la partida incluida solo se usa en una build exportada")
	_check(_partida.call(&"VerifyDat", BUNDLED) == "", "partida_incluida.dat es válida")
	_partida.call(&"DeleteSaveFiles")
	_partida.set(&"UseBundledSave", true)
	_check(_partida.call(&"LoadOrCreate") == "created_from_bundled", "sin .dat se empieza con la partida incluida")
	var party: Array = _partida.call(&"GetPartySummary")
	var play_time := int(_partida.call(&"GetPlayTimeSeconds"))
	_check(play_time > 0, "conserva el tiempo de juego (%d s)" % play_time)
	_check(_partida.call(&"LoadOrCreate") == "loaded" and _partida.call(&"GetPartySummary") == party, "la segunda vez se lee su propio .dat")
	_check(_partida.call(&"StartNewGameFromSeed") and _partida.call(&"GetPartySummary").size() == 1, "«Partida nueva» sale de la semilla")
	_check(_partida.call(&"WriteCurrent") and _partida.call(&"LoadOrCreate") == "loaded" and _partida.call(&"GetPartySummary").size() == 1, "la partida incluida no sustituye un .dat existente")
	_partida.set(&"UseBundledSave", not OS.has_feature("editor"))
	_partida.call(&"DeleteSaveFiles")
	_partida.call(&"LoadOrCreate")


func _open_map(map_id_override := "") -> Node3D:
	var map := (load(MAP) as PackedScene).instantiate() as Node3D
	if not map_id_override.is_empty():
		map.set(&"map_id", map_id_override)
	var report := [null]
	var on_applied := func(r: Dictionary) -> void: report[0] = r
	_partida.connect(&"LocationApplied", on_applied)
	root.add_child(map)
	for i in 300:
		if report[0] != null:
			break
		await _frames(1)
	_partida.disconnect(&"LocationApplied", on_applied)
	await _frames(3)
	return map


func _player(map: Node) -> Node3D:
	return map.get_node(map.get(&"player_path")) as Node3D


func _expect_at(map: Node3D, cell: Vector2, zone: String, facing: String, label: String) -> void:
	var player := _player(map)
	var report: Dictionary = _partida.call(&"GetLastLocationReport")
	var p := player.global_position
	_check(bool(report.get("applied", false)), "%s: posición guardada aplicada" % label)
	_check(is_equal_approx(p.x, cell.x) and is_equal_approx(p.z, cell.y), "%s: jugador en (%.2f, %.2f), esperado (%s, %s)" % [label, p.x, p.z, cell.x, cell.y])
	_check(map.call(&"get_active_camera_zone_id") == StringName(zone), "%s: zona activa «%s» (esperada «%s»)" % [label, map.call(&"get_active_camera_zone_id"), zone])
	_check(bool(report.get("zones_loaded", false)) and bool(report.get("ok", false)), "%s: zona cargada antes de soltar al jugador (%s frames)" % [label, report.get("wait_frames")])
	_check(str(player.get(&"FacingDirection")) == facing, "%s: mira «%s»" % [label, player.get(&"FacingDirection")])
	_check(bool(player.get(&"ControlEnabled")), "%s: control devuelto al jugador" % label)


func _test_isolated_map() -> void:
	print("\n== 3. Mapa ejecutado solo (como F6)")
	var map := await _open_map()
	_expect_at(map, Vector2(64, 71), "sandgem_town", "down", "mapa solo")
	var streamer := map.get_node(^"World/Systems/ZoneStreamer")
	_check(bool(streamer.call(&"IsZoneLoaded", &"SandGem Town")), "ZoneStreamer cargó «SandGem Town»")
	map.queue_free()
	await _frames(2)


func _test_save_and_restart() -> void:
	print("\n== 4. Guardar en otra posición y reiniciar")
	var map := await _open_map()
	var player := _player(map)
	var target: Vector3 = player.call(&"GroundPosition", Vector3(-2, 10, 14), true)
	player.global_position = target
	player.call(&"ResetVisualInterpolation")
	player.call(&"SetFacing", &"up")
	await _frames(4)
	_check(map.call(&"get_active_camera_zone_id") == &"leaftown", "tras mover a Cynthia la zona es leaftown")
	_check(bool(_partida.call(&"SaveFromMap", map)), "SaveFromMap devuelve true")
	_check_mirror("tras SaveFromMap")
	map.queue_free()
	await _frames(2)
	_check(_partida.call(&"LoadOrCreate") == "loaded", "«reinicio»: se relee el .dat")
	var loc: Dictionary = _partida.call(&"GetLocationSummary")
	_check(loc.zone_id == "leaftown" and loc.facing == "up", "el .dat guarda leaftown mirando arriba " + str(loc))
	map = await _open_map()
	_expect_at(map, Vector2(-2, 14), "leaftown", "up", "tras reiniciar")
	map.queue_free()
	await _frames(2)


func _test_scene_loader_and_other_map() -> void:
	print("\n== 5. SceneLoader (Continuar) y otro mapa")
	var loader := root.get_node(^"SceneLoader")
	var report := [null]
	var on_applied := func(r: Dictionary) -> void: report[0] = r
	_partida.connect(&"LocationApplied", on_applied)
	# Continuar (load_new_play.gd) avisa «no está registrado» si has_scene(map_id guardado) es false.
	var saved_map := StringName(str((_partida.call(&"GetLocationSummary") as Dictionary).get("map_id", "")))
	_check(saved_map == MAP_ID, "la partida guarda el map_id nuevo «%s»" % saved_map)
	_check(bool(loader.call(&"has_scene", saved_map)), "SceneLoader tiene registrado el map_id guardado (Continuar sin aviso)")
	_check(not bool(loader.call(&"has_scene", &"map_001_3d")), "el id viejo map_001_3d ya no está registrado")
	var title_script := load("res://Scripts/load_new_play.gd") as GDScript
	_check(StringName(title_script.get_script_constant_map().get("DEFAULT_MAP_ID", &"")) == MAP_ID, "load_new_play.DEFAULT_MAP_ID = map_id nuevo")
	var probe := (load(MAP) as PackedScene).instantiate()
	_check(StringName(probe.get(&"map_id")) == MAP_ID, "el .tscn del mapa declara map_id = " + str(probe.get(&"map_id")))
	probe.free()
	var loaded: bool = await loader.call(&"load_map", MAP_ID, &"", {}, {"transition": &"none"})
	for i in 300:
		if report[0] != null:
			break
		await _frames(1)
	_partida.disconnect(&"LocationApplied", on_applied)
	await _frames(3)
	_check(loaded, "SceneLoader.load_map(%s)" % MAP_ID)
	_check(StringName(loader.get(&"current_scene_id")) == MAP_ID, "SceneLoader.current_scene_id = " + str(loader.get(&"current_scene_id")))
	var scene := current_scene as Node3D
	if scene != null:
		_expect_at(scene, Vector2(-2, 14), "leaftown", "up", "por SceneLoader")
		current_scene = null
		scene.queue_free()
		await _frames(2)
	var other := (load(MAP) as PackedScene).instantiate() as Node3D
	other.set(&"map_id", "otro_mapa")
	root.add_child(other)
	await _frames(3)
	var r: Dictionary = _partida.call(&"GetLastLocationReport")
	var p := _player(other).global_position
	_check(r.get("reason") == "other_map" and not bool(r.applied), "otro map_id: no se aplica la posición guardada")
	_check(is_equal_approx(p.x, 64) and is_equal_approx(p.z, 71), "otro map_id: aparición por defecto (%.2f, %.2f)" % [p.x, p.z])
	other.queue_free()
	await _frames(2)


func _expected_files() -> PackedStringArray:
	if OS.has_feature("editor"):
		return PackedStringArray(["partida.dat", "partida.json"])
	return PackedStringArray(["partida.dat"])


func _test_mirror_condition() -> void:
	print("
== 0. Condición del espejo partida.json")
	var mirror: bool = _partida.call(&"IsJsonMirrorEnabled")
	_check(mirror == OS.has_feature("editor"), "IsJsonMirrorEnabled (%s) == OS.has_feature(\"editor\") (%s)" % [mirror, OS.has_feature("editor")])
	var source := FileAccess.get_file_as_string("res://Source/Save/SaveService.cs")
	_check(source.contains("JsonMirrorEnabled => OS.HasFeature(\"editor\");"), "SaveService evalúa la condición con OS.HasFeature(\"editor\")")
	_check(mirror, "este proceso usa el binario del editor → escribe el espejo (una build exportada no se puede probar aquí)")


## La carpeta contiene exactamente los archivos esperados y partida.json == contenido de partida.dat.
func _check_mirror(label: String) -> void:
	_check(_saved_files() == _expected_files(), "%s: carpeta = %s" % [label, str(_saved_files())])
	if not OS.has_feature("editor"):
		return
	var tmp := "user://SaveTest_v1_mirror_check.json"
	_check(_partida.call(&"ConvertDatToJson", _partida.call(&"GetDatPath"), tmp) == "", "%s: dat2json para comparar" % label)
	var from_dat := FileAccess.get_file_as_string(tmp)
	DirAccess.remove_absolute(ProjectSettings.globalize_path(tmp))
	var mirror := FileAccess.get_file_as_string(_partida.call(&"GetJsonPath"))
	_check(not mirror.is_empty() and mirror == from_dat, "%s: partida.json coincide byte a byte con el .dat descifrado" % label)


func _saved_files() -> PackedStringArray:
	var files := DirAccess.get_files_at(ProjectSettings.globalize_path(TEST_DIR))
	files.sort()
	return files


func _test_dialogue_state_in_dat() -> void:
	print("
== 6. Diálogos y NPC dentro de partida.dat")
	var saves := root.get_node_or_null(^"SaveManager")
	_check(saves != null, "existe el autoload SaveManager")
	if saves == null:
		return
	# Partida nueva en memoria: la historia empieza vacía.
	_check(bool(saves.call(&"create_new_game").size() > 0), "create_new_game delega en Partida (memoria)")
	_check(not bool(saves.call(&"has_npc_contact", &"leaftown", &"01Cynthia", &"Npc001OldManHarry")), "partida nueva sin contactos")
	var dat: String = _partida.call(&"GetDatPath")
	var before := FileAccess.get_file_as_bytes(dat)
	var json_before := FileAccess.get_file_as_string(_partida.call(&"GetJsonPath"))
	var map := await _open_map()
	_check(bool(saves.call(&"update_pre_save_context", &"leaftown", MAP_ID, &"town")), "contexto de área")
	_check(bool(saves.call(&"record_npc_contact", &"leaftown", &"01Cynthia", &"Npc001OldManHarry", &"ChapterI", &"leaftown.Npc001OldManHarry.01Cynthia.ChapterI")), "contacto con Harry")
	saves.call(&"set_story_checkpoint", &"leaftown", &"01Cynthia", &"Npc001OldManHarry", &"ChapterI", &"I_Content002")
	saves.call(&"apply_dialogue_effects", [
		{"type": "set_flag", "key": "harry_met", "value": true},
		{"type": "resolve_story_reward", "area_id": "leaftown", "character_id": "02Belium", "npc_id": "Npc001OldManHarry", "chapter_id": "ChapterII", "value": true},
	])
	saves.call(&"record_dialogue_completed", &"leaftown.Npc001OldManHarry.01Cynthia.ChapterI")
	_check(saves.call(&"get_story_checkpoint", &"leaftown", &"01Cynthia", &"Npc001OldManHarry", &"ChapterI") == &"I_Content002", "checkpoint en memoria")
	var other: Dictionary = saves.call(&"get_story_reward_state", &"leaftown", &"02Belium", &"Npc001OldManHarry", &"ChapterII")
	var untouched: Dictionary = saves.call(&"get_story_reward_state", &"leaftown", &"02Belium", &"Npc001OldManHarry", &"ChapterI")
	_check(bool(other.has_value) and bool(other.value) and not bool(untouched.has_value), "recompensa separada por personaje y capítulo")
	_check(saves.call(&"get_story_flag", &"harry_met", false) == true, "flag harry_met en memoria")
	_check(FileAccess.get_file_as_bytes(dat) == before, "antes de Guardar el .dat no cambia (pre-save solo en memoria)")
	_check(_saved_files() == _expected_files(), "antes de Guardar la carpeta = " + str(_saved_files()))
	_check(FileAccess.get_file_as_string(_partida.call(&"GetJsonPath")) == json_before, "antes de Guardar el .json tampoco cambia")
	_check(bool(_partida.call(&"SaveFromMap", map)), "Guardar (SaveFromMap)")
	map.queue_free()
	await _frames(2)
	_check_mirror("después de Guardar")
	# «Reinicio»: se relee el .dat y todo sigue ahí.
	_check(_partida.call(&"LoadOrCreate") == "loaded", "«reinicio»: se relee el .dat")
	_check(bool(saves.call(&"has_npc_contact", &"leaftown", &"01Cynthia", &"Npc001OldManHarry")), "contacto con Harry guardado")
	_check(saves.call(&"get_story_checkpoint", &"leaftown", &"01Cynthia", &"Npc001OldManHarry", &"ChapterI") == &"I_Content002", "checkpoint guardado")
	_check(bool(saves.call(&"has_completed_dialogue", &"leaftown.Npc001OldManHarry.01Cynthia.ChapterI")), "historial de diálogo guardado")
	_check(saves.call(&"get_story_flag", &"harry_met", false) == true, "flag harry_met guardado")
	var rt_json := TEST_DIR + "/story.json"
	_check(_partida.call(&"ConvertDatToJson", dat, rt_json) == "", "dat2json de la partida guardada")
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(rt_json))
	DirAccess.remove_absolute(ProjectSettings.globalize_path(rt_json))
	var story: Dictionary = data.get("story", {})
	_check(story.get("flags", {}).get("harry_met") == true, "story.flags.harry_met en el .dat")
	_check(story.get("dialogues", {}).get("areas", {}).has("leaftown"), "story.dialogues.areas.leaftown en el .dat")
	_check(story.get("dialogues", {}).get("history", {}).has("leaftown.Npc001OldManHarry.01Cynthia.ChapterI"), "story.dialogues.history en el .dat")
	_check(Array(story.get("visited_zones", [])).has("leaftown"), "story.visited_zones incluye leaftown")
	# Guardar desde el mapa 2D antiguo (save_progress) también escribe solo partida.dat.
	_check(not (saves.call(&"save_progress", {"player_position": {"x": 1.0, "y": 2.0}}) as Dictionary).is_empty(), "save_progress (2D) delega en Partida")
	_check_mirror("tras save_progress")
	var mirror_data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(_partida.call(&"GetJsonPath")))
	_check(mirror_data.get("story", {}).get("flags", {}).get("harry_met") == true, "el espejo partida.json muestra story.flags.harry_met")


func _ids_of(data: Dictionary) -> Array:
	return [int(data.character.trainer_id), str(data.character.secret_trainer_id)]


func _is_hex64(value: String) -> bool:
	if value.length() != 64:
		return false
	for ch in value:
		if not "0123456789abcdef".contains(ch):
			return false
	return true


func _test_trainer_ids_and_characters() -> void:
	print("\n== 8. IDs de entrenador y personajes")
	var seed_text := FileAccess.get_file_as_string(SEED)
	var seed: Dictionary = JSON.parse_string(seed_text)
	_check(not seed.character.has("trainer_id") and not seed.character.has("secret_trainer_id"), "la semilla no trae IDs de entrenador")
	_check(seed.player_character == "cynthia_grown" and seed.story_id == "cynthia" and seed.character.location.map_id == String(MAP_ID), "semilla: cynthia_grown, historia cynthia, map_id nuevo")
	# Dos partidas nuevas (solo memoria) → IDs válidos y distintos.
	var ids: Array = []
	for i in 2:
		_check(bool(_partida.call(&"StartNewGameFromSeed")), "partida nueva %d desde la semilla" % (i + 1))
		var t: Dictionary = _partida.call(&"GetTrainerIds")
		ids.append([int(t.trainer_id), str(t.secret_trainer_id)])
		_check(int(t.trainer_id) >= 10000000 and int(t.trainer_id) <= 99999999, "partida %d: trainer_id %d de 8 dígitos" % [i + 1, int(t.trainer_id)])
		_check(_is_hex64(str(t.secret_trainer_id)), "partida %d: secret_trainer_id de 64 hex en minúscula" % (i + 1))
	_check(ids[0][0] != ids[1][0] and ids[0][1] != ids[1][1], "las dos partidas nuevas tienen IDs distintos " + str([ids[0][0], ids[1][0]]))
	# Time lapse: cambia el personaje dentro de la historia; nunca a otra.
	_check(bool(_partida.call(&"SetPlayerCharacter", "cynthia_young")), "SetPlayerCharacter(cynthia_young) aceptado (misma historia)")
	_check(bool(_partida.call(&"SetPlayerCharacter", "cynthia_grown")), "SetPlayerCharacter(cynthia_grown) aceptado")
	_check(not bool(_partida.call(&"SetPlayerCharacter", "cyrus")), "SetPlayerCharacter(cyrus) rechazado (otra historia)")
	_check(not bool(_partida.call(&"SetPlayerCharacter", "cynthia")), "SetPlayerCharacter(cynthia) rechazado (no existe)")
	_check(_partida.call(&"GetPlayerCharacter") == "cynthia_grown" and _partida.call(&"GetStoryId") == "cynthia", "tras los rechazos sigue cynthia_grown / cynthia")
	# Archivos con valores inválidos → json2dat los rechaza.
	var dat: String = _partida.call(&"GetDatPath")
	var base_json := TEST_DIR + "/ids_base.json"
	var bad_json := TEST_DIR + "/ids_bad.json"
	var bad_dat := TEST_DIR + "/ids_bad.dat"
	_check(_partida.call(&"ConvertDatToJson", dat, base_json) == "", "dat2json base")
	# Se edita el texto (no parse/stringify: Godot escribiría los enteros como 1.0 y el fallo sería otro).
	var base := FileAccess.get_file_as_string(base_json)
	var base_data: Dictionary = JSON.parse_string(base)
	var tid := str(int(base_data.character.trainer_id))
	var secret := str(base_data.character.secret_trainer_id)
	var ot_start := base.find("\"original_trainer\": {")
	var ot_old := base.substr(ot_start, base.find("}", ot_start) - ot_start + 1) if ot_start >= 0 else "<no original_trainer>"
	_check(ot_old.contains("\"trainer_id\": " + tid) and ot_old.contains("\"secret_trainer_id\": \"" + secret + "\"") and not ot_old.contains("\"character\""), "el JSON exportado tiene original_trainer con los dos IDs y sin character")
	var cases := {
		"player_character inválido": ["\"player_character\": \"cynthia_grown\"", "\"player_character\": \"cynthia\""],
		"player_character de otra historia": ["\"player_character\": \"cynthia_grown\"", "\"player_character\": \"lucas\""],
		"story_id inválido": ["\"story_id\": \"cynthia\"", "\"story_id\": \"cynthia_grown\""],
		"trainer_id de 5 dígitos": ["\"trainer_id\": %s," % tid, "\"trainer_id\": 52713,"],
		"secret_trainer_id en mayúsculas": ["\"secret_trainer_id\": \"%s\"" % secret, "\"secret_trainer_id\": \"%s\"" % secret.to_upper()],
		"original_trainer sin IDs": [ot_old, "\"original_trainer\": {}"],
	}
	_write_text(bad_json, base.replace("\"player_character\": \"cynthia_grown\"", "\"player_character\": \"cynthia_young\""))
	var ok_error: String = _partida.call(&"ConvertJsonToDat", bad_json, bad_dat)
	_check(ok_error.is_empty(), "json2dat acepta cynthia_young en la historia cynthia " + ok_error)
	for label in cases:
		var pair: Array = cases[label]
		_check(base.contains(pair[0]), "%s: el texto a cambiar existe" % label)
		_write_text(bad_json, base.replace(pair[0], pair[1]))
		var error: String = _partida.call(&"ConvertJsonToDat", bad_json, bad_dat)
		_check(not error.is_empty(), "json2dat rechaza %s → «%s»" % [label, error])
	for path in [base_json, bad_json, bad_dat]:
		DirAccess.remove_absolute(ProjectSettings.globalize_path(path))
	# Volver a la partida escrita en disco (la de la semilla) para las pruebas siguientes.
	_check(_partida.call(&"LoadOrCreate") == "loaded", "se vuelve a la partida en disco")


func _write_text(path: String, text: String) -> void:
	var f := FileAccess.open(path, FileAccess.WRITE)
	f.store_string(text)
	f.close()
