using System.Collections.Generic;
using Belium.World.Environment;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

namespace Belium.Integration.Terrain3D;

/// <summary>
/// Acceso de solo lectura a un nodo Terrain3D (GDExtension) por llamadas dinámicas.
/// No usa los envoltorios de addons/terrain_3d/csharp porque estos le adjuntan un script al nodo.
/// </summary>
public sealed class Terrain3DGateway : ITerrainHeightProvider
{
	private static readonly StringName PropData = "data";
	private static readonly StringName MethodGetHeight = "get_height";
	private static readonly StringName MethodGetSurfaceHeight = "get_surface_height";
	private static readonly StringName MethodGetControlNavigation = "get_control_navigation";
	private static readonly StringName MethodGetRegionsActive = "get_regions_active";
	private static readonly StringName PropVertexSpacing = "vertex_spacing";
	private static readonly StringName PropLocation = "location";
	private static readonly StringName PropRegionSize = "region_size";
	private static readonly StringName PropInstances = "instances";

	private readonly Node _owner;
	private readonly NodePath _terrainPath;
	private Node _terrain;

	public Terrain3DGateway(Node owner, NodePath terrainPath)
	{
		_owner = owner;
		_terrainPath = terrainPath;
	}

	private GodotObject Data
	{
		get
		{
			if (!GodotObject.IsInstanceValid(_terrain))
				_terrain = _owner.GetNodeOrNull(_terrainPath);
			return _terrain?.Get(PropData).AsGodotObject();
		}
	}

	public bool HasData => Data != null;

	public bool TryGetHeight(Vector3 worldPosition, out float height)
	{
		height = 0f;
		var data = Data;
		if (data == null)
			return false;
		height = (float)data.Call(MethodGetHeight, new Vector3(worldPosition.X, 0f, worldPosition.Z)).AsDouble();
		return !float.IsNaN(height) && Mathf.Abs(height) < 1e6f;
	}

	/// <summary>
	/// Altura de la superficie con <c>Terrain3DData.get_surface_height</c> (la que usa el jugador para apoyarse).
	/// Devuelve NaN en un hueco o si no hay datos: comprobar con <see cref="float.IsFinite"/>.
	/// </summary>
	public float GetSurfaceHeight(Vector3 worldPosition)
	{
		var data = Data;
		if (data == null)
			return float.NaN;
		return (float)data.Call(MethodGetSurfaceHeight, worldPosition).AsDouble();
	}

	/// <summary>
	/// True si el vértice del terreno tiene la marca de navegación (herramienta «Paint Navigable Area»). En este juego marca
	/// los desniveles con cara de tierra (Docs/terrain_paths.md).
	/// </summary>
	public bool HasNavigationMark(Vector3 worldPosition) =>
		Data is { } data && data.Call(MethodGetControlNavigation, worldPosition).AsBool();

	/// <summary>Posiciones XZ en el mundo de todas las instancias de los mesh assets indicados.</summary>
	public IEnumerable<Vector2> EnumerateInstancePositions(IReadOnlyCollection<int> meshIds)
	{
		var data = Data;
		if (data == null)
			yield break;
		var regions = data.Call(MethodGetRegionsActive).AsGodotArray();
		foreach (var regionVariant in regions)
		{
			var region = regionVariant.AsGodotObject();
			if (region == null)
				continue;
			float spacing = (float)region.Get(PropVertexSpacing).AsDouble();
			Vector2 origin = (Vector2)region.Get(PropLocation).AsVector2I() * region.Get(PropRegionSize).AsInt32() * spacing;
			var instances = region.Get(PropInstances).AsGodotDictionary();
			foreach (int meshId in meshIds)
			{
				if (!instances.TryGetValue(meshId, out var cellsVariant))
					continue;
				GDictionary cells = cellsVariant.AsGodotDictionary();
				foreach (var cell in cells.Values)
				{
					GArray cellData = cell.AsGodotArray();
					if (cellData.Count == 0)
						continue;
					foreach (var xf in cellData[0].AsGodotArray())
					{
						Vector3 o = xf.AsTransform3D().Origin;
						yield return origin + new Vector2(o.X, o.Z);
					}
				}
			}
		}
	}
}
