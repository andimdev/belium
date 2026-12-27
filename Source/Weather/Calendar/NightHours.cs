namespace Belium.Weather.Calendar;

/// <summary>
/// Horario nocturno de cada estación (Andi, 2026-12-27; Docs/clima_estaciones.md §3): luces de casas y faroles, y
/// luciérnagas. Horas con decimales: 19,75 = 19:45.
/// </summary>
/// <param name="FirefliesFrom">null si en esa estación no hay luciérnagas.</param>
public sealed record NightHours(float LightsOn, float LightsOff, float? FirefliesFrom, float FirefliesUntil = 0f)
{
	private static readonly NightHours Spring = new(At(20), At(9), At(21), At(6, 30));
	private static readonly NightHours Summer = new(At(19, 45), At(8, 45), At(20, 45), At(5, 40));
	private static readonly NightHours Autumn = new(At(20, 30), At(9, 30), At(22), At(7, 50));
	private static readonly NightHours Winter = new(At(19, 15), At(8, 30), null);

	public static NightHours Of(Season season) => season switch
	{
		Season.Summer => Summer,
		Season.Autumn => Autumn,
		Season.Winter => Winter,
		_ => Spring,
	};

	private static float At(int hour, int minute = 0) => hour + minute / 60f;
}
