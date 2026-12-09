extends SceneTree

## Conversor de la partida .dat ⇄ .json (solo desarrollo; Tools/Save está excluido de la exportación).
## Usa el mismo código que el juego (autoload Partida, Source/Save/SaveService.cs): valida, cifra y firma.
##
## Uso (desde la carpeta del proyecto; GODOT = Godot_v4.7.2-stable_mono_win64_console.exe):
##   GODOT --headless --path . -s res://Tools/Save/save_convert.gd -- dat2json [entrada.dat] [salida.json]
##   GODOT --headless --path . -s res://Tools/Save/save_convert.gd -- json2dat [entrada.json] [salida.dat]
##   GODOT --headless --path . -s res://Tools/Save/save_convert.gd -- verify [archivo.dat]
## Sin rutas se usan user://Saved/partida.dat y user://Saved/partida.json. Acepta rutas absolutas o user://.
## Flujo para editar la partida: dat2json → editar el .json (con el juego cerrado) → json2dat.
## En desarrollo (juego ejecutado con el binario del editor) el juego ya escribe partida.json junto al .dat en
## cada guardado, así que dat2json solo hace falta para otras rutas o para regenerarlo. json2dat no borra el
## .json: tras convertir, partida.dat y partida.json tienen el mismo contenido. Una build exportada nunca
## escribe partida.json.

const DEFAULT_DAT := "user://Saved/partida.dat"
const DEFAULT_JSON := "user://Saved/partida.json"


func _init() -> void:
	call_deferred(&"_run")


func _run() -> void:
	var args := OS.get_cmdline_user_args()
	var partida := root.get_node_or_null(^"Partida")
	if partida == null:
		printerr("save_convert: no existe el autoload Partida.")
		quit(2)
		return
	if args.is_empty():
		printerr("save_convert: indica dat2json, json2dat o verify (ver la cabecera del script).")
		quit(2)
		return
	var command := args[0]
	var error := ""
	match command:
		"dat2json":
			var src := args[1] if args.size() > 1 else DEFAULT_DAT
			var dst := args[2] if args.size() > 2 else DEFAULT_JSON
			error = partida.call(&"ConvertDatToJson", src, dst)
			if error.is_empty():
				print("OK %s -> %s" % [ProjectSettings.globalize_path(src), ProjectSettings.globalize_path(dst)])
		"json2dat":
			var src := args[1] if args.size() > 1 else DEFAULT_JSON
			var dst := args[2] if args.size() > 2 else DEFAULT_DAT
			error = partida.call(&"ConvertJsonToDat", src, dst)
			if error.is_empty():
				print("OK %s -> %s" % [ProjectSettings.globalize_path(src), ProjectSettings.globalize_path(dst)])
		"verify":
			var src := args[1] if args.size() > 1 else DEFAULT_DAT
			error = partida.call(&"VerifyDat", src)
			if error.is_empty():
				print("OK %s es válido" % ProjectSettings.globalize_path(src))
		_:
			error = "comando desconocido «%s»" % command
	if not error.is_empty():
		printerr("save_convert: " + error)
		quit(1)
		return
	quit(0)
