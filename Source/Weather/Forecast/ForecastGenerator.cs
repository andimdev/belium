using System;
using System.Collections.Generic;
using System.Linq;
using Belium.Save.Model;
using Belium.Weather.Calendar;
using Belium.Weather.Zones;
using Godot;

namespace Belium.Weather.Forecast;

/// <summary>
/// Crea los frentes de un día (Docs/clima_estaciones.md §6.4). El resultado depende solo de la semilla, el día, las zonas
/// y los frentes que ya venían de antes. Los pesos y duraciones de esta clase son los que se ajustan al probar.
/// </summary>
public sealed class ForecastGenerator
{
	private const int Hour = 60;
	private const int MinDuration = 3 * Hour;
	private const int MinStormDuration = 12 * Hour;
	private const int MaxRainDuration = 48 * Hour;
	private const int MaxOtherDuration = 24 * Hour;
	private const double ElectricChancePerRealMinute = 0.10;
	private const double DuskRainChance = 0.10;
	private static readonly int GameMinutesPerRealMinute = (int)GameCalendar.GameMinutesPerRealMinute;

	// Reparto de cada tramo: despejado, con nubes, nublado, chubasco, moderada, torrencial, tormenta.
	private static readonly double[] SummerDay = { 57, 14, 5, 14, 0, 10, 0 };
	private static readonly double[] SummerNight = { 56, 12, 3, 6, 0, 11, 12 };
	private static readonly double[] AutumnDay = { 20, 18, 14, 6, 42, 0, 0 };
	private static readonly double[] AutumnNight = { 58, 20, 5, 0, 17, 0, 0 };
	private static readonly double[] SpringAny = { 45, 33, 0, 22, 0, 0, 0 };

	private readonly long _seed;
	private readonly WeatherZoneMap _map;
	private readonly List<WeatherFront> _fronts;

	/// <param name="fronts">Frentes ya hechos; los nuevos se añaden a esta lista.</param>
	public ForecastGenerator(long seed, WeatherZoneMap map, List<WeatherFront> fronts)
	{
		_seed = seed;
		_map = map;
		_fronts = fronts;
	}

	public void GenerateDay(int day)
	{
		if (_map.Zones.Count == 0)
			return;
		var random = new WeatherRandom(_seed, day);
		GameDate date = GameCalendar.FromDay(day);
		if (date.Season == Season.Winter)
			GenerateWinterDay(date, random);
		else
			GenerateMildDay(date, random);
	}

	// ---------------------------------------------------------------- verano, otoño y primavera

	private void GenerateMildDay(GameDate date, WeatherRandom random)
	{
		GenerateRareWeather(date, random);
		foreach (DaySlot slot in new[] { DaySlot.Morning, DaySlot.Day, DaySlot.Night })
		{
			long slotStart = At(date, GameCalendar.StartOf(slot));
			long start = slotStart + random.Int(0, 90);
			int pick = random.Weighted(SlotWeights(date.Season, slot));
			if (IsTaken(start + Hour))
				continue;
			switch (pick)
			{
				case 1:
					Add(random, WeatherIds.Cloudy, 0, start, random.Int(4 * Hour, 10 * Hour));
					break;
				case 2:
					AddOvercast(random, date, start);
					break;
				case 3:
					AddShowers(random, date, start);
					break;
				case 4:
					AddRain(random, date, WeatherIds.Rain, start, LongTail(random, 3, 8, 0.10));
					break;
				case 5:
					AddRain(random, date, WeatherIds.HeavyRain, start, LongTail(random, 3, 6, 0.05));
					break;
				case 6:
					AddStorm(random, start + random.Int(0, 2 * Hour));
					break;
			}
		}
		GenerateWind(date, random);
	}

	private static double[] SlotWeights(Season season, DaySlot slot) => season switch
	{
		Season.Summer => slot == DaySlot.Night ? SummerNight : SummerDay,
		Season.Autumn => slot == DaySlot.Night ? AutumnNight : AutumnDay,
		_ => SpringAny,
	};

	/// <summary>Nublado de día entero. En verano acaba en tormenta con una probabilidad propia de entre 70 y 90 %.</summary>
	private void AddOvercast(WeatherRandom random, GameDate date, long start)
	{
		int level = random.Chance(0.6) ? 1 : 2;
		int duration = random.Int(5 * Hour, 12 * Hour);
		bool toStorm = date.Season == Season.Summer && random.Chance(random.Range(0.70, 0.90));
		if (!toStorm)
		{
			Add(random, WeatherIds.Cloudy, level, start, duration);
			return;
		}
		long storm = Math.Min(Math.Max(start + MinDuration, At(date, random.Int(15 * Hour, 22 * Hour))), At(date, 23 * Hour));
		Add(random, WeatherIds.Cloudy, level, start, (int)(storm + Hour - start));
		AddStorm(random, storm);
	}

	private void AddShowers(WeatherRandom random, GameDate date, long start)
	{
		WeatherFront first = AddRain(random, date, WeatherIds.Showers, start, random.Int(MinDuration, 4 * Hour + 30));
		// A veces hay otro chubasco suelto a la vez, lejos del primero.
		List<WeatherZone> free = _map.Zones.Where(z => !first.Zones.Contains(z.Id)).ToList();
		if (free.Count == 0 || !random.Chance(0.35))
			return;
		WeatherFront second = AddRain(random, date, WeatherIds.Showers, start + random.Int(0, Hour), random.Int(MinDuration, 4 * Hour),
			free[random.Int(0, free.Count - 1)]);
		second.Zones.RemoveAll(first.Zones.Contains);
	}

	/// <summary>
	/// Lluvia que respeta el atardecer: si le toca, termina antes de las 17:00, y solo un 10 % entra en él y entonces
	/// sigue por lo menos hasta las 22:00. Las de más de 12 horas no siguen esta regla.
	/// </summary>
	private WeatherFront AddRain(WeatherRandom random, GameDate date, string weather, long start, int duration, WeatherZone origin = null)
	{
		long dusk = At(date, GameCalendar.DuskStart);
		bool enters = random.Chance(DuskRainChance);
		if (duration <= 12 * Hour && start < dusk && start + duration > dusk)
		{
			if (enters)
			{
				duration = (int)(At(date, 22 * Hour) + random.Int(0, 2 * Hour) - start);
			}
			else
			{
				long end = dusk - random.Int(1, 25);
				start = Math.Min(start, end - MinDuration);
				duration = (int)(end - start);
			}
		}
		WeatherFront front = Add(random, weather, 0, start, Math.Min(duration, MaxRainDuration), origin);
		// Las nubes llegan antes que la lluvia y se van después.
		WeatherFront clouds = Copy(front, WeatherIds.Cloudy, weather == WeatherIds.Showers ? 0 : 1);
		clouds.StartsAt = Math.Max(front.StartsAt - 90, At(date, 0));
		clouds.EndsAt = front.EndsAt + 90;
		return front;
	}

	/// <summary>Tormenta de 12 a 48 h. Cada minuto real tiene un 10 % de volverse eléctrica; se tira aquí para que el pronóstico lo sepa.</summary>
	private WeatherFront AddStorm(WeatherRandom random, long start, bool electric = false)
	{
		int duration = (int)(MinStormDuration + (MaxRainDuration - MinStormDuration) * Math.Pow(random.Next(), 3.0));
		WeatherFront storm = Add(random, WeatherIds.Storm, 0, start, duration);
		start = storm.StartsAt;
		storm.Strength = 1.0;
		bool toShowers = random.Chance(0.5);
		// En minutos reales: 30 a 120 s hacia chubasco, o 20 a 40 s si se corta.
		storm.FadeMinutes = (int)((toShowers ? random.Range(0.5, 2.0) : random.Range(1.0 / 3.0, 2.0 / 3.0)) * GameMinutesPerRealMinute);
		if (toShowers)
		{
			WeatherFront showers = Copy(storm, WeatherIds.Showers, 0);
			showers.StartsAt = storm.EndsAt.Value - storm.FadeMinutes;
			showers.EndsAt = showers.StartsAt + random.Int(MinDuration, 5 * Hour);
			showers.FadeMinutes = 30;
		}
		WeatherFront clouds = Copy(storm, WeatherIds.Cloudy, 2);
		clouds.StartsAt = start - 60;
		clouds.EndsAt = storm.EndsAt + random.Int(2 * Hour, 4 * Hour);
		clouds.FadeMinutes = 90;

		long last = storm.EndsAt.Value - storm.FadeMinutes - 20;
		for (long minute = start + 30; minute < last; minute += GameMinutesPerRealMinute)
		{
			if (!electric && !random.Chance(ElectricChancePerRealMinute))
				continue;
			storm.ElectricFrom = minute;
			storm.ElectricUntil = last;
			break;
		}
		return storm;
	}

	/// <summary>Climas fuera de estación: una probabilidad de 0,1 a 5 % que cambia cada día y se tira una vez para todo el mapa.</summary>
	private void GenerateRareWeather(GameDate date, WeatherRandom random)
	{
		bool happens = random.Chance(random.Range(0.001, 0.05));
		int minute = random.Int(9 * Hour, 21 * Hour);
		if (!happens)
			return;
		if (date.Season == Season.Autumn)
			Add(random, WeatherIds.Hail, 0, At(date, minute), random.Int(MinDuration, 4 * Hour));
		else if (date.Season == Season.Spring)
			AddStorm(random, At(date, minute), electric: true);
	}

	private void GenerateWind(GameDate date, WeatherRandom random)
	{
		if (date.Season == Season.Summer)
			return;
		double chance = date.Season == Season.Spring ? 0.22 : 0.16;
		foreach (DaySlot slot in new[] { DaySlot.Morning, DaySlot.Day })
		{
			bool blows = random.Chance(chance);
			int start = GameCalendar.StartOf(slot) + random.Int(0, 90);
			int duration = random.Int(MinDuration, 5 * Hour);
			if (!blows || start + duration > GameCalendar.DuskStart || IsWet(At(date, start), At(date, start + duration)))
				continue;
			Add(random, WeatherIds.Windy, 0, At(date, start), duration);
			return;
		}
	}

	// ---------------------------------------------------------------- invierno

	private void GenerateWinterDay(GameDate date, WeatherRandom random)
	{
		if (date.Day == 1)
		{
			WeatherFront first = Add(random, WeatherIds.Snow, 1, At(date, random.Int(6 * Hour, 10 * Hour)), random.Int(6 * Hour, 10 * Hour));
			first.Strength = 0.35;
			first.Zones = _map.Zones.Select(z => z.Id).ToList();
		}
		else if (IsSnowDay(date))
		{
			int falls = random.Chance(0.45) ? 2 : 1;
			long start = At(date, random.Int(0, falls == 2 ? 6 * Hour : 14 * Hour));
			for (int i = 0; i < falls; i++)
			{
				WeatherFront snow = Add(random, WeatherIds.Snow, random.Chance(0.55) ? 1 : 2, start, random.Int(4 * Hour, falls == 2 ? 8 * Hour : 14 * Hour));
				start = snow.EndsAt.Value + random.Int(2 * Hour, 5 * Hour);
			}
			List<WeatherZone> heavy = _map.Zones.Where(z => z.SnowLevel == SnowLevel.Heavy).ToList();
			bool blizzard = random.Chance(0.15);
			if (blizzard && heavy.Count > 0)
				Add(random, WeatherIds.Blizzard, 0, At(date, random.Int(0, 20 * Hour)), random.Int(4 * Hour, 18 * Hour), heavy[random.Int(0, heavy.Count - 1)]);
		}

		foreach (DaySlot slot in new[] { DaySlot.Morning, DaySlot.Day, DaySlot.Night })
		{
			bool night = slot == DaySlot.Night;
			long start = At(date, GameCalendar.StartOf(slot) - 30);
			int length = slot == DaySlot.Morning ? 7 * Hour : 10 * Hour;
			switch (random.Weighted(night ? new double[] { 6, 14, 80 } : new double[] { 10, 30, 60 }))
			{
				case 1:
					Cover(Add(random, WeatherIds.Cloudy, 0, start, length));
					break;
				case 2:
					Cover(Add(random, WeatherIds.Cloudy, night || random.Chance(0.4) ? 2 : 1, start, length));
					break;
			}
			bool fog = random.Chance(night ? 0.50 : 0.04);
			long fogStart = start + random.Int(30, 4 * Hour);
			int fogLength = random.Int(MinDuration, night ? 7 * Hour : 4 * Hour);
			int fogLevel = random.Weighted(40, 35, 25) + 1;
			if (fog)
				Add(random, WeatherIds.Fog, fogLevel, fogStart, fogLength);
		}
	}

	/// <summary>Días con nevada de este invierno: entre el 70 y el 90 %, repartidos al azar. El día 1 siempre nieva.</summary>
	private bool IsSnowDay(GameDate date)
	{
		var random = new WeatherRandom(_seed, date.Year, WeatherRandom.Key("snow_days"));
		int left = (int)Math.Round(random.Range(0.70, 0.90) * GameCalendar.DaysPerSeason) - 1;
		for (int day = 2; day <= GameCalendar.DaysPerSeason; day++)
		{
			bool snows = random.Chance((double)left / (GameCalendar.DaysPerSeason - day + 1));
			if (snows)
				left--;
			if (day == date.Day)
				return snows;
		}
		return false;
	}

	// ---------------------------------------------------------------- piezas comunes

	private static long At(GameDate date, int minute) => (long)date.AbsoluteDay * GameCalendar.MinutesPerDay + minute;

	private static int LongTail(WeatherRandom random, int minHours, int maxHours, double longChance)
	{
		int normal = random.Int(minHours * Hour, maxHours * Hour);
		int extended = random.Int(12 * Hour + 1, MaxRainDuration);
		return random.Chance(longChance) ? extended : normal;
	}

	private WeatherFront Add(WeatherRandom random, string weather, int level, long start, int duration, WeatherZone origin = null)
	{
		WeatherKind kind = WeatherCatalog.Get(weather);
		origin ??= _map.Zones[random.Int(0, _map.Zones.Count - 1)];
		Rect2 box = origin.Boxes[random.Int(0, origin.Boxes.Count - 1)];
		var epicenter = new Vector2((float)random.Range(box.Position.X, box.End.X), (float)random.Range(box.Position.Y, box.End.Y));
		int count = random.Int(kind.MinZones, Math.Min(kind.MaxZones, kind.MinZones + 4));
		int maximum = weather is WeatherIds.Storm || WeatherCatalog.IsRain(weather) ? MaxRainDuration : MaxOtherDuration;
		duration = Math.Clamp(duration, MinDuration, maximum);
		long lastMinute = SeasonLimit(weather, start);
		if (start + duration > lastMinute)
		{
			start = Math.Min(start, lastMinute - (weather == WeatherIds.Storm ? MinStormDuration : MinDuration));
			duration = (int)(lastMinute - start);
		}
		var front = new WeatherFront
		{
			Weather = weather,
			Level = level,
			Strength = Math.Round(random.Range(0.8, 1.0), 2),
			EpicenterZone = origin.Id,
			Epicenter = new[] { Math.Round(epicenter.X, 1), Math.Round((double)epicenter.Y, 1) },
			Zones = _map.Spread(origin, epicenter, count),
			StartsAt = start,
			EndsAt = start + duration,
		};
		Register(front);
		return front;
	}

	/// <summary>Un clima no sigue en una estación en la que no puede darse: termina con la suya.</summary>
	private static long SeasonLimit(string weather, long start)
	{
		int day = (int)(start / GameCalendar.MinutesPerDay);
		Season season = GameCalendar.FromDay(day).Season;
		bool bound = weather switch
		{
			WeatherIds.Snow or WeatherIds.Blizzard or WeatherIds.Fog or WeatherIds.Hail => true,
			WeatherIds.Storm => season == Season.Summer,
			WeatherIds.Showers or WeatherIds.Rain or WeatherIds.HeavyRain => season == Season.Autumn,
			_ => false,
		};
		return bound ? (long)(day - day % GameCalendar.DaysPerSeason + GameCalendar.DaysPerSeason) * GameCalendar.MinutesPerDay : long.MaxValue;
	}

	private WeatherFront Copy(WeatherFront source, string weather, int level)
	{
		var front = new WeatherFront
		{
			Weather = weather,
			Level = level,
			Strength = source.Strength,
			EpicenterZone = source.EpicenterZone,
			Epicenter = source.Epicenter,
			Zones = new List<string>(source.Zones),
			StartsAt = source.StartsAt,
			EndsAt = source.EndsAt,
		};
		Register(front);
		return front;
	}

	private void Register(WeatherFront front)
	{
		front.Id = $"{front.Weather}_{front.StartsAt}_{_fronts.Count}";
		_fronts.Add(front);
	}

	private void Cover(WeatherFront front) => front.Zones = _map.Zones.Select(z => z.Id).ToList();

	/// <summary>Ya hay un clima que cubre todo el mapa en ese momento.</summary>
	private bool IsTaken(long minute) => _fronts.Exists(f =>
		f.StartsAt <= minute && (f.EndsAt ?? long.MaxValue) > minute && f.Weather != WeatherIds.Windy
		&& !(f.Weather == WeatherIds.Cloudy && f.Level == 0) && f.Zones.Count >= _map.Zones.Count);

	private bool IsWet(long from, long to) => _fronts.Exists(f =>
		f.StartsAt < to && (f.EndsAt ?? long.MaxValue) > from && f.Weather is not (WeatherIds.Cloudy or WeatherIds.Windy));
}
