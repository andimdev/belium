using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Belium.Weather.Zones;

/// <summary>Todas las zonas de un mapa y cuáles son vecinas (sus cajas se tocan o quedan a menos de 1 m).</summary>
public sealed class WeatherZoneMap
{
	private const float NeighborMargin = 1f;

	private readonly Dictionary<string, WeatherZone> _byId = new();

	public IReadOnlyList<WeatherZone> Zones { get; }
	public bool HasHeavySnow { get; }

	public WeatherZoneMap(IEnumerable<WeatherZone> zones)
	{
		// Orden estable: el pronóstico elige zonas por índice.
		Zones = zones.Where(z => z.Boxes.Count > 0).OrderBy(z => z.Id, System.StringComparer.Ordinal).ToList();
		foreach (WeatherZone zone in Zones)
			_byId[zone.Id] = zone;
		foreach (WeatherZone a in Zones)
			foreach (WeatherZone b in Zones)
				if (a != b && (a.Touches(b, NeighborMargin) || a.ExtraNeighbors.Contains(b.Id) || b.ExtraNeighbors.Contains(a.Id)))
					a.Neighbors.Add(b);
		HasHeavySnow = Zones.Any(z => z.SnowLevel == SnowLevel.Heavy);
	}

	public WeatherZone Find(string id) => id != null && _byId.TryGetValue(id, out WeatherZone zone) ? zone : null;

	/// <summary>
	/// Zonas de un frente que nace en <paramref name="origin"/>: se extiende por las vecinas, de la más cercana al
	/// epicentro a la más lejana, hasta <paramref name="count"/> zonas o hasta que no queden conectadas.
	/// </summary>
	public List<string> Spread(WeatherZone origin, Vector2 epicenter, int count)
	{
		var result = new List<string> { origin.Id };
		var border = new List<WeatherZone>(origin.Neighbors);
		while (result.Count < count && border.Count > 0)
		{
			WeatherZone next = border.OrderBy(z => z.Distance(epicenter)).ThenBy(z => z.Id, System.StringComparer.Ordinal).First();
			border.Remove(next);
			result.Add(next.Id);
			foreach (WeatherZone neighbor in next.Neighbors)
				if (!result.Contains(neighbor.Id) && !border.Contains(neighbor))
					border.Add(neighbor);
		}
		return result;
	}
}
