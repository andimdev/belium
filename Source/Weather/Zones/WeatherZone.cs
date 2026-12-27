using System;
using System.Collections.Generic;
using Godot;

namespace Belium.Weather.Zones;

/// <summary>Cuánta nieve recibe una zona (metadato <c>snow_level</c> de su CameraZone).</summary>
public enum SnowLevel { Frost, Light, Moderate, Heavy }

public static class SnowLevels
{
	public static SnowLevel Parse(string id) => Enum.TryParse(id, ignoreCase: true, out SnowLevel level) ? level : SnowLevel.Light;

	/// <summary>Nieve acumulada en el suelo y los modelos, de 0 a 1.</summary>
	public static float GroundCover(SnowLevel level) => level switch
	{
		SnowLevel.Frost => 0.15f,
		SnowLevel.Light => 0.40f,
		SnowLevel.Moderate => 0.70f,
		_ => 1.00f,
	};

	/// <summary>Fuerza máxima de una nevada, de 0 a 1.</summary>
	public static float SnowfallLimit(SnowLevel level) => level switch
	{
		SnowLevel.Frost => 0.25f,
		SnowLevel.Light => 0.50f,
		SnowLevel.Moderate => 0.75f,
		_ => 1.00f,
	};
}

/// <summary>Una CameraZone vista por el clima: sus cajas en planta (x, z) y sus propiedades.</summary>
public sealed class WeatherZone
{
	public WeatherZone(string id, IReadOnlyList<Rect2> boxes)
	{
		Id = id;
		Boxes = boxes;
	}

	public string Id { get; }
	/// <summary>Nombre que ve el jugador.</summary>
	public string DisplayName { get; init; } = "";
	/// <summary>Cajas en planta: X del mundo en X, Z del mundo en Y. Incluye las subzonas.</summary>
	public IReadOnlyList<Rect2> Boxes { get; }
	public SnowLevel SnowLevel { get; init; } = SnowLevel.Light;
	public float TemperatureOffset { get; init; }
	/// <summary>Clima base en lugar del despejado (tormenta de arena), o "".</summary>
	public string ResidentWeather { get; init; } = "";
	/// <summary>Vecinas añadidas a mano, además de las que se tocan.</summary>
	public IReadOnlyList<string> ExtraNeighbors { get; init; } = Array.Empty<string>();
	public List<WeatherZone> Neighbors { get; } = new();

	public Vector2 Center
	{
		get
		{
			Rect2 biggest = Boxes[0];
			foreach (Rect2 box in Boxes)
				if (box.Area > biggest.Area)
					biggest = box;
			return biggest.GetCenter();
		}
	}

	/// <summary>Distancia en planta a la caja más cercana; 0 si el punto está dentro.</summary>
	public float Distance(Vector2 point)
	{
		float best = float.MaxValue;
		foreach (Rect2 box in Boxes)
			best = Mathf.Min(best, point.DistanceTo(point.Clamp(box.Position, box.End)));
		return best;
	}

	/// <summary>Distancia al punto más lejano de la zona.</summary>
	public float FarthestDistance(Vector2 point)
	{
		float best = 0f;
		foreach (Rect2 box in Boxes)
		{
			float dx = Mathf.Max(Mathf.Abs(point.X - box.Position.X), Mathf.Abs(point.X - box.End.X));
			float dy = Mathf.Max(Mathf.Abs(point.Y - box.Position.Y), Mathf.Abs(point.Y - box.End.Y));
			best = Mathf.Max(best, new Vector2(dx, dy).Length());
		}
		return best;
	}

	public bool Touches(WeatherZone other, float margin)
	{
		foreach (Rect2 a in Boxes)
			foreach (Rect2 b in other.Boxes)
				if (a.Grow(margin).Intersects(b, includeBorders: true))
					return true;
		return false;
	}
}
