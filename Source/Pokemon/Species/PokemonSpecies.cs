using System.Collections.Generic;

namespace Belium.Pokemon.Species;

/// <summary>
/// Una especie de la Pokédex (capa global y de solo lectura de Docs/esquema_datos.md), leída de
/// <c>Resources/Pokemon/species/pmXXXX.json</c>. Cada Pokémon del equipo (<c>Belium.Save.Model.PokemonInstance</c>)
/// la referencia por <see cref="SpeciesId"/> y añade sus propios datos; aquí no hay nada de un ejemplar concreto.
///
/// Se leen la identidad, los tipos, las estadísticas base y el bloque <c>visual</c>; <c>learnset</c> y
/// <c>pokedex</c> se añadirán como propiedades cuando el combate y la Pokédex los usen.
/// </summary>
public sealed class PokemonSpecies
{
	public string SpeciesId { get; init; } = "";
	public int NationalDex { get; init; }
	public string DisplayName { get; init; } = "";

	/// <summary>Forma leída (<c>forms.list[].index</c>); 0 = la de la raíz del json.</summary>
	public int Form { get; init; }

	/// <summary>
	/// Id de los archivos de esta forma (json, modelo, imágenes y grito): <c>pm0003_51</c> en una mega con json propio;
	/// si no, el mismo que <see cref="SpeciesId"/>. La identidad del ejemplar no cambia: sigue siendo SpeciesId + Form.
	/// </summary>
	public string ResourceId { get; init; } = "";

	/// <summary>Clave de la forma (<c>altered</c>, <c>origin</c>…), o "" si la especie no tiene formas.</summary>
	public string FormId { get; init; } = "";

	/// <summary>Especie de la que evoluciona (<c>species.evolves_from</c>), o "" si es la primera de su línea.</summary>
	public string EvolvesFrom { get; init; } = "";

	/// <summary>Claves de <c>utils/types.json</c> (<c>water</c>, <c>steel</c>…), en orden.</summary>
	public IReadOnlyList<string> Types { get; init; } = new List<string>();

	public PokemonBaseStats BaseStats { get; init; } = new();
	public PokemonVisualData Visual { get; init; } = new();
}

/// <summary>Estadísticas base de una especie (<c>species.base_stats</c>).</summary>
public sealed class PokemonBaseStats
{
	public int Hp { get; init; }
	public int Attack { get; init; }
	public int Defense { get; init; }
	public int SpecialAttack { get; init; }
	public int SpecialDefense { get; init; }
	public int Speed { get; init; }
}
