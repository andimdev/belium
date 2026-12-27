using System.Collections.Generic;
using System.Linq;
using Belium.Weather.Calendar;
using Belium.Weather.State;
using Belium.Weather.Zones;
using Belium.World.Vegetation;
using Godot;
using GDictionary = Godot.Collections.Dictionary;

namespace Belium.Weather.Presentation;

/// <summary>Una copa de la que pueden caer hojas.</summary>
public readonly record struct TreeSpot(Vector3 Base, float Scale);

/// <summary>
/// Viste los modelos del mapa según la estación: variante de hojas de los árboles, horario de las luces y capas de nieve. Los
/// árboles (<see cref="TreeSnow"/>) y las casas (<see cref="HouseSnow"/>) la llevan todo el invierno; las casas, además, si nieva en
/// otra estación. Usa los GlbLayerController de cada zona y atiende también a las que se cargan después.
/// </summary>
public sealed class SeasonDresser
{
	private const float CoverStep = 0.01f;
	private const string SnowLayer = "snow";
	private const string SeasonGroup = "season";
	private static readonly string[] TreeScenes = { "tree_1.glb", "tree_1_no_shadow.tscn" };
	private static readonly StringName LayersGroup = "glb_layers";
	private static readonly StringName MethodSetLayer = "set_layer";
	private static readonly StringName MethodApplyState = "apply_state";
	private static readonly StringName MethodSetLightHours = "set_window_lights_hours";
	private static readonly StringName MethodGetLayerNodes = "get_layer_nodes";

	private sealed class DressedZone
	{
		public readonly List<Node> Controllers = new();
		/// <summary>Los de <see cref="Controllers"/> que son árboles con capa de nieve.</summary>
		public readonly List<Node> SnowyTrees = new();
		public TreeSnow TreeSnow;
		/// <summary>Casas con capa de nieve, por zona del clima.</summary>
		public Dictionary<string, HouseSnow> HouseSnow;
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

	/// <param name="snowingZones">Zonas en las que está nevando; null si todavía no se sabe.</param>
	/// <param name="delta">Segundos desde la última vez; infinito para aplicarlo sin transición.</param>
	public void Update(double minute, int startDay, IReadOnlySet<string> snowingZones, float delta)
	{
		Season season = GameCalendar.FromMinutes(minute).Season;
		float fraction = SnowCover.Fraction(minute, startDay);
		foreach (DressedZone zone in _zones.Values)
		{
			Dress(zone, season, fraction);
			if (snowingZones == null)
				continue;
			foreach ((string id, HouseSnow snow) in zone.HouseSnow)
				snow.Update(season == Season.Winter || snowingZones.Contains(id), delta);
		}
	}

	private void OnZoneLoaded(StringName name, Node3D root) => Add(name, root);

	private void OnZoneUnloaded(StringName name)
	{
		if (_zones.Remove(name))
			CollectTrees();
	}

	private void Add(string name, Node3D root)
	{
		var zone = new DressedZone();
		foreach (Node node in root.GetTree().GetNodesInGroup(LayersGroup))
			if (root.IsAncestorOf(node))
				zone.Controllers.Add(node);
		zone.Trees = FindTrees(root);
		if (zone.Controllers.Count == 0 && zone.Trees.Length == 0)
			return;
		FindSnow(zone, _map.ZoneOfNode(name));
		_zones[name] = zone;
		CollectTrees();
	}

	/// <summary>Separa las capas «Snow» de la zona en árboles y casas.</summary>
	/// <param name="home">null = no es una CameraZone (los alrededores): cada casa sigue a la zona más cercana.</param>
	private void FindSnow(DressedZone zone, WeatherZone home)
	{
		var trees = new List<GeometryInstance3D>();
		var houses = new List<GeometryInstance3D>();
		foreach (Node controller in zone.Controllers)
		{
			List<GeometryInstance3D> layers = SnowLayers(controller);
			bool isTree = layers.Any(TreeSnow.Owns);
			(isTree ? trees : houses).AddRange(layers);
			if (isTree)
				zone.SnowyTrees.Add(controller);
		}
		zone.TreeSnow = new TreeSnow(trees);
		zone.HouseSnow = houses.GroupBy(layer => (home ?? NearestZone(layer))?.Id ?? "")
			.ToDictionary(group => group.Key, group => new HouseSnow(group.ToList()));
	}

	/// <param name="fraction">Parte de la nieve del invierno que tienen ahora los árboles, de 0 a 1.</param>
	private void Dress(DressedZone zone, Season season, float fraction)
	{
		bool seasonChanged = zone.Season != season;
		bool coverChanged = Mathf.Abs(fraction - zone.Fraction) > CoverStep || (fraction == 0f && zone.Fraction != 0f);
		if (!seasonChanged && !coverChanged)
			return;
		if (zone.Fraction < 0f || (fraction > 0f) != (zone.Fraction > 0f))
			foreach (Node controller in zone.SnowyTrees)
				if (GodotObject.IsInstanceValid(controller))
					controller.Call(MethodSetLayer, SnowLayer, fraction > 0f);
		if (seasonChanged)
		{
			NightHours hours = NightHours.Of(season);
			var state = new GDictionary { [SeasonGroup] = VariantOf(season) };	// los modelos sin variantes lo ignoran
			foreach (Node controller in zone.Controllers)
			{
				if (!GodotObject.IsInstanceValid(controller))
					continue;
				controller.Call(MethodApplyState, state);
				controller.Call(MethodSetLightHours, hours.LightsOn, hours.LightsOff);
			}
		}
		if (fraction > 0f)
			zone.TreeSnow.SetAmount(fraction);
		zone.Season = season;
		zone.Fraction = fraction;
	}

	private WeatherZone NearestZone(Node3D node)
	{
		var point = new Vector2(node.GlobalPosition.X, node.GlobalPosition.Z);
		return _map.Zones.Zones.MinBy(z => z.Distance(point));
	}

	/// <summary>Variante del grupo «season» de GlbLayerController; el invierno usa la de verano con la capa de nieve.</summary>
	private static string VariantOf(Season season) => season switch
	{
		Season.Autumn => "autumn",
		Season.Spring => "spring",
		_ => "default",
	};

	private static List<GeometryInstance3D> SnowLayers(Node controller)
	{
		var layers = new List<GeometryInstance3D>();
		foreach (Variant node in controller.Call(MethodGetLayerNodes, SnowLayer).AsGodotArray())
			if (node.AsGodotObject() is GeometryInstance3D layer)
				layers.Add(layer);
		return layers;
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
