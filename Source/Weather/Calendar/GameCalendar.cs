using System;

namespace Belium.Weather.Calendar;

public enum Season { Summer, Autumn, Winter, Spring }

public enum DaySlot { Morning, Day, Dusk, Night }

/// <summary>
/// Un momento del calendario del juego: año de 112 días, 4 estaciones de 28 días, semanas de 7.
/// </summary>
/// <param name="Year">Desde 1. El año empieza el día 1 de verano.</param>
/// <param name="Day">Día de la estación, de 1 a 28.</param>
/// <param name="Minute">Minuto del día, de 0 a 1439.</param>
public readonly record struct GameDate(int Year, Season Season, int Day, int Minute)
{
	public int Hour => Minute / 60;
	public DaySlot Slot => GameCalendar.SlotAt(Minute);
	public int AbsoluteDay => GameCalendar.AbsoluteDay(Year, Season, Day);
	/// <summary>0 = lunes.</summary>
	public int Weekday => AbsoluteDay % GameCalendar.DaysPerWeek;
}

/// <summary>Reglas del calendario (Docs/clima_estaciones.md §1 y §3). Sin estado: el reloj es de WeatherService.</summary>
public static class GameCalendar
{
	public const int MinutesPerDay = 1440;
	public const int DaysPerWeek = 7;
	public const int DaysPerSeason = 28;
	public const int SeasonsPerYear = 4;
	public const int DaysPerYear = DaysPerSeason * SeasonsPerYear;
	public const double RealMinutesPerDay = 15.0;
	/// <summary>Minutos de juego que pasan en un minuto real.</summary>
	public const double GameMinutesPerRealMinute = MinutesPerDay / RealMinutesPerDay;

	public const int MorningStart = 4 * 60 + 30;
	public const int DayStart = 10 * 60 + 30;
	public const int DuskStart = 17 * 60;
	public const int NightStart = 20 * 60;

	private static readonly string[] SeasonIds = { "summer", "autumn", "winter", "spring" };
	private static readonly string[] SeasonNames = { "Verano", "Otoño", "Invierno", "Primavera" };
	private static readonly string[] SlotIds = { "morning", "day", "dusk", "night" };
	private static readonly string[] WeekdayNames = { "Lunes", "Martes", "Miércoles", "Jueves", "Viernes", "Sábado", "Domingo" };

	public static DaySlot SlotAt(int minute) => minute switch
	{
		>= NightStart or < MorningStart => DaySlot.Night,
		>= DuskStart => DaySlot.Dusk,
		>= DayStart => DaySlot.Day,
		_ => DaySlot.Morning,
	};

	/// <summary>Minuto del día en que empieza un tramo.</summary>
	public static int StartOf(DaySlot slot) => slot switch
	{
		DaySlot.Morning => MorningStart,
		DaySlot.Day => DayStart,
		DaySlot.Dusk => DuskStart,
		_ => NightStart,
	};

	public static int AbsoluteDay(int year, Season season, int day) =>
		(Math.Max(year, 1) - 1) * DaysPerYear + (int)season * DaysPerSeason + Math.Clamp(day, 1, DaysPerSeason) - 1;

	public static GameDate FromDay(int absoluteDay, int minute = 0) => new(
		absoluteDay / DaysPerYear + 1,
		(Season)(absoluteDay % DaysPerYear / DaysPerSeason),
		absoluteDay % DaysPerSeason + 1,
		minute);

	public static GameDate FromMinutes(double absoluteMinutes)
	{
		long whole = (long)Math.Max(absoluteMinutes, 0.0);
		return FromDay((int)(whole / MinutesPerDay), (int)(whole % MinutesPerDay));
	}

	public static double ToMinutes(GameDate date) => (double)date.AbsoluteDay * MinutesPerDay + date.Minute;

	public static string Id(Season season) => SeasonIds[(int)season];
	public static string Id(DaySlot slot) => SlotIds[(int)slot];
	public static string DisplayName(Season season) => SeasonNames[(int)season];
	public static string WeekdayName(int weekday) => WeekdayNames[weekday % DaysPerWeek];

	/// <summary>Estación a partir de su id; una desconocida da <c>Spring</c>, la de la partida inicial.</summary>
	public static Season ParseSeason(string id)
	{
		int index = Array.IndexOf(SeasonIds, id);
		return index < 0 ? Season.Spring : (Season)index;
	}
}
