using Belium.Weather.Calendar;
using Belium.Weather.Forecast;

namespace Belium.Weather.State;

/// <summary>Ícono y nombre del clima para la interfaz (tabla de Docs/clima_estaciones.md §7).</summary>
public static class WeatherIcons
{
	private const float Hot = 28f;
	private const float Cold = 10f;

	/// <summary>Archivo de Resources/Materials/Icons, sin extensión.</summary>
	public static string Weather(in WeatherNow now, GameDate date)
	{
		bool night = date.Slot == DaySlot.Night;
		ZoneWeather w = now.Weather;
		return w.Id switch
		{
			WeatherIds.Clear when now.HarshSun => "weather_hot",
			WeatherIds.Clear when night => "weather_clear_night",
			WeatherIds.Clear => IsLowSun(date) ? "weather_sunrise" : "weather_sunny",
			WeatherIds.Cloudy when w.Windy && w.Level > 0 => "weather_windy",
			WeatherIds.Cloudy when w.Windy => night ? "weather_windy_night" : "weather_windy_day",
			WeatherIds.Cloudy when w.Level == 0 => night ? "weather_partly_cloudy_night" : "weather_partly_cloudy",
			WeatherIds.Cloudy => night ? "weather_cloudy_night" : "weather_cloudy",
			WeatherIds.Showers => night ? "weather_rain_night" : "weather_rain_day",
			WeatherIds.Rain => "weather_rain",
			WeatherIds.HeavyRain => "weather_heavy_rain",
			WeatherIds.Storm => night ? "weather_thunderstorm_night" : "weather_thunderstorm",
			WeatherIds.Thunderstorm => "weather_heavy_thunderstorm",
			WeatherIds.Fog => "weather_fog",
			WeatherIds.Hail => night ? "weather_sleet" : "weather_hail_day",
			WeatherIds.Snow when w.Level >= 2 => "weather_snow",
			WeatherIds.Snow => night ? "weather_snow_night" : "weather_snow_day",
			WeatherIds.Blizzard => "weather_snowflake",
			WeatherIds.Windy => "weather_wind",
			WeatherIds.Sandstorm => "weather_tornado",
			_ => "weather_sunny",
		};
	}

	public static string Name(in WeatherNow now, GameDate date) => now.HarshSun
		? "Sol intenso"
		: WeatherCatalog.DisplayName(now.Weather.Id, now.Weather.Level, date.Slot == DaySlot.Night);

	public static string Temperature(float celsius) => celsius switch
	{
		>= Hot => "weather_temperature_high",
		<= Cold => "weather_temperature_low",
		_ => "weather_temperature_medium",
	};

	/// <summary>Sol bajo: la primera hora y media de la mañana y el atardecer.</summary>
	private static bool IsLowSun(GameDate date) =>
		date.Slot == DaySlot.Dusk || (date.Slot == DaySlot.Morning && date.Minute < GameCalendar.MorningStart + 90);
}
