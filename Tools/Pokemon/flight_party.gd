extends RefCounted
## Equipo de prueba para el seguidor volador (Docs/seguidor_volador.md): una copia de la partida con los Pokémon que se pidan. La de
## verdad solo se lee. Lo usan test_follower_flight.gd y test_flight_ui.gd, y [method bring] las de Garchomp, Metagross y Togekiss.

## Los que pueden elegir: especie, con _forma o _female.
const FLYERS := ["pm0396", "pm0396_female", "pm0397", "pm0397_female", "pm0398", "pm0398_female", "pm0398_51", "pm0006", "pm0006_51", "pm0006_52",
	"pm0445", "pm0445_female", "pm0445_51", "pm0376", "pm0487", "pm0149", "pm0150", "pm0150_51", "pm0402", "pm0402_female"]


static func species_of(key: String) -> String:
	return key.get_slice("_", 0)


static func form_of(key: String) -> int:
	var second := key.get_slice("_", 1) if "_" in key else ""
	return int(second) if second.is_valid_int() else 0


## Pone en [param folder] una copia de la partida con esos Pokémon en el equipo (hasta 6; uid test0000, test0001…) y la carga. [param changes]
## se mezcla en character. Devuelve "" o el error.
static func make(partida: Node, folder: String, keys: Array, changes := {}) -> String:
	var json := folder + "/partida.json"
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(folder))
	var error := str(partida.call(&"ConvertDatToJson", partida.call(&"GetDatPath"), json))
	if not error.is_empty():
		return error
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(json))
	var model: Dictionary = data["character"]["party"][0]
	var party := []
	for i in keys.size():
		var pokemon := model.duplicate(true)
		pokemon.merge({"uid": "test%04d" % i, "species": species_of(keys[i]), "form": form_of(keys[i]), "shiny": false, "nickname": "",
			"gender": "f" if str(keys[i]).ends_with("_female") else "m", "hp": 30, "held_item": ""}, true)
		party.append(pokemon)
	data["character"]["party"] = party
	data["character"]["follower"] = "test0000"
	data["character"]["flying_lines"] = []	# lo que el jugador haya elegido en su partida no cuenta: se empieza en tierra
	(data["character"] as Dictionary).merge(changes, true)
	return write(partida, folder, data)


## Si ese Pokémon está en una caja, carga una copia de la partida (en [param folder]) con él en el equipo, sin quitar al seguidor. Si ya está en el
## equipo no hace nada. Si no está en la partida lo crea con [param fallback] (species, form…); sin él, es un error. Devuelve "" o el error.
static func bring(partida: Node, folder: String, uid: String, fallback := {}) -> String:
	for p: Dictionary in partida.call(&"GetPartySummary"):
		if str(p.get("uid", "")) == uid:
			return ""
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(folder))
	var error := str(partida.call(&"ConvertDatToJson", partida.call(&"GetDatPath"), folder + "/partida.json"))
	if not error.is_empty():
		return error
	var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(folder + "/partida.json"))
	var party: Array = data["character"]["party"]
	var slot := free_slot(party, str(partida.call(&"GetFollower")))
	for box: Dictionary in data["character"]["boxes"]:
		var slots: Array = box["slots"]
		for i in slots.size():
			if slots[i] is Dictionary and str(slots[i].get("uid", "")) == uid:
				var out: Variant = party[slot]
				party[slot] = slots[i]
				slots[i] = out
				return write(partida, folder, data)
	if fallback.is_empty():
		return "%s no está en la partida" % uid
	var created: Dictionary = (party[slot] as Dictionary).duplicate(true)
	created.merge({"uid": uid, "form": 0, "gender": "m", "shiny": false, "nickname": "", "hp": 30, "held_item": ""}, true)
	created.merge(fallback, true)
	party[slot] = created
	return write(partida, folder, data)


## La última plaza del equipo que no es la del seguidor.
static func free_slot(party: Array, follower: String) -> int:
	return 0 if str(party[-1].get("uid", "")) == follower else party.size() - 1


## Escribe esos datos como partida.dat de [param folder] y la carga.
static func write(partida: Node, folder: String, data: Dictionary) -> String:
	var json := folder + "/partida.json"
	var integers := RegEx.create_from_string("(-?\\d+)\\.0(?=[,\\s}\\]])")	# JSON.parse_string da decimales a los enteros
	var file := FileAccess.open(json, FileAccess.WRITE)
	file.store_string(integers.sub(JSON.stringify(data, "  "), "$1", true))
	file.close()
	var error := str(partida.call(&"ConvertJsonToDat", json, folder + "/partida.dat"))
	if error.is_empty():
		partida.call(&"SetSaveDirectory", folder)
		partida.call(&"LoadOrCreate")
	return error


## Borra la copia y vuelve a la partida de [param real_dir], sin escribirla.
static func restore(partida: Node, folder: String, real_dir: String) -> void:
	if str(partida.call(&"GetSaveDirectory")) != real_dir:
		partida.call(&"DeleteSaveFiles")
		partida.call(&"SetSaveDirectory", real_dir)
		partida.call(&"LoadOrCreate")
	DirAccess.remove_absolute(ProjectSettings.globalize_path(folder))
