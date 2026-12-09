using Godot;

namespace Belium.Pokemon.Appearance;

/// <summary>
/// Colores de capa para un material de <c>pokemon_layered.gdshader</c>, identificado por su nombre en el glb
/// (<c>body_a_00</c>, <c>l_eye</c>…). Capas 1 a 4 = canales R, G, B y A de la máscara <c>*_lym.png</c>.
/// Para materiales sin máscara (solo albedo), el shiny se hace con <see cref="AlbedoOverride"/>.
/// </summary>
[GlobalClass]
public partial class PokemonMaterialColors : Resource
{
	[Export] public string MaterialName { get; set; } = "";
	[Export] public Color Layer1 { get; set; } = Colors.White;
	[Export] public Color Layer2 { get; set; } = Colors.White;
	[Export] public Color Layer3 { get; set; } = Colors.White;
	[Export] public Color Layer4 { get; set; } = Colors.White;
	/// <summary>Opcional: sustituye la textura de albedo del material.</summary>
	[Export] public Texture2D AlbedoOverride { get; set; }
}
