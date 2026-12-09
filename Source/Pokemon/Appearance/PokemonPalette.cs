using Godot;
using Godot.Collections;

namespace Belium.Pokemon.Appearance;

/// <summary>
/// Juego de colores alternativo de un Pokémon (p. ej. shiny): una entrada por material que cambia.
/// Los materiales que no aparecen se quedan como están.
/// </summary>
[GlobalClass]
public partial class PokemonPalette : Resource
{
	[Export] public string PaletteName { get; set; } = "shiny";
	[Export] public Array<PokemonMaterialColors> Materials { get; set; } = new();
}
