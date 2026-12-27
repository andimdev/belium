using System.Linq;
using Belium.Weather.Calendar;
using Belium.Weather.Zones;

namespace Belium.Weather.Forecast;

/// <summary>Cuándo y dónde puede darse cada clima (Docs/clima_estaciones.md §4 y §5.3).</summary>
public static class WeatherRules
{
	/// <summary>Motivo por el que el clima no puede darse en esa fecha y zona, o "" si puede.</summary>
	public static string WhyNot(string weather, GameDate date, WeatherZone zone, WeatherZoneMap map)
	{
		Season season = date.Season;
		switch (weather)
		{
			case WeatherIds.Fog:
			case WeatherIds.Snow:
				return season == Season.Winter ? "" : "solo ocurre en invierno";
			case WeatherIds.Blizzard:
				if (season != Season.Winter)
					return "solo ocurre en invierno";
				if (date.Day == 1)
					return "el día 1 de invierno solo cae una nevada muy suave";
				return map.HasHeavySnow ? "" : "solo nace en zonas con nieve «heavy» y este mapa no tiene ninguna";
			case WeatherIds.Hail:
				return season == Season.Autumn ? "" : "solo ocurre en otoño";
			case WeatherIds.Showers:
			case WeatherIds.Rain:
			case WeatherIds.HeavyRain:
				return season != Season.Winter ? "" : "en invierno no llueve";
			case WeatherIds.Storm:
			case WeatherIds.Thunderstorm:
				return season is Season.Summer or Season.Spring ? "" : "solo ocurre en verano y, rara vez, en primavera";
			case WeatherIds.Windy:
				if (season is not (Season.Spring or Season.Autumn))
					return "solo ocurre en primavera y otoño";
				return date.Slot is DaySlot.Morning or DaySlot.Day ? "" : "solo ocurre de mañana y de día";
			case WeatherIds.Sandstorm:
				return zone.ResidentWeather == WeatherIds.Sandstorm || map.Zones.Any(z => z.ResidentWeather == WeatherIds.Sandstorm)
					? ""
					: "es fija de algunas zonas y este mapa no tiene ninguna";
			default:
				return "";
		}
	}
}
