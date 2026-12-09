extends SceneTree

## Prueba headless del nodo genérico de personaje (paso 2, Docs/personajes.md). Trabaja en user://CharacterTest y la
## borra al terminar; no toca la partida real (user://Saved), solo la relee al final.
## Uso: GODOT --headless --path . -s res://Tools/Characters/test_character_visual.gd
## Sale con 0 si todo pasa, 1 si algo falla.
##  1) cynthia_grown (historia cynthia): sprites de Cynthia, posición guardada (64, 71) mirando abajo, como F6
##  2) cyrus (historia belium) guardado en Hojaverde (-2, 14) mirando arriba: sprites de Cyrus y esa posición
##  3) lucas (historia lucas_dawn): sin hoja → respaldo cynthia_grown, con aviso
##  4) time lapse en caliente: Partida.SetPlayerCharacter cambia los sprites del jugador ya en el mapa
##  5) NPC suelto (CharacterId fijo, sin partida) y personaje desconocido → respaldo
## En cada caso: 12 animaciones base (idle/walk/run × down/left/right/up) con 1/4/4 cuadros de la hoja correcta,
## material con la hoja, pixel_size, altura de los pies y cápsula de colisión del catálogo.

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
const PLAYER_SCENE := "res://Scenes/Character/player_3d.tscn"
const VISUAL_SCRIPT := "res://Source/Characters/CharacterVisual3D.cs"
const CATALOG := "res://Resources/Character/characters.json"
const TEST_DIR := "user://CharacterTest"
const DIRECTIONS := ["down", "left", "right", "up"]
const BASE := {"idle": [1, 1.0], "walk": [4, 5.0], "run": [4, 8.0]}

var _failures: Array[String] = []
var _partida: Node
var _catalog: Dictionary
var _base_json := ""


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
	_catalog = JSON.parse_string(FileAccess.get_file_as_string(CATALOG))
	_check(_catalog.characters.size() == 6, "el catálogo tiene 6 personajes")
	for id in ["cynthia_young", "cynthia_grown", "belium", "cyrus", "lucas", "dawn"]:
		_check(_catalog.characters.has(id), "catálogo: «%s»" % id)

	var real_dir: String = _partida.call(&"GetSaveDirectory")
	_partida.call(&"SetSaveDirectory", TEST_DIR)
	_partida.call(&"DeleteSaveFiles")
	_check(bool(_partida.call(&"StartNewGameFromSeed")) and bool(_partida.call(&"WriteCurrent")), "partida de prueba desde la semilla")
	var base_path := TEST_DIR + "/base.json"
	_check(_partida.call(&"ConvertDatToJson", _partida.call(&"GetDatPath"), base_path) == "", "dat2json de la base")
	_base_json = FileAccess.get_file_as_string(base_path)

	await _test_case("cynthia_grown", "cynthia", "", "cynthia_grown", false, Vector2(64, 71), "down")
	await _test_case("cyrus", "belium", "leaftown", "cyrus", false, Vector2(-2, 14), "up")
	await _test_case("lucas", "lucas_dawn", "", "cynthia_grown", true, Vector2(64, 71), "down")
	await _test_time_lapse()
	await _test_npc()

	_partida.call(&"DeleteSaveFiles")
	for f in ["base.json", "case.json"]:
		DirAccess.remove_absolute(ProjectSettings.globalize_path(TEST_DIR + "/" + f))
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
		print("FALLARON %d:" % _failures.size())
		for f in _failures:
			print("  - " + f)
		quit(1)


## Escribe una partida con ese personaje (y, si zone no está vacía, en Hojaverde) y abre el mapa como con F6.
func _write_save(character: String, story: String, zone: String) -> void:
	var text := _base_json
	text = text.replace('"player_character": "cynthia_grown"', '"player_character": "%s"' % character)
	text = text.replace('"story_id": "cynthia"', '"story_id": "%s"' % story)
	if not zone.is_empty():
		var re := RegEx.create_from_string('"position": \\[[^\\]]*\\]')
		text = re.sub(text, '"position": [-2.0, 10.0, 14.0]')
		text = text.replace('"zone_id": "sandgem_town"', '"zone_id": "%s"' % zone)
		text = text.replace('"facing": "down"', '"facing": "up"')
	var case_path := TEST_DIR + "/case.json"
	var f := FileAccess.open(case_path, FileAccess.WRITE)
	f.store_string(text)
	f.close()
	_check(_partida.call(&"ConvertJsonToDat", case_path, _partida.call(&"GetDatPath")) == "", "%s: json2dat acepta la partida" % character)
	_check(_partida.call(&"LoadOrCreate") == "loaded", "%s: partida cargada" % character)
	_check(_partida.call(&"GetPlayerCharacter") == character and _partida.call(&"GetStoryId") == story, "%s: player_character/story_id = %s/%s" % [character, character, story])


func _open_map() -> Node3D:
	var map := (load(MAP) as PackedScene).instantiate() as Node3D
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


func _test_case(character: String, story: String, zone: String, expected_sheet: String, fallback: bool, cell: Vector2, facing: String) -> void:
	print("\n== %s (historia %s)" % [character, story])
	_write_save(character, story, zone)
	var map := await _open_map()
	var player := map.get_node_or_null(^"World/Player3D") as Node3D
	_check(player != null and map.get_node(map.get(&"player_path")) == player, "%s: el mapa tiene World/Player3D y es su player_path" % character)
	if player == null:
		map.free()
		return
	var p := player.global_position
	_check(is_equal_approx(p.x, cell.x) and is_equal_approx(p.z, cell.y), "%s: posición guardada respetada (%.2f, %.2f), esperada %s" % [character, p.x, p.z, cell])
	_check(str(player.get(&"FacingDirection")) == facing, "%s: mira «%s»" % [character, player.get(&"FacingDirection")])
	var report: Dictionary = _partida.call(&"GetLastLocationReport")
	_check(bool(report.get("ok", false)), "%s: zona guardada cargada y activa (%s)" % [character, report.get("actual_zone")])
	var visual := player.get_node(^"CharacterVisual")
	_check(str(visual.get(&"RequestedCharacterId")) == character, "%s: el nodo pidió «%s»" % [character, visual.get(&"RequestedCharacterId")])
	_check(str(visual.get(&"AppliedCharacterId")) == expected_sheet and bool(visual.get(&"UsingFallback")) == fallback,
		"%s: se ven los sprites de «%s» (respaldo: %s)" % [character, visual.get(&"AppliedCharacterId"), visual.get(&"UsingFallback")])
	_check_visual(player, expected_sheet, character)
	map.free()
	await _frames(2)


## Comprueba sprite, animaciones, material, altura y colisión de un cuerpo con CharacterVisual3D.
func _check_visual(body: Node3D, sheet_character: String, label: String) -> void:
	var def: Dictionary = _catalog.characters[sheet_character]
	var sheet_path := "res://Resources/Character/" + str(def.spritesheet)
	var sprite := body.get_node(^"AnimatedSprite3D") as AnimatedSprite3D
	var frames := sprite.sprite_frames
	_check(frames != null, "%s: el sprite tiene SpriteFrames" % label)
	if frames == null:
		return
	var w := int(def.frame_size[0])
	var h := int(def.frame_size[1])
	var ok_anims := true
	var problems: Array[String] = []
	for anim_name in BASE:
		for d in DIRECTIONS:
			var anim := StringName("%s_%s" % [anim_name, d])
			if not frames.has_animation(anim):
				ok_anims = false
				problems.append("falta " + anim)
				continue
			if frames.get_frame_count(anim) != BASE[anim_name][0] or not is_equal_approx(frames.get_animation_speed(anim), BASE[anim_name][1]):
				ok_anims = false
				problems.append("%s: %d cuadros a %.1f" % [anim, frames.get_frame_count(anim), frames.get_animation_speed(anim)])
			for i in frames.get_frame_count(anim):
				var atlas := frames.get_frame_texture(anim, i) as AtlasTexture
				var row: int = int(_catalog.base_animations.direction_rows[d])
				if atlas == null or atlas.atlas.resource_path != sheet_path or atlas.region != Rect2(i * w, row * h, w, h):
					ok_anims = false
					problems.append("%s[%d] región/hoja" % [anim, i])
	_check(ok_anims, "%s: 12 animaciones base con cuadros de %s %s" % [label, sheet_path.get_file(), problems])
	_check(frames.get_animation_names().size() == 12 + (def.extra_animations as Dictionary).size(), "%s: sin animaciones de más (%d)" % [label, frames.get_animation_names().size()])
	var mat := sprite.material_override as ShaderMaterial
	var tex: Texture2D = (mat.get_shader_parameter(&"sprite_texture") as Texture2D) if mat != null else null
	_check(tex != null and tex.resource_path == sheet_path, "%s: el material iluminado usa %s" % [label, tex.resource_path if tex else "nada"])
	_check(mat != null and mat.shader.resource_path == "res://Shaders/character_sprite_lit.gdshader", "%s: material con character_sprite_lit.gdshader" % label)
	_check(is_equal_approx(sprite.pixel_size, float(def.pixel_size)), "%s: pixel_size %.3f" % [label, sprite.pixel_size])
	var expected_y := (float(def.feet_pixel) - h / 2.0) * float(def.pixel_size)
	var offset: Vector3 = body.get(&"SpriteOffset") if body.get(&"SpriteOffset") != null else sprite.position
	_check(is_equal_approx(offset.y, expected_y), "%s: sprite a %.4f m (pies en el suelo, esperado %.4f)" % [label, offset.y, expected_y])
	var shape := (body.get_node(^"CollisionShape3D") as CollisionShape3D)
	var capsule := shape.shape as CapsuleShape3D
	_check(capsule != null and is_equal_approx(capsule.radius, float(def.collision.radius)) and is_equal_approx(capsule.height, float(def.collision.height))
		and is_equal_approx(shape.position.y, float(def.collision.height) / 2.0), "%s: cápsula de colisión del catálogo" % label)


func _test_time_lapse() -> void:
	print("\n== Time lapse con el jugador en el mapa")
	_write_save("cynthia_grown", "cynthia", "")
	var map := await _open_map()
	var player := map.get_node(^"World/Player3D") as Node3D
	var visual := player.get_node(^"CharacterVisual")
	_check(bool(_partida.call(&"SetPlayerCharacter", "cynthia_young")), "SetPlayerCharacter(cynthia_young)")
	_check(str(visual.get(&"RequestedCharacterId")) == "cynthia_young" and bool(visual.get(&"UsingFallback")), "el jugador pasa a cynthia_young (sin hoja: respaldo)")
	_check_visual(player, "cynthia_grown", "cynthia_young (respaldo)")
	_check(bool(_partida.call(&"SetPlayerCharacter", "cynthia_grown")), "SetPlayerCharacter(cynthia_grown)")
	_check(str(visual.get(&"RequestedCharacterId")) == "cynthia_grown" and not bool(visual.get(&"UsingFallback")), "vuelve a cynthia_grown")
	map.free()
	await _frames(2)


func _test_npc() -> void:
	print("\n== NPC suelto (CharacterId fijo)")
	var body := CharacterBody3D.new()
	body.name = "NpcPrueba"
	var sprite := AnimatedSprite3D.new()
	sprite.name = "AnimatedSprite3D"
	body.add_child(sprite)
	var shape := CollisionShape3D.new()
	shape.name = "CollisionShape3D"
	body.add_child(shape)
	var visual: Node = (load(VISUAL_SCRIPT) as Script).new()
	visual.name = "CharacterVisual"
	visual.set(&"CharacterId", "cyrus")
	body.add_child(visual)
	root.add_child(body)
	await _frames(1)
	_check(str(visual.get(&"AppliedCharacterId")) == "cyrus", "NPC con CharacterId cyrus (la partida es %s)" % _partida.call(&"GetPlayerCharacter"))
	_check_visual(body, "cyrus", "NPC cyrus")
	_check(bool(visual.call(&"SetCharacter", "dawn")) and bool(visual.get(&"UsingFallback")), "NPC dawn: respaldo")
	_check(bool(visual.call(&"SetCharacter", "nadie")) and str(visual.get(&"AppliedCharacterId")) == "cynthia_grown", "personaje desconocido: respaldo cynthia_grown")
	body.free()
