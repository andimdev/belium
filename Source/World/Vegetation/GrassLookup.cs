using System.Collections.Generic;
using Godot;

namespace Belium.World.Vegetation;

/// <summary>Índice espacial (rejilla XZ) de mechones de hierba para saber si un punto la pisa.</summary>
public sealed class GrassLookup
{
	private readonly float _cell;
	private readonly Dictionary<Vector2I, List<Vector2>> _cells = new();

	public GrassLookup(float cellSize = 1f) => _cell = cellSize;

	public int Count { get; private set; }
	public bool IsEmpty => Count == 0;

	public void Clear()
	{
		_cells.Clear();
		Count = 0;
	}

	public void Add(Vector2 xz)
	{
		var key = KeyOf(xz);
		if (!_cells.TryGetValue(key, out var list))
			_cells[key] = list = new List<Vector2>();
		list.Add(xz);
		Count++;
	}

	/// <summary>True si hay un mechón a menos de <paramref name="radius"/> del punto (en XZ).</summary>
	public bool AnyWithin(Vector3 worldPosition, float radius)
	{
		if (Count == 0)
			return false;
		float r2 = radius * radius;
		var p = new Vector2(worldPosition.X, worldPosition.Z);
		var c = KeyOf(p);
		for (int dx = -1; dx <= 1; dx++)
		for (int dz = -1; dz <= 1; dz++)
		{
			if (!_cells.TryGetValue(new Vector2I(c.X + dx, c.Y + dz), out var list))
				continue;
			foreach (var q in list)
				if (p.DistanceSquaredTo(q) <= r2)
					return true;
		}
		return false;
	}

	private Vector2I KeyOf(Vector2 p) => new(Mathf.FloorToInt(p.X / _cell), Mathf.FloorToInt(p.Y / _cell));
}
