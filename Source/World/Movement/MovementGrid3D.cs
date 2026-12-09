using Godot;

namespace Belium.World.Movement;

/// <summary>
/// Cuadrícula lógica compartida por los personajes del mapa 2.5D.
/// La guía visual es opcional: la cuadrícula funciona aunque no se dibuje.
/// (Traducido de Scripts/Overworld/movement_grid_3d.gd, 09-12-2026.)
/// </summary>
[GlobalClass]
public partial class MovementGrid3D : MeshInstance3D
{
	public const string Group = "movement_grid_3d";

	[Export(PropertyHint.Range, "0.1,10,0.1,or_greater")] public float CellSize { get; set; } = 1.0f;
	[Export] public Vector3 GridOrigin { get; set; } = Vector3.Zero;
	[Export] public Vector2 WorldMin { get; set; } = new(-84.0f, -57.0f);
	[Export] public Vector2 WorldMax { get; set; } = new(53.0f, 64.0f);
	[Export] public bool ShowDebugGrid { get; set; }
	[Export] public Color DebugColor { get; set; } = new(1.0f, 1.0f, 1.0f, 0.18f);

	public override void _Ready()
	{
		AddToGroup(Group);
		RebuildDebugGrid();
	}

	public Vector3 SnapWorldPosition(Vector3 worldPosition)
	{
		Vector3 snapped = worldPosition;
		snapped.X = (float)(Mathf.Snapped((double)worldPosition.X - GridOrigin.X, CellSize) + GridOrigin.X);
		snapped.Z = (float)(Mathf.Snapped((double)worldPosition.Z - GridOrigin.Z, CellSize) + GridOrigin.Z);
		return snapped;
	}

	public bool ContainsWorldPosition(Vector3 worldPosition)
	{
		return worldPosition.X >= WorldMin.X
			&& worldPosition.X <= WorldMax.X
			&& worldPosition.Z >= WorldMin.Y
			&& worldPosition.Z <= WorldMax.Y;
	}

	private void RebuildDebugGrid()
	{
		if (!ShowDebugGrid)
		{
			Mesh = null;
			return;
		}

		var gridMesh = new ImmediateMesh();
		var gridMaterial = new StandardMaterial3D
		{
			AlbedoColor = DebugColor,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			VertexColorUseAsAlbedo = true,
		};

		gridMesh.SurfaceBegin(Mesh.PrimitiveType.Lines, gridMaterial);
		double x = WorldMin.X;
		while (x <= WorldMax.X + 0.001)
		{
			gridMesh.SurfaceSetColor(DebugColor);
			gridMesh.SurfaceAddVertex(new Vector3((float)x, 0.025f, WorldMin.Y));
			gridMesh.SurfaceSetColor(DebugColor);
			gridMesh.SurfaceAddVertex(new Vector3((float)x, 0.025f, WorldMax.Y));
			x += CellSize;
		}

		double z = WorldMin.Y;
		while (z <= WorldMax.Y + 0.001)
		{
			gridMesh.SurfaceSetColor(DebugColor);
			gridMesh.SurfaceAddVertex(new Vector3(WorldMin.X, 0.025f, (float)z));
			gridMesh.SurfaceSetColor(DebugColor);
			gridMesh.SurfaceAddVertex(new Vector3(WorldMax.X, 0.025f, (float)z));
			z += CellSize;
		}
		gridMesh.SurfaceEnd();
		Mesh = gridMesh;
	}
}
