using System.Collections.Generic;

namespace Belium.Pokemon.Species;

/// <summary>
/// Bloque <c>visual.light</c> de <c>species/pmXXXX.json</c>: la luz que da la especie a cualquier hora, sea del tipo que sea.
/// La muestra <see cref="Appearance.PokemonLight3D"/>. Sin bloque o con <c>emits_light: false</c>, no da luz.
/// </summary>
public sealed class PokemonLightData
{
	/// <summary>Da luz (<c>emits_light</c>).</summary>
	public bool EmitsLight { get; init; }

	/// <summary>Hasta dónde llega, en metros desde el Pokémon (<c>area_m</c>, radio).</summary>
	public float AreaMeters { get; init; }

	/// <summary>Intensidad (<c>strength</c>): <c>low</c>, <c>mid-low</c>, <c>medium</c>, <c>mid-high</c> o <c>high</c> (también <c>medium-low</c> y <c>medium-high</c>).</summary>
	public string Strength { get; init; } = "";

	/// <summary>Colores (<c>colors</c>), el principal primero: nombres en inglés o <c>#rrggbb</c>.</summary>
	public IReadOnlyList<string> Colors { get; init; } = new List<string>();

	/// <summary>
	/// <c>is_uniform</c>: true = luz fija, sin cambios; false = parpadea y crepita, con intensidad y área variables.
	/// </summary>
	public bool IsUniform { get; init; } = true;
}
