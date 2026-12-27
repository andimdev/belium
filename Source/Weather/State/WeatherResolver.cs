using System;
using System.Collections.Generic;
using Belium.Save.Model;
using Belium.Weather.Forecast;
using Belium.Weather.Zones;
using Godot;

namespace Belium.Weather.State;

/// <summary>
/// Dice qué clima hay en una zona y con qué intensidad en un punto (Docs/clima_estaciones.md §6.3):
/// fuerza del epicentro × caída por distancia × borde × límite de la zona × crecida o apagado.
/// </summary>
public sealed class WeatherResolver
{
	private const float EdgeMeters = 12f;
	private const float FarthestIntensity = 0.4f;
	private const float GrowMinutes = 30f;
	/// <summary>Crecida a partir de la cual los copos ya se notan.</summary>
	private const float SnowingFrom = 0.25f;
	private const string StorySource = "story";

	private readonly WeatherZoneMap _map;
	private readonly List<(WeatherFront Front, float Intensity)> _active = new();

	public WeatherResolver(WeatherZoneMap map) => _map = map;

	/// <summary>Las nevadas no se limitan por el nivel de la zona (pruebas).</summary>
	public bool IgnoreSnowLimits { get; set; }

	/// <summary>Clima de la zona, sin contar en qué punto se está: no parpadea al acercarse a un borde.</summary>
	public ZoneWeather ResolveZone(IReadOnlyList<WeatherFront> fronts, WeatherZone zone, double minute)
	{
		Collect(fronts, zone, null, minute);
		if (_active.Count == 0)
			return zone.ResidentWeather.Length > 0 ? new ZoneWeather(zone.ResidentWeather, 0, false, false) : ZoneWeather.Clear;
		bool windy = false, cloudy = false;
		ZoneWeather result = ZoneWeather.Clear;
		foreach (var (front, _) in _active)
		{
			windy |= front.Weather == WeatherIds.Windy;
			cloudy |= front.Weather == WeatherIds.Cloudy;
		}
		WeatherFront main = _active[0].Front;
		if (main.Weather == WeatherIds.Storm && IsElectric(main, minute))
			result = new ZoneWeather(WeatherIds.Thunderstorm, main.Level, windy, cloudy);
		else if (main.Weather != WeatherIds.Clear)
			result = new ZoneWeather(main.Weather, SnowLevelFor(main, zone), windy, cloudy);
		return result;
	}

	/// <summary>Cae una nevada o una ventisca en la zona, sin contar su principio y su final, cuando apenas hay copos.</summary>
	public bool IsSnowing(IReadOnlyList<WeatherFront> fronts, WeatherZone zone, double minute)
	{
		Collect(fronts, zone, null, minute);
		foreach (var (front, _) in _active)
			if (front.Weather is WeatherIds.Snow or WeatherIds.Blizzard && Ramp(front, minute) >= SnowingFrom)
				return true;
		return _active.Count == 0 && zone.ResidentWeather is (WeatherIds.Snow or WeatherIds.Blizzard);
	}

	/// <summary>Todo lo que hay que mostrar en un punto de la zona.</summary>
	public WeatherSample ResolvePoint(IReadOnlyList<WeatherFront> fronts, WeatherZone zone, Vector2 point, double minute)
	{
		var sample = new WeatherSample();
		Collect(fronts, zone, point, minute);
		if (_active.Count == 0)
		{
			if (zone.ResidentWeather.Length > 0)
				Mix(ref sample, WeatherCatalog.Get(zone.ResidentWeather).Look, ResidentEdge(zone, point));
			return sample;
		}
		foreach (var (front, intensity) in _active)
		{
			Mix(ref sample, LookOf(front, zone), intensity);
			if (front.Weather == WeatherIds.Fog && intensity > 0.01f)
				sample.FogLevel = Math.Max(sample.FogLevel, Math.Clamp(front.Level, 1, 3));
			if (front.Weather == WeatherIds.Storm && IsElectric(front, minute))
				sample.Lightning = Mathf.Max(sample.Lightning, intensity);
		}
		return sample;
	}

	/// <summary>Frentes que mandan en la zona, del principal al menos importante, sin los que no se combinan con él.</summary>
	private void Collect(IReadOnlyList<WeatherFront> fronts, WeatherZone zone, Vector2? point, double minute)
	{
		_active.Clear();
		foreach (WeatherFront front in fronts)
		{
			if (minute < front.StartsAt || (front.EndsAt.HasValue && minute >= front.EndsAt) || !front.Zones.Contains(zone.Id))
				continue;
			float intensity = (float)front.Strength * Ramp(front, minute);
			if (point is Vector2 at)
				intensity *= Falloff(front, at) * Edge(front, zone, at);
			_active.Add((front, intensity));
		}
		if (_active.Count == 0)
			return;
		_active.Sort((a, b) => Rank(b.Front).CompareTo(Rank(a.Front)));
		WeatherFront main = _active[0].Front;
		_active.RemoveAll(a => a.Front != main && !WeatherCatalog.CanCombine(main.Weather, a.Front.Weather));
	}

	private static int Rank(WeatherFront front) =>
		WeatherCatalog.Get(front.Weather).Severity * 4 + Math.Clamp(front.Level, 0, 3) + (front.Source == StorySource ? 1000 : 0);

	private static bool IsElectric(WeatherFront storm, double minute) =>
		storm.ElectricFrom.HasValue && minute >= storm.ElectricFrom && (storm.ElectricUntil == null || minute < storm.ElectricUntil);

	/// <summary>Una zona con escarcha nunca pasa de nevada leve.</summary>
	private int SnowLevelFor(WeatherFront front, WeatherZone zone) =>
		front.Weather == WeatherIds.Snow && !IgnoreSnowLimits && zone.SnowLevel == SnowLevel.Frost ? 1 : front.Level;

	private WeatherLook LookOf(WeatherFront front, WeatherZone zone)
	{
		WeatherLook look = WeatherCatalog.Get(front.Weather).Look;
		switch (front.Weather)
		{
			case WeatherIds.Cloudy:
				return front.Level switch
				{
					0 => new WeatherLook(Cloud: 0.4f, Gloom: 0.05f),
					1 => new WeatherLook(Cloud: 0.7f, Gloom: 0.25f),
					_ => look,
				};
			case WeatherIds.Snow:
				float fall = SnowLevelFor(front, zone) >= 2 ? look.Snow : look.Snow * 0.5f;
				return look with { Snow = Mathf.Min(fall, SnowfallLimit(zone)) };
			case WeatherIds.Blizzard:
				float limit = SnowfallLimit(zone);
				return look with { Snow = limit, Wind = Mathf.Lerp(1f, look.Wind, limit) };
			default:
				return look;
		}
	}

	private float SnowfallLimit(WeatherZone zone) => IgnoreSnowLimits ? 1f : SnowLevels.SnowfallLimit(zone.SnowLevel);

	private static void Mix(ref WeatherSample s, WeatherLook look, float intensity)
	{
		s.Cloud = Mathf.Max(s.Cloud, look.Cloud * intensity);
		s.Gloom = Mathf.Max(s.Gloom, look.Gloom * intensity);
		s.Rain = Mathf.Max(s.Rain, look.Rain * intensity);
		s.Snow = Mathf.Max(s.Snow, look.Snow * intensity);
		s.Hail = Mathf.Max(s.Hail, look.Hail * intensity);
		s.Fog = Mathf.Max(s.Fog, look.Fog * intensity);
		s.Sand = Mathf.Max(s.Sand, look.Sand * intensity);
		s.Wind = Mathf.Max(s.Wind, look.Wind * intensity);
		s.Intensity = Mathf.Max(s.Intensity, intensity);
	}

	private static float Ramp(WeatherFront front, double minute)
	{
		float grow = Mathf.Clamp((float)(minute - front.StartsAt) / GrowMinutes, 0f, 1f);
		float fade = front.EndsAt.HasValue ? Mathf.Clamp((float)(front.EndsAt.Value - minute) / Math.Max(front.FadeMinutes, 1), 0f, 1f) : 1f;
		return Mathf.Min(grow, fade);
	}

	/// <summary>100 % en el epicentro, 40 % en el punto más lejano. Las tormentas llueven igual en todas partes.</summary>
	private float Falloff(WeatherFront front, Vector2 point)
	{
		if (front.Weather is WeatherIds.Storm or WeatherIds.Cloudy or WeatherIds.Windy or WeatherIds.Clear)
			return 1f;
		var epicenter = new Vector2((float)front.Epicenter[0], (float)front.Epicenter[1]);
		float farthest = 1f;
		foreach (string id in front.Zones)
			farthest = Mathf.Max(farthest, _map.Find(id)?.FarthestDistance(epicenter) ?? 0f);
		return Mathf.Lerp(1f, FarthestIntensity, Mathf.SmoothStep(0f, 1f, epicenter.DistanceTo(point) / farthest));
	}

	/// <summary>Baja a 0 en los últimos 12 m antes de una zona vecina sin este frente. Hacia el borde del mapa no.</summary>
	private float Edge(WeatherFront front, WeatherZone zone, Vector2 point)
	{
		float nearest = EdgeMeters;
		foreach (WeatherZone neighbor in zone.Neighbors)
			if (!front.Zones.Contains(neighbor.Id))
				nearest = Mathf.Min(nearest, neighbor.Distance(point));
		return Mathf.SmoothStep(0f, 1f, nearest / EdgeMeters);
	}

	private static float ResidentEdge(WeatherZone zone, Vector2 point)
	{
		float nearest = EdgeMeters;
		foreach (WeatherZone neighbor in zone.Neighbors)
			if (neighbor.ResidentWeather != zone.ResidentWeather)
				nearest = Mathf.Min(nearest, neighbor.Distance(point));
		return Mathf.SmoothStep(0f, 1f, nearest / EdgeMeters);
	}
}
