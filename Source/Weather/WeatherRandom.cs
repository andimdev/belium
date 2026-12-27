namespace Belium.Weather;

/// <summary>
/// Azar reproducible (SplitMix64): la misma semilla y las mismas claves dan siempre lo mismo, en cualquier equipo y
/// versión de .NET. Así el pronóstico no depende de cuándo se mire.
/// </summary>
public sealed class WeatherRandom
{
	private ulong _state;

	public WeatherRandom(long seed, params long[] keys)
	{
		_state = (ulong)seed;
		foreach (long key in keys)
			_state = Mix(_state ^ ((ulong)key + 0x9E3779B97F4A7C15UL));
	}

	/// <summary>De 0 (incluido) a 1 (sin incluir).</summary>
	public double Next()
	{
		_state += 0x9E3779B97F4A7C15UL;
		return (Mix(_state) >> 11) * (1.0 / (1UL << 53));
	}

	public double Range(double min, double max) => min + (max - min) * Next();

	/// <summary>Entero de <paramref name="min"/> a <paramref name="max"/>, los dos incluidos.</summary>
	public int Int(int min, int max) => max <= min ? min : min + (int)(Next() * (max - min + 1));

	public bool Chance(double probability) => Next() < probability;

	/// <summary>Índice elegido según sus pesos.</summary>
	public int Weighted(params double[] weights)
	{
		double total = 0.0;
		foreach (double w in weights)
			total += w;
		double pick = Next() * total;
		for (int i = 0; i < weights.Length; i++)
		{
			pick -= weights[i];
			if (pick < 0.0)
				return i;
		}
		return weights.Length - 1;
	}

	/// <summary>Clave numérica estable de un texto (FNV-1a); <c>string.GetHashCode</c> cambia en cada ejecución.</summary>
	public static long Key(string text)
	{
		ulong hash = 14695981039346656037UL;
		foreach (char c in text ?? "")
			hash = (hash ^ c) * 1099511628211UL;
		return (long)hash;
	}

	private static ulong Mix(ulong z)
	{
		z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
		z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
		return z ^ (z >> 31);
	}
}
