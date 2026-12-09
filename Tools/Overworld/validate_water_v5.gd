extends SceneTree
## Valida el agua v5: compila los dos shaders, revisa los materiales y que las dos mallas de agua del mapa
## tengan el shader, subdivisiones y el nodo WaterSurface3D. Uso:
##   godot --headless --path . --script res://Tools/Overworld/validate_water_v5.gd

const MAP := "res://Maps/Map_001_leaftown_201_verity_sandgemtown_202.tscn"
const SHADERS := ["res://Shaders/water_pond.gdshader", "res://Shaders/water_lake_verity.gdshader"]
const WATERS := {
	"World/Leaftown/Props/Leaftown/LeaftownPondWater": "res://Shaders/water_pond.gdshader",
	"World/Leaftown/Props/Lake Verity/LakeVerityWater": "res://Shaders/water_lake_verity.gdshader",
}

var _fails := 0


func _initialize() -> void:
	for path: String in SHADERS:
		var shader := load(path) as Shader
		_check(shader != null, "carga %s" % path)
		if shader == null:
			continue
		var names := []
		for u: Dictionary in shader.get_shader_uniform_list():
			names.append(u.name)
		print("  %s: %d uniforms" % [path, names.size()])
		for needed: String in ["clarity", "chaos", "wave_height", "foam_amount", "glint_density"]:
			_check(needed in names, "%s expone '%s'" % [path.get_file(), needed])

	var packed := load(MAP) as PackedScene
	_check(packed != null, "carga el mapa")
	if packed:
		var root := packed.instantiate()
		for node_path: String in WATERS:
			var mesh := root.get_node_or_null(node_path) as MeshInstance3D
			_check(mesh != null, "existe %s" % node_path)
			if mesh == null:
				continue
			var mat := mesh.material_override as ShaderMaterial
			_check(mat != null and mat.shader and mat.shader.resource_path == WATERS[node_path], "%s usa %s" % [mesh.name, WATERS[node_path]])
			var plane := mesh.mesh as PlaneMesh
			_check(plane != null and plane.subdivide_width >= 20 and plane.subdivide_depth >= 20, "%s tiene subdivisiones (%s)" % [mesh.name, plane])
			_check(mesh.get_script() != null, "%s tiene WaterSurface3D" % mesh.name)
			print("  %s visible=%s" % [mesh.name, mesh.visible])
		root.free()

	print("WATER V5: %s (%d fallos)" % ["OK" if _fails == 0 else "FALLA", _fails])
	quit(1 if _fails else 0)


func _check(ok: bool, label: String) -> void:
	print(("  ok   " if ok else "  FAIL ") + label)
	if not ok:
		_fails += 1
