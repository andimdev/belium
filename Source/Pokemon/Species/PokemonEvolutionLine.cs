using System.Collections.Generic;

namespace Belium.Pokemon.Species;

/// <summary>
/// Línea evolutiva de una especie, siguiendo <c>species.evolves_from</c> hacia atrás. Las megas y formas no cuentan aparte: la
/// partida las guarda como su especie base más un número de forma.
/// </summary>
public static class PokemonEvolutionLine
{
	/// <summary>
	/// Id de la primera especie de la línea (Staraptor → <c>pm0396</c>). Si a mitad falta una ficha, el último id que se conoce
	/// (Metagross → <c>pm0375</c> hasta que exista la de Metang): por eso la partida lo recalcula al cargar.
	/// </summary>
	public static string FirstOf(string speciesId)
	{
		if (string.IsNullOrEmpty(speciesId))
			return "";
		var seen = new HashSet<string> { speciesId };
		string first = speciesId;
		while (PokemonSpeciesCatalog.Exists(first))
		{
			string previous = PokemonSpeciesCatalog.Get(first)?.EvolvesFrom ?? "";
			if (previous.Length == 0 || !seen.Add(previous))	// un ciclo en las fichas no cuelga el juego
				break;
			first = previous;
		}
		return first;
	}
}
