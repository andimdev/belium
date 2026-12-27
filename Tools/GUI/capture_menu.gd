extends SceneTree
## Capturas del menú real sobre el mapa a 1080×720, 1280×720 y 1920×1080 (con ventana, no headless):
##   GODOT --path . -s res://Tools/GUI/capture_menu.gd [-- <carpeta>]
## Por defecto guarda en Tools/GUI/_shots/. No guarda la partida.

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
const SIZES: Array[Vector2i] = [Vector2i(1080, 720), Vector2i(1280, 720), Vector2i(1920, 1080)]


func _init() -> void:
	_run.call_deferred()


func _run() -> void:
	var args := OS.get_cmdline_user_args()
	var folder := args[0] if not args.is_empty() else ProjectSettings.globalize_path("res://Tools/GUI/_shots")
	var map := (load(MAP) as PackedScene).instantiate()
	root.add_child(map)
	var overlay := root.get_node_or_null(^"Rendimiento") as CanvasLayer
	if overlay != null:
		overlay.visible = false	# el contador de FPS tapa el pie
	await create_timer(3.0).timeout
	map.get_node("UIRoot").call(&"_open_menu")
	for size in SIZES:
		root.size = size
		await create_timer(0.8).timeout
		await RenderingServer.frame_post_draw
		var image := root.get_texture().get_image()
		image.save_png("%s/menu_%dx%d.png" % [folder, size.x, size.y])
		print("menú %s → imagen %s" % [size, image.get_size()])
	quit()
