using System.Collections.Generic;

namespace Belium.Weather.Forecast;

/// <summary>Lo que un clima aporta a la escena con intensidad 1. Cada valor va de 0 a 1, salvo el viento (0 a 2).</summary>
public readonly record struct WeatherLook(
	float Cloud = 0f, float Gloom = 0f, float Rain = 0f, float Snow = 0f, float Hail = 0f, float Fog = 0f, float Sand = 0f,
	float Wind = 0f);

/// <summary>Datos fijos de un clima.</summary>
/// <param name="Severity">Si dos climas no se combinan, gana el mayor.</param>
/// <param name="MinZones">Zonas mínimas; si no hay tantas conectadas, cubre todas.</param>
/// <param name="BattleWeather">Clima equivalente en combate, o "" si no hace nada.</param>
/// <param name="LevelNames">Nombre de cada <c>Level</c>, o vacío si el clima no tiene intensidades.</param>
public sealed record WeatherKind(
	string Id, string Name, int Severity, int MinZones, int MaxZones, string BattleWeather, WeatherLook Look, params string[] LevelNames);

/// <summary>Tabla de climas de Docs/clima_estaciones.md §5.3.</summary>
public static class WeatherCatalog
{
	private const int AnyZones = 99;

	private static readonly Dictionary<string, WeatherKind> Kinds = new()
	{
		[WeatherIds.Clear] = new(WeatherIds.Clear, "Despejado", 0, 1, AnyZones, "", new()),
		[WeatherIds.Windy] = new(WeatherIds.Windy, "Ventoso", 10, 3, AnyZones, "", new(Wind: 1.6f)),
		[WeatherIds.Cloudy] = new(WeatherIds.Cloudy, "Nublado", 20, 3, AnyZones, "", new(Cloud: 0.9f, Gloom: 0.35f), "parcial", "medio", "alto"),
		[WeatherIds.Fog] = new(WeatherIds.Fog, "Niebla", 35, 1, 3, "fog", new(Cloud: 0.6f, Gloom: 0.2f, Fog: 1f), "", "baja", "media", "alta"),
		[WeatherIds.Showers] = new(WeatherIds.Showers, "Chubascos", 40, 1, 2, "rain", new(Cloud: 0.65f, Gloom: 0.2f, Rain: 0.3f)),
		[WeatherIds.Rain] = new(WeatherIds.Rain, "Lluvia moderada", 45, 3, AnyZones, "rain", new(Cloud: 0.8f, Gloom: 0.4f, Rain: 0.6f)),
		[WeatherIds.HeavyRain] = new(WeatherIds.HeavyRain, "Lluvia torrencial", 50, 3, AnyZones, "rain", new(Cloud: 0.95f, Gloom: 0.6f, Rain: 0.9f, Wind: 1.3f)),
		[WeatherIds.Snow] = new(WeatherIds.Snow, "Nevada", 60, 3, AnyZones, "snow", new(Cloud: 0.75f, Gloom: 0.2f, Snow: 0.6f), "", "leve", "moderada"),
		[WeatherIds.Hail] = new(WeatherIds.Hail, "Granizo", 70, 1, 2, "hail", new(Cloud: 0.8f, Gloom: 0.4f, Hail: 1f)),
		[WeatherIds.Sandstorm] = new(WeatherIds.Sandstorm, "Tormenta de arena", 75, 1, AnyZones, "sandstorm", new(Cloud: 0.8f, Gloom: 0.3f, Sand: 1f, Wind: 1.7f)),
		[WeatherIds.Storm] = new(WeatherIds.Storm, "Tormenta", 80, 5, 20, "rain", new(Cloud: 1f, Gloom: 0.9f, Rain: 1f, Wind: 2f)),
		[WeatherIds.Thunderstorm] = new(WeatherIds.Thunderstorm, "Tormenta eléctrica", 81, 5, 20, "rain", new(Cloud: 1f, Gloom: 0.95f, Rain: 1f, Wind: 2f)),
		[WeatherIds.Blizzard] = new(WeatherIds.Blizzard, "Ventisca", 90, 5, AnyZones, "blizzard", new(Cloud: 1f, Gloom: 0.5f, Snow: 1f, Wind: 2f)),
	};

	/// <summary>Un id desconocido se trata como despejado.</summary>
	public static WeatherKind Get(string id) => Kinds.GetValueOrDefault(id ?? "", Kinds[WeatherIds.Clear]);

	public static bool Exists(string id) => id != null && Kinds.ContainsKey(id);

	public static bool IsRain(string id) => id is WeatherIds.Showers or WeatherIds.Rain or WeatherIds.HeavyRain;

	/// <summary>Combinaciones permitidas (§5.3). La tormenta convive con el chubasco en el que se convierte al apagarse.</summary>
	public static bool CanCombine(string a, string b)
	{
		if (a == b)
			return true;
		if (a == WeatherIds.Storm || b == WeatherIds.Storm)
			return IsRain(a) || IsRain(b) || a == WeatherIds.Cloudy || b == WeatherIds.Cloudy;
		if (a == WeatherIds.Windy || b == WeatherIds.Windy)
			return a == WeatherIds.Cloudy || b == WeatherIds.Cloudy;
		return (IsRain(a) || a == WeatherIds.Cloudy) && (IsRain(b) || b == WeatherIds.Cloudy);
	}

	/// <summary>«Nevada moderada», «Niebla alta», «Parcialmente nublado»; de noche, «Noche despejada».</summary>
	public static string DisplayName(string id, int level, bool night)
	{
		if (id == WeatherIds.Clear)
			return night ? "Noche despejada" : "Soleado";
		if (id == WeatherIds.Cloudy && level == 0)
			return "Parcialmente nublado";
		WeatherKind kind = Get(id);
		return level >= 0 && level < kind.LevelNames.Length && kind.LevelNames[level].Length > 0
			? $"{kind.Name} {kind.LevelNames[level]}"
			: kind.Name;
	}
}
