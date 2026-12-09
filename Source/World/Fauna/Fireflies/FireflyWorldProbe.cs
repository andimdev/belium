using System.Collections.Generic;
using Belium.World.Environment;
using Godot;

namespace Belium.World.Fauna.Fireflies;

/// <summary>
/// Consultas al mundo para las luciérnagas: suelo (terreno o agua) y obstáculos sólidos (edificios, farolas,
/// buzones...). Los obstáculos son cajas alineadas a los ejes ya ensanchadas con el margen.
/// </summary>
public sealed class FireflyWorldProbe
{
	private readonly ITerrainHeightProvider _terrain;
	private readonly List<Aabb> _avoid = new();
	private readonly List<Aabb> _water = new();

	public FireflyWorldProbe(ITerrainHeightProvider terrain) => _terrain = terrain;

	public void SetAvoidAreas(IEnumerable<Aabb> areas)
	{
		_avoid.Clear();
		_avoid.AddRange(areas);
	}

	public void SetWaterAreas(IEnumerable<Aabb> areas)
	{
		_water.Clear();
		_water.AddRange(areas);
	}

	public int ObstacleCount => _avoid.Count;

	/// <summary>True si el punto cae en la huella (XZ) de un obstáculo.</summary>
	public bool IsAvoided(Vector3 p)
	{
		foreach (var a in _avoid)
			if (InsideXZ(a, p))
				return true;
		return false;
	}

	/// <summary>Saca el punto de la huella XZ de cualquier obstáculo por la cara más cercana. True si lo movió.</summary>
	public bool PushOutXZ(ref Vector3 p)
	{
		bool moved = false;
		foreach (var a in _avoid)
			if (InsideXZ(a, p))
			{
				PushToNearestSide(a, ref p);
				moved = true;
			}
		return moved;
	}

	/// <summary>Saca el punto (en 3D: dentro de la caja, también en altura) por la cara lateral más cercana.</summary>
	public bool PushOut(ref Vector3 p)
	{
		bool moved = false;
		foreach (var a in _avoid)
			if (InsideXZ(a, p) && p.Y > a.Position.Y && p.Y < a.End.Y)
			{
				PushToNearestSide(a, ref p);
				moved = true;
			}
		return moved;
	}

	private static void PushToNearestSide(in Aabb a, ref Vector3 p)
	{
		const float skin = 0.02f;
		float left = p.X - a.Position.X, right = a.End.X - p.X;
		float back = p.Z - a.Position.Z, front = a.End.Z - p.Z;
		float min = Mathf.Min(Mathf.Min(left, right), Mathf.Min(back, front));
		if (min == left) p.X = a.Position.X - skin;
		else if (min == right) p.X = a.End.X + skin;
		else if (min == back) p.Z = a.Position.Z - skin;
		else p.Z = a.End.Z + skin;
	}

	/// <summary>Altura del suelo; sobre el agua, la superficie del agua y no el fondo hundido.</summary>
	public float SampleGround(Vector3 p, float fallback)
	{
		float h = _terrain != null && _terrain.TryGetHeight(p, out var th) ? th : fallback;
		foreach (var a in _water)
			if (InsideXZ(a, p))
				h = Mathf.Max(h, a.End.Y);
		return h;
	}

	private static bool InsideXZ(in Aabb a, Vector3 p) =>
		p.X > a.Position.X && p.X < a.End.X && p.Z > a.Position.Z && p.Z < a.End.Z;
}
