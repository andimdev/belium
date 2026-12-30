extends SceneTree
## Mira que ningún Pokémon salga con los pies o la cabeza cortados en el submenú Pokémon (PokemonPartyStage, encuadre entero), en la pose y el giro
## con los que se abre. Las colas y alas que se salgan por los lados no cuentan, ni el humo. Ejecutar con cada Pokémon nuevo.
##   GODOT --path . -s res://Tools/Pokemon/test_party_stage_fit.gd [-- --only pm0149,pm0006_51]
## Necesita ventana (en headless no hay imagen que mirar). No toca la partida.

const STAGE := "res://Source/UI/Pokemon/PokemonPartyStage.cs"
const SPECIES := "res://Resources/Pokemon/species"
const MODELS := "res://Resources/Pokemon/3D"
const SIZE := Vector2i(530, 510)	# el del submenú a 1280×720

var _ok := 0
var _fail := 0


func _initialize() -> void:
	_run.call_deferred(OS.get_cmdline_user_args())


func _run(args: PackedStringArray) -> void:
	var only: PackedStringArray = args[args.find("--only") + 1].split(",") if "--only" in args else PackedStringArray()
	var stage := (load(STAGE) as Script).new() as Control
	root.add_child(stage)
	stage.size = SIZE
	await process_frame
	for file: String in DirAccess.get_files_at(SPECIES):
		var key := file.get_basename()
		if not only.is_empty() and not key in only:
			continue
		var id := key.get_slice("_", 0)
		var form := int(key.get_slice("_", 1)) if "_" in key else 0
		if not (FileAccess.file_exists("%s/%s/%s.glb.import" % [MODELS, id, key]) or FileAccess.file_exists("%s/%s/%s/%s.glb.import" % [MODELS, id, key, key])):
			continue
		var data: Dictionary = JSON.parse_string(FileAccess.get_file_as_string("%s/%s" % [SPECIES, file]))
		var yaw := float(((data.get("visual", {}) as Dictionary).get("menu", {}) as Dictionary).get("rotation_y", 20))
		stage.call(&"ShowPokemonShiny", id, form, "male", false, yaw)
		var limit := Time.get_ticks_msec() + 15000
		while stage.modulate.a < 0.99 and Time.get_ticks_msec() < limit:
			await process_frame
		for smoke: Node in stage.find_children("*", "GPUParticles3D", true, false):
			(smoke as Node3D).visible = false	# el humo y las pavesas pueden salirse
		await process_frame
		await RenderingServer.frame_post_draw
		var used := (stage.get_child(0) as SubViewport).get_texture().get_image().get_used_rect()
		var ok := used.has_area() and used.position.y > 0 and used.end.y < SIZE.y
		print("%s %s: de %d a %d de %d" % ["OK   " if ok else "FALLA", key, used.position.y, used.end.y, SIZE.y])
		if ok:
			_ok += 1
		else:
			_fail += 1
	print("Encuadre del submenú: %d correctas, %d fallos" % [_ok, _fail])
	quit(0 if _fail == 0 else 1)
