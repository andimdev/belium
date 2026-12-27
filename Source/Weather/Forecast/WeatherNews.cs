using System.Collections.Generic;
using System.Linq;
using Belium.Save.Model;
using Belium.Weather.Calendar;
using Belium.Weather.State;
using Belium.Weather.Zones;

namespace Belium.Weather.Forecast;

/// <summary>Lo que anuncia el boletín para una zona y un día.</summary>
public readonly record struct NewsEntry(string ZoneId, int Day, ZoneWeather Weather, bool IsExact);

/// <summary>
/// Boletín de 5 días (Docs/clima_estaciones.md §6.7): zonas visitadas y sus vecinas, con menos acierto cuanto más lejos.
/// Los fallos se tiran por zona y día y quedan fijos durante el día en que se mira.
/// </summary>
public sealed class WeatherNews
{
	private static readonly double[] Accuracy = { 1.0, 1.0, 0.8, 0.7, 0.5 };
	private const int StepMinutes = 60;

	private readonly long _seed;
	private readonly WeatherZoneMap _map;
	private readonly WeatherResolver _resolver;

	public WeatherNews(long seed, WeatherZoneMap map)
	{
		_seed = seed;
		_map = map;
		_resolver = new WeatherResolver(map);
	}

	public List<NewsEntry> Build(IReadOnlyList<WeatherFront> fronts, int today, IReadOnlyCollection<string> visited)
	{
		var result = new List<NewsEntry>();
		foreach (WeatherZone zone in _map.Zones)
		{
			if (!visited.Contains(zone.Id) && !zone.Neighbors.Any(n => visited.Contains(n.Id)))
				continue;
			for (int i = 0; i < Accuracy.Length; i++)
			{
				int day = today + i;
				ZoneWeather real = MainWeather(fronts, zone, day);
				var random = new WeatherRandom(_seed, today, day, WeatherRandom.Key(zone.Id));
				bool exact = random.Chance(Accuracy[i]);
				result.Add(new NewsEntry(zone.Id, day, exact ? real : Another(random, day, real), exact));
			}
		}
		return result;
	}

	/// <summary>El clima más severo de los que duran al menos 2 horas ese día.</summary>
	private ZoneWeather MainWeather(IReadOnlyList<WeatherFront> fronts, WeatherZone zone, int day)
	{
		var hours = new Dictionary<ZoneWeather, int>();
		for (int minute = 0; minute < GameCalendar.MinutesPerDay; minute += StepMinutes)
		{
			ZoneWeather weather = _resolver.ResolveZone(fronts, zone, (double)day * GameCalendar.MinutesPerDay + minute);
			hours[weather] = hours.GetValueOrDefault(weather) + 1;
		}
		return hours.Where(h => h.Value >= 2)
			.OrderByDescending(h => WeatherCatalog.Get(h.Key.Id).Severity).ThenByDescending(h => h.Key.Level)
			.Select(h => h.Key).FirstOrDefault(ZoneWeather.Clear);
	}

	private static ZoneWeather Another(WeatherRandom random, int day, ZoneWeather real)
	{
		string[] options = GameCalendar.FromDay(day).Season switch
		{
			Season.Winter => new[] { WeatherIds.Snow, WeatherIds.Cloudy, WeatherIds.Fog },
			Season.Summer => new[] { WeatherIds.Clear, WeatherIds.Showers, WeatherIds.HeavyRain, WeatherIds.Storm },
			Season.Autumn => new[] { WeatherIds.Clear, WeatherIds.Cloudy, WeatherIds.Rain },
			_ => new[] { WeatherIds.Clear, WeatherIds.Cloudy, WeatherIds.Showers },
		};
		options = options.Where(o => o != real.Id).ToArray();
		string id = options[random.Int(0, options.Length - 1)];
		return new ZoneWeather(id, id is WeatherIds.Clear or WeatherIds.Showers or WeatherIds.HeavyRain or WeatherIds.Storm ? 0 : 1, false, false);
	}
}
