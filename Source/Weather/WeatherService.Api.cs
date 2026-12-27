using System.Linq;
using Belium.Weather.Calendar;
using Belium.Weather.Forecast;
using Belium.Weather.State;
using Godot;
using GArray = Godot.Collections.Array;
using GDictionary = Godot.Collections.Dictionary;

namespace Belium.Weather;

/// <summary>
/// Consultas y órdenes para GDScript, con el nombre de C#: <c>Clima.call(&amp;"GetStatus")</c>.
/// </summary>
public partial class WeatherService
{
	private const string IconFolder = "res://Resources/Materials/Icons/";

	private bool _softFlashes;

	/// <summary>
	/// Fecha, clima y temperatura de donde está el jugador. Vacío si no hay mapa. Claves: <c>year</c>, <c>season</c>,
	/// <c>season_name</c>, <c>season_icon</c>, <c>day</c>, <c>weekday</c>, <c>weekday_name</c>, <c>hour</c>,
	/// <c>minute</c>, <c>slot</c>, <c>zone_id</c>, <c>weather</c>, <c>weather_name</c>, <c>weather_icon</c>,
	/// <c>level</c>, <c>windy</c>, <c>intensity</c>, <c>temperature</c>, <c>temperature_icon</c>, <c>harsh_sun</c>.
	/// </summary>
	public GDictionary GetStatus()
	{
		if (_map == null)
			return new GDictionary();
		GameDate date = _clock.Date;
		var status = new GDictionary
		{
			["year"] = date.Year,
			["season"] = GameCalendar.Id(date.Season),
			["season_name"] = GameCalendar.DisplayName(date.Season),
			["season_icon"] = $"{IconFolder}season_{GameCalendar.Id(date.Season)}.png",
			["day"] = date.Day,
			["weekday"] = date.Weekday,
			["weekday_name"] = GameCalendar.WeekdayName(date.Weekday),
			["hour"] = date.Hour,
			["minute"] = date.Minute % 60,
			["slot"] = GameCalendar.Id(date.Slot),
		};
		if (_simulation == null)
			return status;
		status["zone_id"] = _now.Zone.Id;
		status["weather"] = _now.Weather.Id;
		status["weather_name"] = WeatherIcons.Name(_now, date);
		status["weather_icon"] = $"{IconFolder}{WeatherIcons.Weather(_now, date)}.png";
		status["level"] = _now.Weather.Level;
		status["windy"] = _now.Weather.Windy;
		status["intensity"] = _now.Sample.Intensity;
		status["temperature"] = Mathf.RoundToInt(_now.Temperature);
		status["temperature_icon"] = $"{IconFolder}{WeatherIcons.Temperature(_now.Temperature)}.png";
		status["harsh_sun"] = _now.HarshSun;
		return status;
	}

	/// <summary>Hora del juego con decimales, de 0 a 24, o −1 si no hay mapa.</summary>
	public double GetHour() => _map == null ? -1.0 : _clock.HourOfDay;

	/// <summary>
	/// Clima con el que empieza un combate aquí: <c>weather</c> (id de <c>when.weather</c> o ""), <c>temperature</c> y
	/// <c>accuracy</c> (multiplicador de la niebla).
	/// </summary>
	public GDictionary GetBattleWeather() => new()
	{
		["weather"] = _simulation == null ? "" : BattleWeather.IdOf(_now),
		["temperature"] = _simulation == null ? 20.0f : _now.Temperature,
		["accuracy"] = _simulation == null ? 1.0f : BattleWeather.AccuracyOf(_now),
	};

	/// <summary>
	/// Boletín de 5 días de las zonas visitadas y sus vecinas (§6.7). Cada entrada: <c>zone_id</c>, <c>zone_name</c>,
	/// <c>day</c> (1 = hoy), <c>weekday_name</c>, <c>weather</c>, <c>weather_name</c>. No dice cuáles pueden fallar.
	/// </summary>
	public GArray GetForecastNews()
	{
		var result = new GArray();
		if (_simulation == null)
			return result;
		int today = _clock.Date.AbsoluteDay;
		var visited = _save?.Story.VisitedZones.ToHashSet() ?? new();
		visited.Add(_now.Zone.Id);
		foreach (NewsEntry entry in _simulation.News(today, visited))
		{
			result.Add(new GDictionary
			{
				["zone_id"] = entry.ZoneId,
				["zone_name"] = _simulation.Map.Find(entry.ZoneId)?.DisplayName ?? "",
				["day"] = entry.Day - today + 1,
				["weekday_name"] = GameCalendar.WeekdayName(entry.Day),
				["weather"] = entry.Weather.Id,
				["weather_name"] = WeatherCatalog.DisplayName(entry.Weather.Id, entry.Weather.Level, night: false),
			});
		}
		return result;
	}

	/// <summary>
	/// Clima de un evento de historia, por encima del pronóstico y guardado con la partida. <paramref name="zones"/> vacío =
	/// todo el mapa; <paramref name="hours"/> 0 = hasta <see cref="EndStoryWeather"/>. Devuelve su id, o "" si no se pudo.
	/// </summary>
	public string StartStoryWeather(string weather, string[] zones, double hours, int level) =>
		_simulation?.StartStory(weather, zones ?? System.Array.Empty<string>(), hours, level, _clock.Minutes) ?? "";

	/// <summary>Termina un clima de historia: se apaga poco a poco.</summary>
	public bool EndStoryWeather(string id) => _simulation?.EndStory(id, _clock.Minutes) ?? false;

	/// <summary>Nieve acumulada en una zona, de 0 a 1.</summary>
	public float GetSnowCover(string zoneId) =>
		_simulation?.Map.Find(zoneId) is { } zone ? SnowCover.At(_clock.Minutes, _startDay, zone.SnowLevel) : 0f;

	/// <summary>Opción para personas fotosensibles: los rayos casi no iluminan y se notan por el trueno.</summary>
	public bool GetSoftFlashes() => _softFlashes;

	public void SetSoftFlashes(bool enabled)
	{
		_softFlashes = enabled;
		WeatherOptions.SaveSoftFlashes(enabled);
		if (_presenter != null)
			_presenter.SoftFlashes = enabled;
	}
}
