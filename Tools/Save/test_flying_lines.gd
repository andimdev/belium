extends SceneTree
## Prueba de character.flying_lines (Docs/sistema_guardado.md §3 y Docs/seguidor_volador.md):
##   GODOT --headless --path . -s res://Tools/Save/test_flying_lines.gd
## Partida sin el campo, con null y con repetidos; toda la línea evolutiva; formas y megas; ficha que falta a mitad de la línea; guardar y volver a
## cargar. Trabaja con una copia, que borra; la partida de verdad solo se lee.

const Party := preload("res://Tools/Pokemon/flight_party.gd")
const FOLDER := "user://_test_flying_lines"

var _ok := 0
var _fail := 0
var _partida: Node


func _initialize() -> void:
	_run.call_deferred()


func _check(cond: bool, what: String) -> void:
	if cond:
		_ok += 1
	else:
		_fail += 1
		print("  FALLA: ", what)


func _lines() -> Array:
	return Array(_partida.call(&"GetFlyingLines"))


func _flies(species: String) -> bool:
	return bool(_partida.call(&"IsSpeciesFlying", species))


## Escribe la copia con ese valor (o sin el campo) y la carga.
func _load_with(value: Variant, absent := false) -> void:
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(FOLDER + "/partida.json"))
	data["character"].erase("flying_lines")
	if not absent:
		data["character"]["flying_lines"] = value
	var error: String = Party.write(_partida, FOLDER, data)
	_check(error.is_empty(), "se lee con %s (%s)" % ["el campo ausente" if absent else str(value), error])


func _run() -> void:
	_partida = root.get_node(^"Partida")
	var real_dir := str(_partida.call(&"GetSaveDirectory"))
	_check(str(Party.make(_partida, FOLDER, ["pm0398", "pm0006", "pm0398_51"])).is_empty(), "copia de la partida")
	var before: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(FOLDER + "/partida.json"))

	_load_with(null, true)
	_check(_lines().is_empty() and not _flies("pm0398"), "partida antigua: todos caminan")
	var version := int(before["format_version"])
	_load_with(null)
	_check(_lines().is_empty(), "null: vacío")
	_load_with(["pm0396", "pm0396", "", "pm0398", "pm0004"])
	_check(_lines() == ["pm0396", "pm0004"], "sin repetidos ni vacíos y con la primera de cada línea: %s" % [_lines()])

	_load_with([])
	_check(bool(_partida.call(&"SetSpeciesFlying", "pm0398", true)), "Staraptor vuela")
	_check(_flies("pm0396") and _flies("pm0397") and _flies("pm0398") and not _flies("pm0006"), "Starly y Staravia también; Charizard no")
	_check(_flies(str(_partida.call(&"GetPartySummary")[2]["species"])), "y Mega-Staraptor, que en la partida es Staraptor en forma 51")
	_partida.call(&"SetSpeciesFlying", "pm0006", true)
	_check(_flies("pm0004") and _lines() == ["pm0396", "pm0004"], "línea de Charizard (sus megas son la misma especie): %s" % [_lines()])
	_partida.call(&"SetSpeciesFlying", "pm0397", false)
	_check(not _flies("pm0398") and not _flies("pm0396") and _flies("pm0006"), "Staravia camina: toda su línea camina")
	_partida.call(&"SetSpeciesFlying", "pm0376", true)
	_check(_flies("pm0376") and _lines()[-1] == "pm0375", "Metagross, con la ficha de Metang sin hacer: %s" % [_lines()])
	_partida.call(&"SetSpeciesFlying", "pm0445", true)
	_partida.call(&"SetSpeciesFlying", "pm0445", true)
	_check(_lines().count("pm0443") == 1, "Garchomp, una sola vez: %s" % [_lines()])
	_partida.call(&"SetSpeciesFlying", "pm0149", true)
	_check(_flies("pm0147") and _flies("pm0148") and _lines()[-1] == "pm0147", "Dragonite: su línea empieza en Dratini: %s" % [_lines()])
	_partida.call(&"SetSpeciesFlying", "pm0150", true)
	_check(_flies("pm0150") and _lines()[-1] == "pm0150", "Mewtwo: no evoluciona, su línea es él: %s" % [_lines()])
	_partida.call(&"SetSpeciesFlying", "pm0402", true)
	_check(_flies("pm0402") and _lines()[-1] == "pm0401", "Kricketune: su línea empieza en Kricketot: %s" % [_lines()])
	_check(not bool(_partida.call(&"SetSpeciesFlying", "", true)) and not _flies(""), "especie vacía: nada")

	# Guardar y volver a cargar.
	var saved := _lines()
	_partida.call(&"LoadOrCreate")
	_check(_lines().is_empty(), "sin guardar, se pierde")
	for line: String in saved:
		_partida.call(&"SetSpeciesFlying", line, true)
	_check(bool(_partida.call(&"WriteCurrent")), "guarda")
	_partida.call(&"SetSpeciesFlying", "pm0396", true)
	_partida.call(&"LoadOrCreate")
	_check(_lines() == saved, "tras guardar y cargar es igual: %s" % [_lines()])
	_check(str(_partida.call(&"ConvertDatToJson", FOLDER + "/partida.dat", FOLDER + "/partida.json")).is_empty(), "a json")
	var after: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(FOLDER + "/partida.json"))
	_check(after["character"]["flying_lines"] == saved and int(after["format_version"]) == version, "en el archivo, con la misma versión")

	Party.restore(_partida, FOLDER, real_dir)
	print("Líneas que vuelan: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
