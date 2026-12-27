using Belium.Weather.Calendar;
using Belium.Weather.Zones;
using Godot;

namespace Belium.Weather.State;

/// <summary>
/// Nieve acumulada en una zona, de 0 a 1 (Docs/clima_estaciones.md §4.3). Sale de la fecha y del nivel de la zona, así que
/// no se guarda y es correcta en las zonas que se cargan después.
/// </summary>
public static class SnowCover
{
	private const double MeltDays = 3.0;

	/// <param name="startDay">Día absoluto en que empezó la historia: si ya era invierno, la nieve está completa.</param>
	public static float At(double minute, int startDay, SnowLevel level) =>
		Fraction(minute, startDay) * SnowLevels.GroundCover(level);

	/// <summary>Parte de la nieve de la zona que ya está puesta, de 0 a 1.</summary>
	public static float Fraction(double minute, int startDay)
	{
		GameDate date = GameCalendar.FromMinutes(minute);
		int seasonStart = date.AbsoluteDay - (date.Day - 1);
		double elapsed = minute / GameCalendar.MinutesPerDay - seasonStart;
		bool startedThisSeason = startDay >= seasonStart;
		return date.Season switch
		{
			Season.Winter => startedThisSeason ? 1f : Mathf.SmoothStep(0f, 1f, (float)elapsed),
			Season.Spring when !startedThisSeason => 1f - Mathf.SmoothStep(0f, 1f, (float)(elapsed / MeltDays)),
			_ => 0f,
		};
	}
}
