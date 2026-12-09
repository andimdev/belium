extends SceneTree
## Capturas del agua v5 con el renderer real (no headless). Uso:
##   godot --path . --script res://Tools/Overworld/capture_water_v5.gd -- <carpeta_salida>
## Saca el estanque y el Lago Veraz con viento nocturno, moderado y tormenta, de dia, y unos frames seguidos
## del lago para ver el movimiento.

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"

var _out := "user://water_v5"
var _map: Node
var _cam: Camera3D


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() > 0:
		_out = args[0]
	DirAccess.make_dir_recursive_absolute(_out)
	_run.call_deferred()


func _run() -> void:
	_map = (load(MAP) as PackedScene).instantiate()
	root.add_child(_map)
	var tod := _map.get_node_or_null("Sky/TimeOfDay")
	_cam = Camera3D.new()
	_cam.fov = 42.0
	_cam.far = 400.0
	root.add_child(_cam)
	_cam.make_current()
	await _frames(30)

	var pond := _map.get_node("World/Leaftown/Props/Leaftown/LeaftownPondWater") as Node3D
	var lake := _map.get_node("World/Leaftown/Props/Lake Verity/LakeVerityWater") as Node3D
	var p := pond.global_position
	var l := lake.global_position
	print("pond ", p, " lake ", l)

	var shots := [
		["estanque", p, Vector3(-11.0, 11.0, 0.0)],
		["estanque_cerca", p + Vector3(-2.0, 0.0, 2.0), Vector3(-6.0, 6.0, 0.0)],
		["lago_orilla", l + Vector3(-15.0, 0.0, 6.0), Vector3(-12.0, 12.0, 0.0)],
		["lago_general", l, Vector3(-38.0, 34.0, 0.0)],
	]
	var states := [["brisa_nocturna", 0], ["brisa_moderada", 1], ["tormenta", 2]]
	if OS.get_cmdline_user_args().size() > 1:
		states = [["brisa_moderada", 1]]
	var viento := root.get_node_or_null("Viento")
	for st: Array in states:
		if viento:
			viento.call("set_state", st[1], true)
		if tod:
			tod.set("current_time", 11.5)
		await _wait(22.0)   # deja que el oleaje alcance el viento (inercia de WaterSurface3D)
		for shot: Array in shots:
			_aim(shot[1], shot[2])
			await _frames(6)
			_save("%s_%s" % [shot[0], st[0]])
		if st[1] >= 1:
			_aim(shots[2][1], shots[2][2])
			for i in 30:
				await _wait(0.066)
				_save("seq_lago_%s_%02d" % [st[0], i])
	if viento:
		viento.call("set_state", 1, true)
	if tod:
		tod.set("current_time", 21.5)
	await _wait(4.0)
	for shot: Array in [shots[0], shots[2]]:
		_aim(shot[1], shot[2])
		await _frames(6)
		_save("%s_noche" % shot[0])
	print("CAPTURAS LISTAS en ", _out)
	quit(0)


func _aim(target: Vector3, offset: Vector3) -> void:
	_cam.global_position = target + offset
	_cam.look_at(target, Vector3.UP)


func _save(name: String) -> void:
	var img := root.get_viewport().get_texture().get_image()
	img.save_png(_out.path_join(name + ".png"))
	print("guardada ", name)


func _frames(n: int) -> void:
	for i in n:
		await process_frame


func _wait(seconds: float) -> void:
	await create_timer(seconds).timeout
