using System;
using Belium.Weather.Calendar;
using Belium.Weather.Forecast;
using Godot;

namespace Belium.Weather.State;

/// <summary>Temperatura en °C (Docs/clima_estaciones.md §5.1). Se calcula, no se guarda.</summary>
public sealed class TemperatureModel
{
	public const float HarshSunOn = 40f;
	public const float HarshSunOff = 38f;
	private const float Coldest = -45f;
	private const float Hottest = 50f;
	private const double ColdestHour = 5.0;
	private const double HottestHour = 15.0;

	private static readonly (float Min, float Max)[] SeasonRange = { (20f, 34f), (8f, 19f), (-10f, 3f), (11f, 23f) };

	private readonly long _seed;

	public TemperatureModel(long seed) => _seed = seed;

	/// <param name="weather">Clima de la zona y su intensidad, de 0 a 1.</param>
	public float At(double minute, string weather, float intensity, float zoneOffset)
	{
		GameDate date = GameCalendar.FromMinutes(minute);
		double dayPosition = minute / GameCalendar.MinutesPerDay;
		float warmth = Warmth(date.Minute / 60.0);
		float value = SeasonBase(date, dayPosition, warmth) + DailyVariation(dayPosition) + zoneOffset;
		if (date.Season == Season.Summer)
			value += HeatWave(dayPosition) * Mathf.Lerp(0.35f, 1f, warmth);
		value += WeatherEffect(weather) * Mathf.Clamp(intensity, 0f, 1f);
		return Mathf.Clamp(value, Coldest, Hottest);
	}

	/// <summary>0 a las 05:00 y 1 a las 15:00, con una curva suave.</summary>
	private static float Warmth(double hour)
	{
		double rise = HottestHour - ColdestHour;
		double since = (hour - ColdestHour + 24.0) % 24.0;
		double t = since <= rise ? since / rise : 1.0 - (since - rise) / (24.0 - rise);
		return (float)(0.5 - 0.5 * Math.Cos(t * Math.PI));
	}

	/// <summary>Curva de la estación. El último y el primer día se mezclan con la vecina para no saltar de golpe a medianoche.</summary>
	private static float SeasonBase(GameDate date, double dayPosition, float warmth)
	{
		int season = (int)date.Season;
		float now = SeasonTemperature(season, warmth);
		double since = dayPosition - (date.AbsoluteDay - (date.Day - 1));
		double left = GameCalendar.DaysPerSeason - since;
		if (since < 1.0)
			return Mathf.Lerp(SeasonTemperature(season - 1, warmth), now, 0.5f + 0.5f * (float)since);
		if (left < 1.0)
			return Mathf.Lerp(SeasonTemperature(season + 1, warmth), now, 0.5f + 0.5f * (float)left);
		return now;
	}

	private static float SeasonTemperature(int season, float warmth)
	{
		var (min, max) = SeasonRange[(season + GameCalendar.SeasonsPerYear) % GameCalendar.SeasonsPerYear];
		return Mathf.Lerp(min, max, warmth);
	}

	/// <summary>De −3 a +3 °C, distinta cada día y sin saltos entre uno y otro.</summary>
	private float DailyVariation(double dayPosition)
	{
		int day = (int)dayPosition;
		float t = Mathf.SmoothStep(0f, 1f, (float)(dayPosition - day));
		return Mathf.Lerp(DayNoise(day), DayNoise(day + 1), t);
	}

	private float DayNoise(int day) => (float)new WeatherRandom(_seed, day, WeatherRandom.Key("temperature")).Range(-3.0, 3.0);

	/// <summary>Ola de calor: en cada semana de verano, un 40 % de probabilidad de 2 a 4 días con 6 a 16 °C más.</summary>
	private float HeatWave(double dayPosition)
	{
		int week = (int)dayPosition / GameCalendar.DaysPerWeek;
		var random = new WeatherRandom(_seed, week, WeatherRandom.Key("heat_wave"));
		if (!random.Chance(0.40))
			return 0f;
		int length = random.Int(2, 4);
		double start = week * GameCalendar.DaysPerWeek + random.Int(0, GameCalendar.DaysPerWeek - length);
		float strength = (float)random.Range(6.0, 16.0);
		double inside = dayPosition - start;
		if (inside <= 0.0 || inside >= length)
			return 0f;
		// Crece en la primera madrugada y se va en la última noche.
		return strength * Mathf.Clamp((float)Math.Min(inside / 0.3, (length - inside) / 0.15), 0f, 1f);
	}

	private static float WeatherEffect(string weather) => weather switch
	{
		WeatherIds.Showers => -2f,
		WeatherIds.Rain => -3f,
		WeatherIds.HeavyRain => -4f,
		WeatherIds.Storm or WeatherIds.Thunderstorm => -7f,
		WeatherIds.Hail => -5f,
		WeatherIds.Snow => -2f,
		WeatherIds.Blizzard => -35f,
		WeatherIds.Fog => -1f,
		WeatherIds.Cloudy => -1.5f,
		WeatherIds.Windy => -1f,
		_ => 0f,
	};
}
