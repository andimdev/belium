using Belium.Weather.Forecast;

namespace Belium.Weather.State;

/// <summary>Clima de una zona: el que se nombra en el menú, en los datos y en combate.</summary>
public readonly record struct ZoneWeather(string Id, int Level, bool Windy, bool Cloudy)
{
	public static readonly ZoneWeather Clear = new(WeatherIds.Clear, 0, false, false);
}

/// <summary>Lo que se ve y se oye en un punto concreto: la suma de los frentes con su intensidad.</summary>
public struct WeatherSample
{
	/// <summary>0 a 1: nubes, luz perdida, lluvia, nevada, granizo, niebla y arena.</summary>
	public float Cloud, Gloom, Rain, Snow, Hail, Fog, Sand;
	/// <summary>1 baja, 2 media, 3 alta.</summary>
	public int FogLevel;
	/// <summary>Viento que pide el clima, de 0 a 2 (0 = el normal de la estación).</summary>
	public float Wind;
	/// <summary>Fuerza de los rayos, de 0 a 1.</summary>
	public float Lightning;
	/// <summary>Intensidad del clima principal, de 0 a 1. La usa la temperatura.</summary>
	public float Intensity;
}
