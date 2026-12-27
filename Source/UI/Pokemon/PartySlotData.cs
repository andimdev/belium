using Belium.Pokemon;
using Belium.Pokemon.Species;
using Belium.Pokemon.Stats;
using Belium.Save.Model;
using Godot;

namespace Belium.UI.Pokemon;

/// <summary>
/// Lo que muestra el submenú de un Pokémon del equipo: une el ejemplar del guardado (<see cref="PokemonInstance"/>)
/// con su especie (<see cref="PokemonSpecies"/>) y calcula lo derivado (PS máximos, nombre, estado). Solo lectura.
/// </summary>
public sealed class PartySlotData
{
	public PokemonInstance Instance { get; }
	public PokemonSpecies Species { get; }
	public string Name { get; }
	public string GenderKey { get; }
	public int Hp { get; }
	public int MaxHp { get; }
	public bool IsFainted => !Instance.IsEgg && Hp <= 0;
	public float HpRatio => MaxHp > 0 ? Mathf.Clamp(Hp / (float)MaxHp, 0f, 1f) : 0f;
	/// <summary>Se carga la primera vez que se usa: recorriendo las cajas no hace falta.</summary>
	public Texture2D Art => _art ??= PokemonImageLibrary.GetArt(Instance.Species, Instance.Form, Instance.Gender, Instance.Shiny);
	private Texture2D _art;
	/// <summary>Claves de tipo (types.json) de la especie; se puede cambiar solo para vistas previas.</summary>
	public System.Collections.Generic.IReadOnlyList<string> Types { get; set; }

	/// <param name="hpOverride">Solo vistas previas y pruebas: PS mostrados en lugar de los del ejemplar.</param>
	public PartySlotData(PokemonInstance instance, int? hpOverride = null)
	{
		Instance = instance;
		Species = PokemonSpeciesCatalog.GetForm(instance.Species, instance.Form);
		Name = NameOf(instance);
		GenderKey = PokemonVisualData.NormalizeGender(instance.Gender);
		MaxHp = Species != null
			? PokemonStatCalculator.MaxHp(Species.BaseStats.Hp, Iv(0), Ev(0), instance.Level)
			: Mathf.Max(instance.Hp, 1);
		Hp = Mathf.Clamp(hpOverride ?? instance.Hp, 0, MaxHp);
		Types = Species?.Types ?? System.Array.Empty<string>();
	}

	/// <summary>Nombre que ve el jugador: el mote o, sin él, el de su especie y forma.</summary>
	public static string NameOf(PokemonInstance instance) => !string.IsNullOrWhiteSpace(instance.Nickname)
		? instance.Nickname
		: PokemonSpeciesCatalog.GetForm(instance.Species, instance.Form)?.DisplayName ?? instance.Species;

	/// <summary>Color de interfaz del primer tipo de la especie.</summary>
	public Color PrimaryTypeColor
	{
		get
		{
			string key = Species != null && Species.Types.Count > 0 ? Species.Types[0] : "";
			return PartyTheme.TypeColor(PokemonTypeCatalog.Get(key)?.Resource);
		}
	}

	/// <summary>Texto de la etiqueta de estado («DEBILITADO», «QUEMADO»…), o "" si está sano.</summary>
	public string StatusText
	{
		get
		{
			if (IsFainted)
				return "DEBILITADO";
			return (Instance.Status ?? "").ToLowerInvariant() switch
			{
				"brn" or "burn" or "burned" => "QUEMADO",
				"psn" or "poison" or "poisoned" => "ENVENENADO",
				"tox" or "toxic" or "badly_poisoned" => "GRAVE. ENVEN.",
				"par" or "paralysis" or "paralyzed" => "PARALIZADO",
				"slp" or "sleep" or "asleep" => "DORMIDO",
				"frz" or "freeze" or "frozen" => "CONGELADO",
				_ => "",
			};
		}
	}

	public Color StatusColor => (Instance.Status ?? "").ToLowerInvariant() switch
	{
		_ when IsFainted => new Color(0.86f, 0.13f, 0.16f),
		"brn" or "burn" or "burned" => new Color(0.95f, 0.5f, 0.12f),
		"par" or "paralysis" or "paralyzed" => new Color(0.86f, 0.7f, 0.05f),
		"slp" or "sleep" or "asleep" => new Color(0.5f, 0.5f, 0.56f),
		"frz" or "freeze" or "frozen" => new Color(0.25f, 0.7f, 0.9f),
		_ => new Color(0.6f, 0.25f, 0.75f),
	};

	private int Iv(int i) => Instance.Ivs != null && Instance.Ivs.Length > i ? Instance.Ivs[i] : 0;
	private int Ev(int i) => Instance.Evs != null && Instance.Evs.Length > i ? Instance.Evs[i] : 0;
}
