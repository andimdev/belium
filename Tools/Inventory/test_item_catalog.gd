extends SceneTree
## Prueba del catálogo de objetos (Source/Inventory/ItemCatalog.cs, Resources/Pokemon/utils/items.json).
##   GODOT --headless --path . -s res://Tools/Inventory/test_item_catalog.gd
## Cada Poké Ball de la partida inicial y cada megapiedra de items.json tiene nombre e imagen, y las megapiedras coinciden
## con sus imágenes y con las fichas. No escribe nada.

const CATALOG := "res://Source/Inventory/ItemCatalog.cs"
const ITEMS := "res://Resources/Pokemon/utils/items.json"
const SPECIES := "res://Resources/Pokemon/species"
const SEED := "res://Resources/Save/partida_inicial.json"

var _ok := 0
var _fail := 0


func _initialize() -> void:
	_run.call_deferred()


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _summary(json: String) -> Dictionary:
	var result: Variant = load(CATALOG).call(&"Summary", json)
	return result if result is Dictionary else {}


func _check_item(items: Dictionary, id: String, expected_name: String) -> void:
	_check(items.has(id), "«%s» está en el catálogo" % id)
	if not items.has(id):
		return
	_check(items[id][0] == expected_name, "«%s» se llama «%s»" % [id, expected_name])
	_check(ResourceLoader.exists(items[id][1]) and load(items[id][1]) is Texture2D, "«%s» tiene imagen (%s)" % [id, items[id][1]])


func _collect_balls(node: Variant, balls: Dictionary) -> void:
	if node is Dictionary:
		if node.get("ball") is String:
			balls[node["ball"]] = true
		for value: Variant in node.values():
			_collect_balls(value, balls)
	elif node is Array:
		for value: Variant in node:
			_collect_balls(value, balls)


## Cada imagen de mega_stones tiene su piedra, no hay dos piedras para la misma mega y las fichas piden piedras que existen.
func _check_stones(stones: Dictionary) -> void:
	for file in ResourceLoader.list_directory("res://Resources/Materials/items/mega_stones"):
		if file.ends_with(".png"):
			_check(stones.has(file.get_basename()), "la imagen «%s» tiene su megapiedra" % file)
	var targets := {}
	for id: String in stones:
		var effect: Dictionary = stones[id]["effects"][0]
		var form := int(effect.get("form", 0))
		var target := "%s_%d" % [effect.get("species_id", ""), form]
		_check(form == (52 if id.ends_with("-y") or id.ends_with("-z") else 51), "«%s» lleva la forma que le toca" % id)
		_check(not targets.has(target), "«%s» no repite la mega %s" % [id, target])
		targets[target] = id
	for file in DirAccess.get_files_at(SPECIES):
		if not file.ends_with(".json"):
			continue
		var species: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(SPECIES + "/" + file))
		for form: Dictionary in species.get("forms", {}).get("list", []):
			for trigger: Dictionary in form.get("triggers", []):
				if trigger.get("method") == "mega":
					var target := "%s_%d" % [species["species_id"], int(form["index"])]
					_check(targets.get(target, "") == trigger["when"]["held_item"], "%s usa la piedra de su ficha" % target)


func _run() -> void:
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(ITEMS))
	var items := _summary("")

	var balls := {}
	_collect_balls(JSON.parse_string(FileAccess.get_file_as_string(SEED)), balls)
	_check(balls.size() > 1, "la partida inicial usa varias Poké Balls")
	for id: String in balls:
		_check_item(items, id, str(data.get("balls", {}).get(id, {}).get("name", "?")))
	var stones: Dictionary = data.get("mega_stone", {})
	for id: String in stones:
		_check_item(items, id, str(stones[id]["name"]))
	_check_stones(stones)
	_check(not items.has("balls") and not items.has("mega_stone"), "un grupo no es un objeto")

	# Objetos sueltos, un grupo nuevo y un id repetido (este último avisa en consola, a propósito).
	var mixed := _summary('{"loose":{"name":"Suelto","source":"a"},"new_group":{"x":{"name":"Primero","source":"b"}},"other":{"x":{"name":"Segundo","source":"c"}}}')
	_check(mixed.size() == 2 and mixed.has("loose"), "acepta objetos sueltos y grupos nuevos")
	_check(mixed.has("x") and mixed["x"][0] == "Primero", "con un id repetido vale el primero")

	print("Catálogo de objetos: %d correctas, %d fallos (%d balls, %d megapiedras)" % [_ok, _fail, balls.size(), stones.size()])
	quit(0 if _fail == 0 else 1)
