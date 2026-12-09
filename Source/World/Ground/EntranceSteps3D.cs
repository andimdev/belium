using Godot;

namespace Belium.World.Ground;

/// <summary>
/// Escalones o zócalo de la entrada de un edificio. Cualquier personaje que pise la zona sube con suavidad
/// hasta la altura del suelo interior del modelo y se queda ahí mientras siga dentro.
///
/// Forma (ejes locales del nodo): +X es el sentido en que se sube (hacia la puerta). El origen del nodo
/// marca el borde exterior del primer escalón, a la altura del suelo de fuera. Desde ahí la altura crece en
/// <see cref="RampLength"/> metros hasta <see cref="TopHeight"/> y se mantiene plana otros
/// <see cref="TopLength"/> metros (hasta pasar la puerta). <see cref="Width"/> es el ancho en Z.
///
/// Uso desde los personajes: no hace falta referenciar el nodo. Cada zona entra en el grupo
/// <see cref="Group"/>; el personaje pregunta la altura con <see cref="SurfaceHeightAt"/> (GDScript:
/// <c>zone.call(&amp;"SurfaceHeightAt", pos, suelo)</c>) o con <see cref="ResolveHeight"/> (C#).
/// No usa física ni colisiones: solo devuelve alturas.
/// </summary>
[Tool]
[GlobalClass]
public partial class EntranceSteps3D : Node3D
{
	public const string Group = "elevated_ground_3d";

	private float _width = 1.0f;
	private float _rampLength = 0.3f;
	private float _topLength = 1.5f;
	private float _topHeight = 0.25f;
	private MeshInstance3D _preview;

	/// <summary>Ancho de la zona (eje Z local), centrado en el origen.</summary>
	[Export(PropertyHint.Range, "0.1,10,0.01,or_greater")]
	public float Width { get => _width; set { _width = Mathf.Max(0.1f, value); UpdatePreview(); } }

	/// <summary>Metros (eje X local) en los que se sube del suelo exterior a <see cref="TopHeight"/>.</summary>
	[Export(PropertyHint.Range, "0.01,4,0.01,or_greater")]
	public float RampLength { get => _rampLength; set { _rampLength = Mathf.Max(0.01f, value); UpdatePreview(); } }

	/// <summary>Metros planos a la altura de arriba, después de la rampa (debe pasar la puerta).</summary>
	[Export(PropertyHint.Range, "0,10,0.01,or_greater")]
	public float TopLength { get => _topLength; set { _topLength = Mathf.Max(0f, value); UpdatePreview(); } }

	/// <summary>Altura del suelo interior respecto al origen del nodo (suelo de fuera).</summary>
	[Export(PropertyHint.Range, "0,3,0.005,or_greater")]
	public float TopHeight { get => _topHeight; set { _topHeight = Mathf.Max(0f, value); UpdatePreview(); } }

	/// <summary>Muestra la zona en el editor (caja translúcida). En el juego nunca se dibuja.</summary>
	[Export]
	public bool ShowInEditor { get; set; } = true;

	public override void _EnterTree()
	{
		AddToGroup(Group);
		UpdatePreview();
	}

	public override void _ExitTree()
	{
		RemoveFromGroup(Group);
	}

	/// <summary>
	/// Altura del suelo en <paramref name="worldPosition"/> (solo X y Z cuentan). Fuera de la zona devuelve
	/// <paramref name="groundHeight"/> tal cual; dentro, nunca algo más bajo que él.
	/// </summary>
	public float SurfaceHeightAt(Vector3 worldPosition, float groundHeight)
	{
		Vector3 local = GlobalTransform.AffineInverse() * worldPosition;
		if (local.X < 0f || local.X > _rampLength + _topLength || Mathf.Abs(local.Z) > _width * 0.5f)
			return groundHeight;

		float top = (GlobalTransform * new Vector3(local.X, _topHeight, local.Z)).Y;
		float t = Mathf.Clamp(local.X / _rampLength, 0f, 1f);
		t = t * t * (3f - 2f * t); // smoothstep: entra y sale de la subida sin golpe
		return Mathf.Max(groundHeight, Mathf.Lerp(groundHeight, top, t));
	}

	/// <summary>Altura final en un punto teniendo en cuenta todas las zonas del árbol.</summary>
	public static float ResolveHeight(SceneTree tree, Vector3 worldPosition, float groundHeight)
	{
		float height = groundHeight;
		if (tree == null)
			return height;
		foreach (Node node in tree.GetNodesInGroup(Group))
		{
			if (node is EntranceSteps3D zone)
				height = Mathf.Max(height, zone.SurfaceHeightAt(worldPosition, groundHeight));
		}
		return height;
	}

	private void UpdatePreview()
	{
		if (!Engine.IsEditorHint() || !IsInsideTree())
			return;
		if (!ShowInEditor)
		{
			_preview?.QueueFree();
			_preview = null;
			return;
		}
		if (_preview == null || !IsInstanceValid(_preview))
		{
			_preview = new MeshInstance3D { Name = "_StepsPreview" };
			var material = new StandardMaterial3D
			{
				AlbedoColor = new Color(1f, 0.6f, 0.1f, 0.35f),
				Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
				ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				CullMode = BaseMaterial3D.CullModeEnum.Disabled,
			};
			_preview.MaterialOverride = material;
			// Hijo interno: no se guarda en la escena.
			AddChild(_preview, false, InternalMode.Front);
		}
		_preview.Mesh = BuildPreviewMesh();
	}

	private ArrayMesh BuildPreviewMesh()
	{
		const int segments = 8;
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		float halfWidth = _width * 0.5f;
		float previousX = 0f;
		float previousY = 0f;
		for (int i = 1; i <= segments + 1; i++)
		{
			float x = i <= segments ? _rampLength * i / segments : _rampLength + _topLength;
			float t = Mathf.Clamp(x / _rampLength, 0f, 1f);
			float y = _topHeight * t * t * (3f - 2f * t);
			Vector3 a = new(previousX, previousY + 0.01f, -halfWidth);
			Vector3 b = new(x, y + 0.01f, -halfWidth);
			Vector3 c = new(x, y + 0.01f, halfWidth);
			Vector3 d = new(previousX, previousY + 0.01f, halfWidth);
			st.AddVertex(a); st.AddVertex(b); st.AddVertex(c);
			st.AddVertex(a); st.AddVertex(c); st.AddVertex(d);
			previousX = x;
			previousY = y;
		}
		return st.Commit();
	}
}
