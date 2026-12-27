using System;
using System.Collections.Generic;
using System.Linq;
using Belium.Integration.Sky3D;
using Belium.Integration.Terrain3D;
using Belium.Weather.Zones;
using Belium.World.Environment;
using Belium.World.Fauna.Fireflies;
using Belium.World.Movement;
using Belium.World.Streaming;
using Godot;

namespace Belium.Weather;

/// <summary>
/// Lo que el clima usa de un mapa 3D (raíz MapZones3D): zonas, cielo, jugador, cámara y carga de zonas. Se busca una vez
/// al entrar; un mapa sin cielo o sin zonas funciona sin esa parte.
/// </summary>
public sealed class WeatherMapBinding
{
	private static readonly StringName MethodActiveZone = "get_active_camera_zone_id";
	private static readonly StringName ZonesGroup = "camera_regions";
	private static readonly StringName MetaZoneId = "zone_id";
	private static readonly StringName MetaDisplayName = "display_name";
	private static readonly StringName MetaSnowLevel = "snow_level";
	private static readonly StringName MetaTemperatureOffset = "temperature_offset";
	private static readonly StringName MetaResidentWeather = "resident_weather";
	private static readonly StringName MetaNeighbors = "weather_neighbors";

	private readonly Dictionary<string, WeatherZone> _byAreaName = new();

	public WeatherMapBinding(Node root, OverworldPlayer3D player)
	{
		Root = root;
		Player = player;
		Zones = new WeatherZoneMap(ReadZones(root));
		Streamer = FindFirst<ZoneStreamer3D>(root);
		Fireflies = FindFirst<Fireflies3D>(root);
		Node sky = root.FindChildren("*", nameof(WorldEnvironment), true, false).FirstOrDefault(Sky3DWeatherAdapter.IsSky);
		if (sky is WorldEnvironment environment)
			Sky = new Sky3DWeatherAdapter(environment, root.FindChild("CloudShadows", true, false));
		if (root.FindChildren("*", "Terrain3D", true, false).FirstOrDefault() is { } terrain)
			Ground = new Terrain3DGateway(root, root.GetPathTo(terrain));
	}

	public Node Root { get; }
	public OverworldPlayer3D Player { get; }
	public WeatherZoneMap Zones { get; }
	/// <summary>null si el mapa no usa Sky3D.</summary>
	public Sky3DWeatherAdapter Sky { get; }
	/// <summary>null si el mapa no tiene terreno.</summary>
	public ITerrainHeightProvider Ground { get; }
	/// <summary>null si el mapa no carga zonas por distancia.</summary>
	public ZoneStreamer3D Streamer { get; }

	/// <summary>null si el mapa no tiene luciérnagas.</summary>
	public Fireflies3D Fireflies { get; }

	/// <summary>Zona del clima cuyo Area3D se llama como el nodo de zona (<c>World/Leaftown</c>), o null.</summary>
	public WeatherZone ZoneOfNode(string nodeName) => _byAreaName.GetValueOrDefault(nodeName);

	/// <summary>Zona activa del mapa; entre dos zonas, la más cercana. null si el mapa no tiene ninguna.</summary>
	public WeatherZone ActiveZone(Vector2 point)
	{
		string id = Root.HasMethod(MethodActiveZone) ? Root.Call(MethodActiveZone).AsString() : "";
		return Zones.Find(id) ?? Zones.Zones.MinBy(z => z.Distance(point));
	}

	private List<WeatherZone> ReadZones(Node root)
	{
		var zones = new List<WeatherZone>();
		foreach (Node node in root.GetTree().GetNodesInGroup(ZonesGroup))
		{
			if (node is not Area3D area || !root.IsAncestorOf(area) || !area.HasMeta(MetaZoneId))
				continue;
			var boxes = new List<Rect2>();
			foreach (Node child in area.FindChildren("*", nameof(CollisionShape3D), true, false))
				if (child is CollisionShape3D { Shape: BoxShape3D box } shape)
					boxes.Add(Footprint(shape.GlobalTransform, box.Size));
			if (boxes.Count == 0)
				continue;
			var zone = new WeatherZone(area.GetMeta(MetaZoneId).AsString(), boxes)
			{
				DisplayName = area.GetMeta(MetaDisplayName, "").AsString(),
				SnowLevel = SnowLevels.Parse(area.GetMeta(MetaSnowLevel, "").AsString()),
				TemperatureOffset = area.GetMeta(MetaTemperatureOffset, 0f).AsSingle(),
				ResidentWeather = area.GetMeta(MetaResidentWeather, "").AsString(),
				ExtraNeighbors = area.GetMeta(MetaNeighbors, "").AsString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
			};
			zones.Add(zone);
			_byAreaName[area.Name] = zone;
		}
		return zones;
	}

	/// <summary>Rectángulo en planta de una caja, también si está girada.</summary>
	private static Rect2 Footprint(Transform3D transform, Vector3 size)
	{
		Aabb world = transform * new Aabb(-size / 2f, size);
		return new Rect2(world.Position.X, world.Position.Z, world.Size.X, world.Size.Z);
	}

	private static T FindFirst<T>(Node root) where T : Node
	{
		foreach (Node child in root.GetChildren())
		{
			if (child is T match)
				return match;
			if (FindFirst<T>(child) is { } nested)
				return nested;
		}
		return null;
	}
}
