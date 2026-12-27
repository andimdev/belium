using System;
using Belium.Save.Model;
using Belium.Weather.Calendar;
using Belium.Weather.Zones;

namespace Belium.Weather.Forecast;

/// <summary>
/// Mantiene el pronóstico: hoy y los 6 días siguientes. Lo ya hecho no cambia; cada medianoche se añade un día.
/// Trabaja sobre el <see cref="WeatherState"/> de la partida, así que guardar es solo escribirlo.
/// </summary>
public sealed class WeatherPlan
{
	public const int DaysAhead = 6;
	private const string StorySource = "story";

	private readonly WeatherState _state;
	private readonly WeatherZoneMap _map;

	public WeatherPlan(WeatherState state, WeatherZoneMap map)
	{
		_state = state;
		_map = map;
		if (_state.Seed == 0)
			_state.Seed = Random.Shared.NextInt64(1, long.MaxValue);
	}

	public WeatherState State => _state;

	/// <summary>Genera los días que falten y olvida los frentes terminados.</summary>
	public void EnsureUpTo(int today)
	{
		bool continues = _state.PlannedFrom <= today && _state.PlannedUntil >= today - 1;
		if (!continues)
		{
			_state.Fronts.RemoveAll(f => f.Source != StorySource);
			_state.PlannedFrom = today;
			_state.PlannedUntil = today - 1;
		}
		long yesterday = (long)(today - 1) * GameCalendar.MinutesPerDay;
		_state.Fronts.RemoveAll(f => f.EndsAt < yesterday);
		var generator = new ForecastGenerator(_state.Seed, _map, _state.Fronts);
		for (int day = _state.PlannedUntil.Value + 1; day <= today + DaysAhead; day++)
		{
			generator.GenerateDay(day);
			_state.PlannedUntil = day;
		}
	}

	/// <summary>Descarta el pronóstico (cambio de fecha a mano) y conserva los eventos de historia.</summary>
	public void Reset(int today)
	{
		_state.PlannedFrom = null;
		_state.PlannedUntil = null;
		EnsureUpTo(today);
	}
}
