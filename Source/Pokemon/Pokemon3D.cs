using Belium.Pokemon.Appearance;
using Godot;
using Godot.Collections;

namespace Belium.Pokemon;

/// <summary>
/// Nodo padre de un Pokémon 3D (escena <c>Resources/Pokemon/3D/pmXXXX/pmXXXX.tscn</c>, con el modelo importado
/// como hijo <c>Model</c>). Por ahora solo coordina lo visual y los datos: forma visible, variante shiny y el
/// <c>data.json</c> de al lado. Sin animación, movimiento ni colisión.
///
/// Para extenderlo (combate, overworld, IA…), hereda de esta clase y sobrescribe <see cref="OnPokemonReady"/>
/// o <see cref="OnAppearanceChanged"/>; la lógica nueva va en clases aparte, no aquí.
/// </summary>
[GlobalClass]
public partial class Pokemon3D : Node3D
{
	private bool _shiny;
	private int _formIndex;

	/// <summary>Identificador de la especie (nombre de la carpeta, p. ej. <c>pm0407</c>).</summary>
	[Export] public string SpeciesId { get; set; } = "";

	/// <summary>Ruta del JSON de datos del Pokémon. Vacío o <c>{}</c> = sin datos.</summary>
	[Export(PropertyHint.File, "*.json")] public string DataPath { get; set; } = "";

	/// <summary>
	/// Forma o variante del modelo (cada esqueleto del glb es una forma: <c>pmXXXX_00_00</c>, <c>pmXXXX_01_00</c>…).
	/// Se muestran solo las mallas de la forma elegida.
	/// </summary>
	[Export(PropertyHint.Range, "0,8,1")]
	public int FormIndex
	{
		get => _formIndex;
		set { _formIndex = value; RefreshAppearance(); }
	}

	/// <summary>Usa <see cref="ShinyPalette"/> en lugar de los colores de los materiales.</summary>
	[Export]
	public bool Shiny
	{
		get => _shiny;
		set { _shiny = value; RefreshAppearance(); }
	}

	/// <summary>Colores de capa shiny por material. Sin paleta, <see cref="Shiny"/> no cambia nada.</summary>
	[Export] public PokemonPalette ShinyPalette { get; set; }

	/// <summary>Contenido de <see cref="DataPath"/>. Nunca es null.</summary>
	public Dictionary Data { get; private set; } = new();

	private readonly PokemonFormSelector _forms = new();
	private readonly PokemonPaletteApplier _palette = new();
	private PokemonColorFit _colorFit;

	public override void _Ready()
	{
		Data = PokemonDataFile.Load(DataPath);
		RefreshAppearance();
		PokemonFlame3D.Attach(this, this);	// humo, pavesas y luz si el modelo tiene llamas
		_colorFit = PokemonColorFit.Attach(this, this);	// el cielo no le lava el color
		_colorFit?.SetVariant(SpeciesId, Shiny);
		OnPokemonReady();
	}

	/// <summary>Se llama una vez al final de <see cref="_Ready"/>, con <see cref="Data"/> ya cargado.</summary>
	protected virtual void OnPokemonReady() { }

	/// <summary>Se llama tras cambiar la forma o la variante shiny.</summary>
	protected virtual void OnAppearanceChanged() { }

	private void RefreshAppearance()
	{
		if (!IsInsideTree())
			return;
		_forms.Show(this, FormIndex);
		_palette.Apply(this, Shiny ? ShinyPalette : null);
		_colorFit?.SetVariant(SpeciesId, Shiny);
		OnAppearanceChanged();
	}
}
