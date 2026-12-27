namespace Belium.Weather.Forecast;

/// <summary>Ids de los climas. Son los que llevan los datos y la partida; el jugador ve <see cref="WeatherCatalog"/>.</summary>
public static class WeatherIds
{
	public const string Clear = "clear";
	public const string Cloudy = "cloudy";
	public const string Showers = "showers";
	public const string Rain = "rain";
	public const string HeavyRain = "heavy_rain";
	public const string Storm = "storm";
	/// <summary>Una tormenta mientras tiene rayos. No existe como frente propio.</summary>
	public const string Thunderstorm = "thunderstorm";
	public const string Fog = "fog";
	public const string Hail = "hail";
	public const string Snow = "snow";
	public const string Blizzard = "blizzard";
	public const string Windy = "windy";
	public const string Sandstorm = "sandstorm";
}
