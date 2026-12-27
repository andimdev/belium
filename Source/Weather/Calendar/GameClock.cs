using System;

namespace Belium.Weather.Calendar;

/// <summary>
/// Reloj del juego en minutos absolutos (0 = día 1 de verano del año 1, 00:00). Avanza con el tiempo real, así que no
/// se frena con pocos fotogramas ni se detiene en menús y combates.
/// </summary>
public sealed class GameClock
{
	/// <summary>Un parón más largo (ordenador suspendido, depurador) no adelanta el calendario de golpe.</summary>
	private const double LongestStepSeconds = 20.0;

	private ulong _lastTick;

	public double Minutes { get; private set; }
	public GameDate Date => GameCalendar.FromMinutes(Minutes);
	public double HourOfDay => Minutes % GameCalendar.MinutesPerDay / 60.0;

	public void Set(double minutes) => Minutes = Math.Max(minutes, 0.0);

	/// <summary>Cambia la hora sin cambiar el día.</summary>
	public void SetHour(double hour)
	{
		double day = Math.Floor(Minutes / GameCalendar.MinutesPerDay);
		Set(day * GameCalendar.MinutesPerDay + Math.Clamp(hour, 0.0, 23.9998) * 60.0);
	}

	/// <summary>Olvida el tiempo real transcurrido: el siguiente <see cref="Advance"/> cuenta desde ahora.</summary>
	public void Rebase(ulong nowMs) => _lastTick = nowMs;

	public void Advance(ulong nowMs, double realMinutesPerDay)
	{
		double seconds = Math.Min((nowMs - _lastTick) / 1000.0, LongestStepSeconds);
		_lastTick = nowMs;
		if (seconds > 0.0 && realMinutesPerDay > 0.0)
			Minutes += seconds / 60.0 * GameCalendar.MinutesPerDay / realMinutesPerDay;
	}
}
