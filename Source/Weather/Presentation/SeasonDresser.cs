using System.Collections.Generic;
using System.Linq;
using Belium.Weather.Calendar;
using Belium.Weather.State;
using Belium.Weather.Zones;
using Belium.World.Vegetation;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

namespace Belium.Weather.Presentation;

/// <summary>Una copa de la que pueden caer hojas.</summary>
public readonly record struct TreeSpot(Vector3 Base, float Scale);

/// <summary>
/// Viste los modelos del mapa según la estación: variante de hojas de los árboles, horario de las luces y capa de nieve, gradual
/// y con el nivel de cada zona. Usa los GlbLayerController de cada zona y atiende también a las que se cargan después.
/// </summary>
public sealed class SeasonDresser
{
	private const float CoverStep = 0.01f;
	private static readonly string[] TreeScenes = { "tree_1.glb", "tree_1_no_shadow.tscn" };
	private static readonly StringName LayersGroup = "glb_layers";
	private static readonly StringName MethodApplyState = "apply_state";
	private static readonly StringName MethodSetLightHours = "set_window_lights_hours";
	private static readonly StringName MethodGetLayerNodes = "get_layer_nodes";

	private sealed class DressedZone
	{
		public Node3D Root;
		/// <summary>null = no es una CameraZone (los alrededores): cada árbol usa el nivel de la zona más cercana.</summary>
		public WeatherZone Zone;
		public readonly List<Node> Controllers = new();
		public Dictionary<SnowLevel, SnowMaterials> Snow;
		public TreeSpot[] Trees;
		public Season? Season;
		public float Fraction = -1f;
	}

	private readonly WeatherMapBinding _map;
	private readonly Dictionary<string, DressedZone> _zones = new();
	private readonly List<TreeSpot> _trees = new();

	public SeasonDresser(WeatherMapBinding map) => _map = map;

	/// <summary>Árboles de las zonas cargadas.</summary>
	public IReadOnlyList<TreeSpot> Trees => _trees;

	public void Attach()
	{
		Node world = _map.Root.GetNodeOrNull("World") ?? _map.Root;
		foreach (Node child in world.GetChildren())
			if (child is Node3D root)
				Add(root.Name, root);
		if (_map.Streamer == null)
			return;
		_map.Streamer.ZoneLoaded += OnZoneLoaded;
		_map.Streamer.ZoneUnloaded += OnZoneUnloaded;
	}

	public void Detach()
	{
		if (!GodotObject.IsInstanceValid(_map.Streamer))
			return;
		_map.Streamer.ZoneLoaded -= OnZoneLoaded;
		_map.Streamer.ZoneUnloaded -= OnZoneUnloaded;
	}

	public void Update(double minute, int startDay)
	{
		Season season = GameCalendar.FromMinutes(minute).Season;
		float fraction = SnowCover.Fraction(minute, startDay);
		foreach (DressedZone zone in _zones.Values)
			Dress(zone, season, fraction);
	}

	private void OnZoneLoaded(StringName name, Node3D root) => Add(name, root);

	private void OnZoneUnloaded(StringName name)
	{
		if (_zones.Remove(name))
			CollectTrees();
	}

	private void Add(string name, Node3D root)
	{
		var zone = new DressedZone { Root = root, Zone = _map.ZoneOfNode(name) };
		foreach (Node node in root.GetTree().GetNodesInGroup(LayersGroup))
			if (root.IsAncestorOf(node))
				zone.Controllers.Add(node);
		zone.Trees = FindTrees(root);
		if (zone.Controllers.Count == 0 && zone.Trees.Length == 0)
			return;
		_zones[name] = zone;
		CollectTrees();
	}

	/// <param name="fraction">Parte de la nieve de su nivel que tiene ahora cada zona, de 0 a 1.</param>
	private void Dress(DressedZone zone, Season season, float fraction)
	{
		bool seasonChanged = zone.Season != season;
		bool coverChanged = Mathf.Abs(fraction - zone.Fraction) > CoverStep || (fraction == 0f && zone.Fraction != 0f);
		if (!seasonChanged && !coverChanged)
			return;
		bool layerChanged = zone.Fraction < 0f || (fraction > 0f) != (zone.Fraction > 0f);
		if (seasonChanged || layerChanged)
		{
			var state = new GDictionary { ["season"] = VariantOf(season), ["snow"] = fraction > 0f };
			foreach (Node controller in zone.Controllers)
				if (GodotObject.IsInstanceValid(controller))
					controller.Call(MethodApplyState, state);
		}
		if (seasonChanged)
		{
			NightHours hours = NightHours.Of(season);
			foreach (Node controller in zone.Controllers)
				if (GodotObject.IsInstanceValid(controller))
					controller.Call(MethodSetLightHours, hours.LightsOn, hours.LightsOff);
		}
		if (fraction > 0f)
		{
			zone.Snow ??= SnowNodes(zone).GroupBy(node => LevelOf(zone, node))
				.ToDictionary(level => level.Key, level => new SnowMaterials(level));
			foreach ((SnowLevel level, SnowMaterials snow) in zone.Snow)
				snow.SetAmount(fraction, SnowLevels.GroundCover(level));
		}
		zone.Season = season;
		zone.Fraction = fraction;
	}

	private SnowLevel LevelOf(DressedZone zone, Node3D node)
	{
		if (zone.Zone != null)
			return zone.Zone.SnowLevel;
		var point = new Vector2(node.GlobalPosition.X, node.GlobalPosition.Z);
		return _map.Zones.Zones.MinBy(z => z.Distance(point))?.SnowLevel ?? SnowLevel.Light;
	}

	/// <summary>Variante del grupo «season» de GlbLayerController; el invierno usa la de verano con la capa de nieve.</summary>
	private static string VariantOf(Season season) => season switch
	{
		Season.Autumn => "autumn",
		Season.Spring => "spring",
		_ => "default",
	};

	private static IEnumerable<GeometryInstance3D> SnowNodes(DressedZone zone)
	{
		foreach (Node controller in zone.Controllers)
		{
			if (!GodotObject.IsInstanceValid(controller))
				continue;
			GArray nodes = controller.Call(MethodGetLayerNodes, "snow").AsGodotArray();
			foreach (Variant node in nodes)
				if (node.AsGodotObject() is GeometryInstance3D geometry)
					yield return geometry;
		}
	}

	private static TreeSpot[] FindTrees(Node3D root)
	{
		var result = new List<TreeSpot>();
		Visit(root);
		return result.ToArray();

		void Visit(Node node)
		{
			if (node is TreeMultiMesh3D multi)
			{
				foreach (Vector3 position in multi.Positions)
					result.Add(new TreeSpot(multi.GlobalTransform * position, 1f));
				foreach (Transform3D transform in multi.Transforms)
					AddSpot(multi.GlobalTransform * transform);
				return;
			}
			if (node is Node3D tree && TreeScenes.Any(node.SceneFilePath.EndsWith))
			{
				AddSpot(tree.GlobalTransform);
				return;
			}
			foreach (Node child in node.GetChildren())
				Visit(child);
		}

		void AddSpot(Transform3D transform) => result.Add(new TreeSpot(transform.Origin, transform.Basis.Scale.Y));
	}

	private void CollectTrees()
	{
		_trees.Clear();
		foreach (DressedZone zone in _zones.Values)
			_trees.AddRange(zone.Trees);
	}
}
