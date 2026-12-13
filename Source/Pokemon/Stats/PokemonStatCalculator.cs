using System;

namespace Belium.Pokemon.Stats;

/// <summary>
/// Fórmulas de estadísticas (generación III en adelante). Las estadísticas finales no se guardan: se calculan con
/// la base de la especie, los IV/EV y el nivel del ejemplar (Docs/sistema_guardado.md §4).
/// </summary>
public static class PokemonStatCalculator
{
	/// <summary>PS máximos. Con base 1 (Shedinja) siempre 1.</summary>
	public static int MaxHp(int baseHp, int iv, int ev, int level)
	{
		if (baseHp <= 1)
			return 1;
		level = Math.Clamp(level, 1, 100);
		return (2 * baseHp + iv + (ev / 4)) * level / 100 + level + 10;
	}

	/// <summary>Otra estadística; <paramref name="natureMultiplier"/> es 0.9, 1 o 1.1.</summary>
	public static int Stat(int baseStat, int iv, int ev, int level, float natureMultiplier = 1f)
	{
		level = Math.Clamp(level, 1, 100);
		int raw = (2 * baseStat + iv + (ev / 4)) * level / 100 + 5;
		return (int)MathF.Floor(raw * natureMultiplier);
	}
}
