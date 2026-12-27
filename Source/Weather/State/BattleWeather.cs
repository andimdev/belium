using Belium.Weather.Forecast;

namespace Belium.Weather.State;

/// <summary>Traduce el clima del mapa al clima con el que empieza un combate (Docs/clima_estaciones.md §5.2).</summary>
public static class BattleWeather
{
	public const string HarshSun = "harsh_sun";

	/// <summary>Id para <c>when.weather</c>, o "" si no hace nada en combate.</summary>
	public static string IdOf(in WeatherNow now) => now.HarshSun ? HarshSun : WeatherCatalog.Get(now.Weather.Id).BattleWeather;

	/// <summary>La niebla baja la precisión un 10, 20 o 30 % según sea baja, media o alta.</summary>
	public static float AccuracyOf(in WeatherNow now) =>
		now.Weather.Id == WeatherIds.Fog ? 1f - 0.1f * System.Math.Clamp(now.Weather.Level, 1, 3) : 1f;
}
