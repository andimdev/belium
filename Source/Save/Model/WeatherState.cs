using System.Collections.Generic;

namespace Belium.Save.Model;

/// <summary>
/// Clima guardado (Docs/clima_estaciones.md §6.6): la semilla, hasta qué día está hecho el pronóstico y sus frentes.
/// Los momentos son minutos de juego contados desde el día 1 de verano del año 1.
/// </summary>
public sealed class WeatherState
{
	/// <summary>0 = sin generar todavía.</summary>
	public long Seed { get; set; }
	/// <summary>Primer y último día (absolutos) con pronóstico; null = ninguno.</summary>
	public int? PlannedFrom { get; set; }
	public int? PlannedUntil { get; set; }
	public List<WeatherFront> Fronts { get; set; } = new();
}

/// <summary>Un clima que ocupa varias zonas vecinas durante un tiempo.</summary>
public sealed class WeatherFront
{
	public string Id { get; set; } = "";
	/// <summary>Id de <c>WeatherIds</c>.</summary>
	public string Weather { get; set; } = "";
	/// <summary>Intensidad con nombre: nublado 0 parcial, 1 media, 2 alta; niebla 1 baja, 2 media, 3 alta; nevada 1 leve, 2 moderada.</summary>
	public int Level { get; set; }
	/// <summary>Fuerza en el epicentro, de 0 a 1.</summary>
	public double Strength { get; set; } = 1.0;
	public string EpicenterZone { get; set; } = "";
	/// <summary>Epicentro en el mundo: x, z.</summary>
	public double[] Epicenter { get; set; } = { 0, 0 };
	public List<string> Zones { get; set; } = new();
	public long StartsAt { get; set; }
	/// <summary>null = evento de historia sin final fijado.</summary>
	public long? EndsAt { get; set; }
	/// <summary><c>forecast</c> o <c>story</c>.</summary>
	public string Source { get; set; } = "forecast";
	/// <summary>Cuánto tarda en apagarse, en minutos de juego.</summary>
	public int FadeMinutes { get; set; } = 30;
	/// <summary>Tramo con rayos de una tormenta; null = no se vuelve eléctrica.</summary>
	public long? ElectricFrom { get; set; }
	public long? ElectricUntil { get; set; }
}
