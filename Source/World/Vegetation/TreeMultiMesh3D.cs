using System.Collections.Generic;
using Godot;

namespace Belium.World.Vegetation;

/// <summary>
/// Dibuja muchos árboles iguales con MultiMeshInstance3D: una por capa del GLB (tronco, ramas, otoño,
/// primavera, nieve), por bloque del mapa y por tipo de sombra. Versión C# de
/// <c>Scripts/World/tree_multimesh_builder.gd</c> (misma escena de árbol, mismas capas, mismo viento).
///
/// Sombras: un MultiMesh comparte <c>cast_shadow</c> para todas sus instancias, así que cada bloque se parte
/// en dos: los árboles del borde exterior (con sombra) y los de dentro (sin sombra). El borde lo decide
/// <see cref="TreeEdgeClassifier"/>. Con <see cref="EdgeShadowsOnly"/> = false todos proyectan sombra, como
/// antes.
///
/// Proxy de sombra: si hay <see cref="ShadowProxyScene"/> (tree_1_shadow_proxy.glb, ~240 triángulos en vez de
/// ~3500), las capas visibles no proyectan sombra y la sombra la dibuja otra MultiMesh con el proxy en modo
/// <c>ShadowsOnly</c>, con el mismo viento. Si no hay proxy, el propio árbol proyecta la sombra.
///
/// Las MultiMesh se generan al cargar (también en el editor) y no se guardan en la escena. En el juego se
/// añade un GlbLayerController (GDScript) para la nieve y la estación, igual que con los GLB.
/// </summary>
[Tool]
[GlobalClass]
public partial class TreeMultiMesh3D : Node3D
{
	private static readonly StringName GeneratedMeta = "tree_multimesh_generated";
	private static readonly StringName MethodAttach = "attach";
	private const string WindShaderPath = "res://Shaders/tree_wind.gdshader";
	private const string GlbLayerControllerPath = "res://Scripts/Import/glb_layer_controller.gd";

	private static readonly StringName PAlbedoTex = "albedo_tex";
	private static readonly StringName PUseAlbedoTex = "use_albedo_tex";
	private static readonly StringName PAlbedoColor = "albedo_color";
	private static readonly StringName PRoughness = "roughness";
	private static readonly StringName PMetallic = "metallic";
	private static readonly StringName PWindStrength = "wind_strength";
	private static readonly StringName PWindSpeed = "wind_speed";
	private static readonly StringName PWindMinHeight = "wind_min_height";
	private static readonly StringName PWindDirection = "wind_direction";

	private PackedScene _treeScene;
	private PackedScene _shadowProxyScene;
	private string _shadowProxyMeshName = "Tree Shadow Proxy";
	private Vector3[] _positions = [];
	private Godot.Collections.Array<Transform3D> _transforms = [];
	private float _chunkSize = 32f;
	private bool _edgeShadowsOnly = true;
	private float _edgeNeighborRadius = 5f;
	private float _edgeGapDegrees = 100f;
	private int _edgeRows = 1;
	private bool _useWind = true;
	private float _windStrength = 0.042f;
	private float _windSpeed = 1.2f;
	private float _windMinHeight = 0.6f;
	private Vector2 _windDirection = new(0.7071f, 0.7071f);

	private readonly List<ShaderMaterial> _windMaterials = [];
	private bool _rebuildQueued;

	/// <summary>Escena del árbol (el GLB importado).</summary>
	[Export]
	public PackedScene TreeScene { get => _treeScene; set { _treeScene = value; QueueRebuild(); } }

	/// <summary>Origen de cada árbol, relativo a este nodo. Sin rotación ni escala.</summary>
	[Export]
	public Vector3[] Positions { get => _positions; set { _positions = value ?? []; QueueRebuild(); } }

	/// <summary>Árboles con transform completo (posición, rotación y escala), relativo a este nodo.</summary>
	[Export]
	public Godot.Collections.Array<Transform3D> Transforms { get => _transforms; set { _transforms = value ?? []; QueueRebuild(); } }

	/// <summary>Lado de cada bloque. Bloques más pequeños = mejor culling pero más llamadas de dibujo.</summary>
	[Export(PropertyHint.Range, "4,256,1")]
	public float ChunkSize { get => _chunkSize; set { _chunkSize = value; QueueRebuild(); } }

	/// <summary>Nombres de los MeshInstance3D del GLB que se convierten en capas.</summary>
	[Export]
	public string[] MeshLayers { get; set; } = ["Trunk", "Branches", "Branches Autumn", "Branches Spring", "Snow"];

	/// <summary>Capas visibles mientras no haya GlbLayerController (editor y arranque).</summary>
	[Export]
	public string[] InitiallyVisible { get; set; } = ["Trunk", "Branches"];

	/// <summary>Sombra de los árboles del borde (o de todos si <see cref="EdgeShadowsOnly"/> está apagado).</summary>
	[Export]
	public GeometryInstance3D.ShadowCastingSetting CastShadows { get; set; } = GeometryInstance3D.ShadowCastingSetting.On;

	[ExportGroup("Proxy de sombra")]
	/// <summary>GLB con la malla simplificada que proyecta la sombra. Vacío = sombra del árbol completo.</summary>
	[Export]
	public PackedScene ShadowProxyScene { get => _shadowProxyScene; set { _shadowProxyScene = value; QueueRebuild(); } }

	/// <summary>Nombre del MeshInstance3D del proxy dentro de su GLB.</summary>
	[Export]
	public string ShadowProxyMeshName { get => _shadowProxyMeshName; set { _shadowProxyMeshName = value; QueueRebuild(); } }

	[ExportGroup("Sombras solo en el borde")]
	/// <summary>Solo los árboles del borde exterior proyectan sombra; los de dentro no.</summary>
	[Export]
	public bool EdgeShadowsOnly { get => _edgeShadowsOnly; set { _edgeShadowsOnly = value; QueueRebuild(); } }

	/// <summary>Distancia (m, plano XZ) para considerar vecino a otro árbol. ~1.5 × separación entre árboles.</summary>
	[Export(PropertyHint.Range, "1,20,0.1,suffix:m")]
	public float EdgeNeighborRadius { get => _edgeNeighborRadius; set { _edgeNeighborRadius = value; QueueRebuild(); } }

	/// <summary>Hueco angular sin vecinos a partir del cual un árbol cuenta como borde.</summary>
	[Export(PropertyHint.Range, "45,270,1,suffix:°")]
	public float EdgeGapDegrees { get => _edgeGapDegrees; set { _edgeGapDegrees = value; QueueRebuild(); } }

	/// <summary>Filas exteriores que proyectan sombra (1 = solo la de fuera).</summary>
	[Export(PropertyHint.Range, "1,5,1")]
	public int EdgeRows { get => _edgeRows; set { _edgeRows = value; QueueRebuild(); } }

	/// <summary>Árboles con sombra / total tras el último rebuild (informativo, no se guarda).</summary>
	public string ShadowStats { get; private set; } = "";

	[ExportGroup("Viento")]
	/// <summary>Balanceo por shader (tree_wind.gdshader). Apágalo para ver los materiales originales del GLB.</summary>
	[Export]
	public bool UseWind { get => _useWind; set { _useWind = value; QueueRebuild(); } }

	[Export(PropertyHint.Range, "0,0.2,0.001")]
	public float WindStrength { get => _windStrength; set { _windStrength = value; UpdateWindParams(); } }

	[Export(PropertyHint.Range, "0,5,0.01")]
	public float WindSpeed { get => _windSpeed; set { _windSpeed = value; UpdateWindParams(); } }

	/// <summary>Altura (local del GLB) desde la que el árbol empieza a moverse.</summary>
	[Export(PropertyHint.Range, "0,3,0.01")]
	public float WindMinHeight { get => _windMinHeight; set { _windMinHeight = value; UpdateWindParams(); } }

	/// <summary>Ignorada mientras el shader use el viento global (autoload Viento).</summary>
	[Export]
	public Vector2 WindDirection { get => _windDirection; set { _windDirection = value; UpdateWindParams(); } }

	public int TreeCount => _positions.Length + _transforms.Count;

	public override void _Ready()
	{
		Rebuild();
		if (!Engine.IsEditorHint())
			GD.Load<Script>(GlbLayerControllerPath)?.Call(MethodAttach, this);
	}

	private void QueueRebuild()
	{
		if (!IsInsideTree() || _rebuildQueued)
			return;
		_rebuildQueued = true;
		Callable.From(() => { _rebuildQueued = false; Rebuild(); }).CallDeferred();
	}

	/// <summary>Vuelve a generar todas las MultiMesh.</summary>
	public void Rebuild()
	{
		ClearGenerated();
		if (_treeScene == null || TreeCount == 0)
			return;
		if (_treeScene.Instantiate() is not Node3D source)
		{
			GD.PushWarning("TreeMultiMesh3D: TreeScene no es una escena 3D.");
			return;
		}

		var all = new List<Transform3D>(TreeCount);
		foreach (var p in _positions)
			all.Add(new Transform3D(Basis.Identity, p));
		all.AddRange(_transforms);

		bool[] castsShadow;
		if (_edgeShadowsOnly && CastShadows != GeometryInstance3D.ShadowCastingSetting.Off)
		{
			var origins = new Vector3[all.Count];
			for (int i = 0; i < all.Count; i++)
				origins[i] = all[i].Origin;
			castsShadow = TreeEdgeClassifier.Classify(origins, _edgeNeighborRadius, _edgeGapDegrees, _edgeRows);
		}
		else
		{
			castsShadow = new bool[all.Count];
			System.Array.Fill(castsShadow, CastShadows != GeometryInstance3D.ShadowCastingSetting.Off);
		}
		int shadowCount = 0;
		foreach (bool c in castsShadow)
			if (c) shadowCount++;
		ShadowStats = $"{shadowCount} / {all.Count} con sombra";

		Mesh proxyMesh = LoadProxyMesh(out Transform3D proxyOffset);
		bool useProxy = proxyMesh != null;
		bool anyShadow = CastShadows != GeometryInstance3D.ShadowCastingSetting.Off;

		// Bloque XZ (+ sombra sí/no cuando no hay proxy) → transforms. Orden estable para nombres reproducibles.
		float size = Mathf.Max(_chunkSize, 0.001f);
		var chunks = new SortedDictionary<(int, int, int), List<Transform3D>>();
		var proxyChunks = new SortedDictionary<(int, int), List<Transform3D>>();
		for (int i = 0; i < all.Count; i++)
		{
			var o = all[i].Origin;
			int cx = Mathf.FloorToInt(o.X / size), cz = Mathf.FloorToInt(o.Z / size);
			var key = (cx, cz, !useProxy && castsShadow[i] ? 1 : 0);
			if (!chunks.TryGetValue(key, out var list))
				chunks[key] = list = [];
			list.Add(all[i]);
			if (useProxy && anyShadow && castsShadow[i])
			{
				if (!proxyChunks.TryGetValue((cx, cz), out var plist))
					proxyChunks[(cx, cz)] = plist = [];
				plist.Add(all[i]);
			}
		}

		Shader windShader = _useWind ? GD.Load<Shader>(WindShaderPath) : null;
		foreach (string layerName in MeshLayers)
		{
			if (source.FindChild(layerName, true, false) is not MeshInstance3D meshInstance || meshInstance.Mesh == null)
			{
				GD.PushWarning($"TreeMultiMesh3D: el GLB no tiene la malla '{layerName}'.");
				continue;
			}
			Transform3D offset = TransformToRoot(meshInstance, source);
			ShaderMaterial windMaterial = MakeWindMaterial(meshInstance.Mesh, windShader);
			bool visible = System.Array.IndexOf(InitiallyVisible, layerName) >= 0;
			int index = 0;
			foreach (var (key, list) in chunks)
			{
				var shadow = key.Item3 == 1 ? CastShadows : GeometryInstance3D.ShadowCastingSetting.Off;
				// El sufijo numérico permite que GlbLayerController reconozca la capa.
				AddMultiMesh($"{layerName}_{index}", meshInstance.Mesh, list, offset, shadow, windMaterial, visible);
				index++;
			}
		}

		if (useProxy)
		{
			ShaderMaterial proxyMaterial = MakeWindMaterial(proxyMesh, windShader);
			proxyMaterial?.SetShaderParameter(PUseAlbedoTex, false);
			int index = 0;
			foreach (var (_, list) in proxyChunks)
			{
				AddMultiMesh($"ShadowProxy_{index}", proxyMesh, list, proxyOffset,
					GeometryInstance3D.ShadowCastingSetting.ShadowsOnly, proxyMaterial, true);
				index++;
			}
		}
		source.Free();
	}

	private void AddMultiMesh(string name, Mesh mesh, List<Transform3D> transforms, Transform3D offset,
		GeometryInstance3D.ShadowCastingSetting shadow, Material material, bool visible)
	{
		var multimesh = new MultiMesh
		{
			TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
			Mesh = mesh,
			InstanceCount = transforms.Count,
		};
		for (int i = 0; i < transforms.Count; i++)
			multimesh.SetInstanceTransform(i, transforms[i] * offset);
		var node = new MultiMeshInstance3D
		{
			Name = name,
			Multimesh = multimesh,
			CastShadow = shadow,
			Visible = visible,
		};
		if (material != null)
			node.MaterialOverride = material;
		node.SetMeta(GeneratedMeta, true);
		AddChild(node);
	}

	private Mesh LoadProxyMesh(out Transform3D offset)
	{
		offset = Transform3D.Identity;
		if (_shadowProxyScene == null)
			return null;
		if (_shadowProxyScene.Instantiate() is not Node3D root)
			return null;
		Mesh mesh = null;
		if (root.FindChild(_shadowProxyMeshName, true, false) is MeshInstance3D mi && mi.Mesh != null)
		{
			mesh = mi.Mesh;
			offset = TransformToRoot(mi, root);
		}
		else
		{
			GD.PushWarning($"TreeMultiMesh3D: el proxy no tiene la malla '{_shadowProxyMeshName}'. Se usa la sombra del árbol.");
		}
		root.Free();
		return mesh;
	}

	private static Transform3D TransformToRoot(Node3D node, Node3D root)
	{
		var result = Transform3D.Identity;
		Node current = node;
		while (current != null && current != root)
		{
			if (current is Node3D n3)
				result = n3.Transform * result;
			current = current.GetParent();
		}
		return result;
	}

	private ShaderMaterial MakeWindMaterial(Mesh mesh, Shader shader)
	{
		if (shader == null || mesh.GetSurfaceCount() == 0)
			return null;
		var material = new ShaderMaterial { Shader = shader };
		if (mesh.SurfaceGetMaterial(0) is BaseMaterial3D original)
		{
			material.SetShaderParameter(PAlbedoTex, original.AlbedoTexture);
			material.SetShaderParameter(PUseAlbedoTex, original.AlbedoTexture != null);
			material.SetShaderParameter(PAlbedoColor, original.AlbedoColor);
			material.SetShaderParameter(PRoughness, original.Roughness);
			material.SetShaderParameter(PMetallic, original.Metallic);
		}
		_windMaterials.Add(material);
		ApplyWindParams(material);
		return material;
	}

	private void UpdateWindParams()
	{
		foreach (var material in _windMaterials)
			ApplyWindParams(material);
	}

	private void ApplyWindParams(ShaderMaterial material)
	{
		material.SetShaderParameter(PWindStrength, _windStrength);
		material.SetShaderParameter(PWindSpeed, _windSpeed);
		material.SetShaderParameter(PWindMinHeight, _windMinHeight);
		material.SetShaderParameter(PWindDirection, _windDirection.Normalized());
	}

	private void ClearGenerated()
	{
		_windMaterials.Clear();
		foreach (Node child in GetChildren())
		{
			if (child.HasMeta(GeneratedMeta))
			{
				RemoveChild(child);
				child.QueueFree();
			}
		}
	}
}
