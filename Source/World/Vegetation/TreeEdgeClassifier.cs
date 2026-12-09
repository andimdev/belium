using System;
using System.Collections.Generic;
using Godot;

namespace Belium.World.Vegetation;

/// <summary>
/// Decide qué árboles de un grupo están en el borde exterior (y deben proyectar sombra) y cuáles quedan
/// rodeados por otros (interiores). C# puro, sin nodos: se puede probar fuera de la escena.
///
/// Criterio: para cada árbol se miran los vecinos a menos de <c>neighborRadius</c> metros en el plano XZ y
/// se ordenan por ángulo. Si entre dos vecinos consecutivos queda un hueco angular mayor que
/// <c>maxGapDegrees</c>, por ese lado no hay árboles: es borde. Funciona con filas rectas, al tresbolillo o
/// con formas irregulares, y también marca los bordes de huecos interiores (claros).
/// Con <c>edgeRows</c> &gt; 1 se pela capa a capa: la segunda fila es el borde de lo que queda al quitar
/// la primera, etc.
/// </summary>
public static class TreeEdgeClassifier
{
	/// <returns>Un bool por árbol, en el mismo orden: true = borde (proyecta sombra).</returns>
	public static bool[] Classify(IReadOnlyList<Vector3> origins, float neighborRadius, float maxGapDegrees, int edgeRows)
	{
		int count = origins.Count;
		var isEdge = new bool[count];
		if (count == 0)
			return isEdge;

		float radius = Mathf.Max(0.01f, neighborRadius);
		float radiusSq = radius * radius;
		float maxGap = Mathf.DegToRad(Mathf.Clamp(maxGapDegrees, 1f, 359f));

		// Rejilla espacial de celda = radio: cada árbol solo compara con las 9 celdas vecinas.
		var grid = new Dictionary<(int, int), List<int>>();
		for (int i = 0; i < count; i++)
		{
			var key = Cell(origins[i], radius);
			if (!grid.TryGetValue(key, out var list))
				grid[key] = list = new List<int>(8);
			list.Add(i);
		}

		var remaining = new bool[count];
		Array.Fill(remaining, true);
		var angles = new List<float>(16);
		var newEdges = new List<int>(count);

		for (int row = 0; row < Math.Max(1, edgeRows); row++)
		{
			newEdges.Clear();
			for (int i = 0; i < count; i++)
			{
				if (!remaining[i])
					continue;
				Vector3 a = origins[i];
				var (cx, cz) = Cell(a, radius);
				angles.Clear();
				for (int dx = -1; dx <= 1; dx++)
				for (int dz = -1; dz <= 1; dz++)
				{
					if (!grid.TryGetValue((cx + dx, cz + dz), out var list))
						continue;
					foreach (int j in list)
					{
						if (j == i || !remaining[j])
							continue;
						float ox = origins[j].X - a.X;
						float oz = origins[j].Z - a.Z;
						float d2 = ox * ox + oz * oz;
						if (d2 > radiusSq || d2 < 1e-6f)
							continue;
						angles.Add(Mathf.Atan2(oz, ox));
					}
				}
				if (LargestGap(angles) > maxGap)
					newEdges.Add(i);
			}
			if (newEdges.Count == 0)
				break;
			foreach (int i in newEdges)
			{
				isEdge[i] = true;
				remaining[i] = false;
			}
		}
		return isEdge;
	}

	private static (int, int) Cell(Vector3 p, float size) =>
		(Mathf.FloorToInt(p.X / size), Mathf.FloorToInt(p.Z / size));

	/// <summary>Mayor hueco angular (radianes) entre direcciones consecutivas; 2π si hay menos de dos.</summary>
	private static float LargestGap(List<float> angles)
	{
		if (angles.Count < 2)
			return Mathf.Tau;
		angles.Sort();
		float gap = angles[0] + Mathf.Tau - angles[^1];
		for (int k = 1; k < angles.Count; k++)
			gap = Mathf.Max(gap, angles[k] - angles[k - 1]);
		return gap;
	}
}
