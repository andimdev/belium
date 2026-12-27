using System;
using System.Collections.Generic;
using System.Linq;
using Belium.Save.Model;
using Belium.Weather.Calendar;
using Belium.Weather.Forecast;
using Belium.Weather.Zones;
using Godot;

namespace Belium.Weather.State;

/// <summary>Clima de un momento y un lugar, listo para mostrar.</summary>
public struct WeatherNow
{
	public WeatherZone Zone;
	public ZoneWeather Weather;
	public WeatherSample Sample;
	public float Temperature;
	/// <summary>Sol intenso: 40 °C o más con la zona despejada; se va con 38 °C.</summary>
	public bool HarshSun;
	/// <summary>Zonas del mapa en las que está nevando.</summary>
	public IReadOnlySet<string> SnowingZones;
}

/// <summary>
/// El clima de un mapa sin dibujar nada: une pronóstico, frentes, temperatura y eventos de historia. Trabaja sobre el
/// <see cref="WeatherState"/> de la partida.
/// </summary>
public sealed class WeatherSimulation
{
	private const string StorySource = "story";
	private const int StoryFadeMinutes = 60;

	private readonly WeatherPlan _plan;
	private readonly WeatherResolver _resolver;
	private readonly TemperatureModel _temperature;
	private List<WeatherFront> _forced;
	private bool _harshSun;

	public WeatherSimulation(WeatherState state, WeatherZoneMap map, int today)
	{
		Map = map;
		_plan = new WeatherPlan(state, map);
		_plan.EnsureUpTo(today);
		_resolver = new WeatherResolver(map);
		_temperature = new TemperatureModel(state.Seed);
	}

	public WeatherZoneMap Map { get; }
	public WeatherState State => _plan.State;
	/// <summary>Hay un clima puesto a mano (pruebas) en lugar del pronóstico.</summary>
	public bool IsForced => _forced != null;
	private IReadOnlyList<WeatherFront> Fronts => _forced ?? State.Fronts;

	public void PlanUpTo(int today) => _plan.EnsureUpTo(today);

	/// <summary>Rehace el pronóstico tras un cambio de fecha a mano.</summary>
	public void Replan(int today) => _plan.Reset(today);

	public WeatherNow Read(WeatherZone zone, Vector2 point, double minute)
	{
		var now = new WeatherNow
		{
			Zone = zone,
			Weather = _resolver.ResolveZone(Fronts, zone, minute),
			Sample = _resolver.ResolvePoint(Fronts, zone, point, minute),
			SnowingZones = Map.Zones.Where(z => _resolver.IsSnowing(Fronts, z, minute)).Select(z => z.Id).ToHashSet(),
		};
		now.Temperature = _temperature.At(minute, now.Weather.Id, now.Sample.Intensity, zone.TemperatureOffset);
		_harshSun = now.Weather.Id == WeatherIds.Clear
			&& now.Temperature > TemperatureModel.HarshSunOff
			&& (_harshSun || now.Temperature >= TemperatureModel.HarshSunOn);
		now.HarshSun = _harshSun;
		return now;
	}

	public List<NewsEntry> News(int today, IReadOnlyCollection<string> visited) =>
		new WeatherNews(State.Seed, Map).Build(State.Fronts, today, visited);

	// ---------------------------------------------------------------- eventos de historia

	/// <summary>Pone un clima de historia. Sin zonas cubre todo el mapa; sin horas dura hasta <see cref="EndStory"/>.</summary>
	public string StartStory(string weather, IReadOnlyCollection<string> zones, double hours, int level, double minute)
	{
		if (!WeatherCatalog.Exists(weather))
			return "";
		List<string> covered = Map.Zones.Select(z => z.Id).Where(id => zones.Count == 0 || zones.Contains(id)).ToList();
		if (covered.Count == 0)
			return "";
		WeatherFront front = NewFront(weather, level, covered, Map.Find(covered[0]), Map.Find(covered[0]).Center, minute);
		front.Id = $"story_{(long)minute}_{State.Fronts.Count}";
		front.Source = StorySource;
		front.StartsAt = (long)minute;
		front.FadeMinutes = StoryFadeMinutes;
		if (hours > 0.0)
			front.EndsAt = front.StartsAt + (long)(hours * 60.0);
		State.Fronts.Add(front);
		return front.Id;
	}

	public bool EndStory(string id, double minute)
	{
		WeatherFront front = State.Fronts.Find(f => f.Id == id && f.Source == StorySource);
		if (front == null)
			return false;
		long end = (long)minute + front.FadeMinutes;
		if (front.EndsAt == null || front.EndsAt > end)
			front.EndsAt = end;
		return true;
	}

	// ---------------------------------------------------------------- pruebas

	/// <summary>
	/// Sustituye el pronóstico por estos climas, con el epicentro en <paramref name="point"/> y las zonas mínimas de cada
	/// uno. Solo en memoria: no toca la partida.
	/// </summary>
	/// <param name="ignoreSnowLimits">Ver una ventisca entera aunque la zona solo admita nevadas suaves.</param>
	public void Force(IEnumerable<(string Weather, int Level)> weathers, WeatherZone zone, Vector2 point, double minute, bool ignoreSnowLimits)
	{
		_resolver.IgnoreSnowLimits = ignoreSnowLimits;
		_forced = new List<WeatherFront>();
		foreach (var (weather, level) in weathers)
		{
			if (weather == WeatherIds.Clear)
				continue;
			List<string> zones = Map.Spread(zone, point, WeatherCatalog.Get(weather).MinZones);
			_forced.Add(NewFront(weather, level, zones, zone, point, minute));
		}
	}

	public void ClearForced()
	{
		_forced = null;
		_resolver.IgnoreSnowLimits = false;
	}

	private static WeatherFront NewFront(string weather, int level, List<string> zones, WeatherZone origin, Vector2 epicenter, double minute)
	{
		bool electric = weather == WeatherIds.Thunderstorm;
		return new WeatherFront
		{
			// Ya crecido: quien lo mira suaviza el cambio.
			StartsAt = Math.Max((long)minute - GameCalendar.MinutesPerDay, 0),
			Weather = electric ? WeatherIds.Storm : weather,
			Level = level,
			Zones = zones,
			EpicenterZone = origin.Id,
			Epicenter = new double[] { Math.Round(epicenter.X, 2), Math.Round(epicenter.Y, 2) },
			ElectricFrom = electric ? 0 : null,
		};
	}
}
