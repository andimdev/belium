using System.Collections.Generic;

namespace Belium.Save.Model;

/// <summary>
/// Un ejemplar de Pokémon (Docs/sistema_guardado.md §4). La especie (estadísticas base, tipos, aprendizaje)
/// viene de la Pokédex; las estadísticas finales no se guardan, se calculan.
/// </summary>
public sealed class PokemonInstance
{
	public string Uid { get; set; } = "";
	/// <summary>Mismo ID que <c>Resources/Pokemon/3D/pmXXXX</c>.</summary>
	public string Species { get; set; } = "";
	public int Form { get; set; }
	public string Nickname { get; set; } = "";
	public string Gender { get; set; } = "";
	public bool Shiny { get; set; }
	public string Nature { get; set; } = "";
	public string Ability { get; set; } = "";
	/// <summary>0, 1 u oculta (2).</summary>
	public int AbilitySlot { get; set; }
	public int Level { get; set; } = 1;
	public long Exp { get; set; }
	/// <summary>PS, Ataque, Defensa, At. Esp., Def. Esp., Velocidad; 0-31.</summary>
	public int[] Ivs { get; set; } = new int[6];
	/// <summary>Mismo orden; 0-252 cada uno, 510 en total.</summary>
	public int[] Evs { get; set; } = new int[6];
	public List<MoveSlot> Moves { get; set; } = new();
	public int Hp { get; set; }
	public string Status { get; set; } = "";
	public string HeldItem { get; set; } = "";
	public int Friendship { get; set; } = 70;
	public string Ball { get; set; } = "poke_ball";
	public MetInfo Met { get; set; } = new();
	public OriginalTrainer OriginalTrainer { get; set; } = new();
	public List<string> Emblems { get; set; } = new();
	public int Markings { get; set; }
	public bool IsEgg { get; set; }
	public int EggSteps { get; set; }
	/// <summary><c>null</c> = nunca tuvo Pokérus.</summary>
	public PokerusState Pokerus { get; set; }
}

public sealed class MoveSlot
{
	public string Id { get; set; } = "";
	public int Pp { get; set; }
	public int PpUps { get; set; }
}

public sealed class MetInfo
{
	public string ZoneId { get; set; } = "";
	public int Level { get; set; }
	public int Day { get; set; }
}

/// <summary>
/// Entrenador original: solo sus IDs (en el juego se muestra el ID, no el nombre, así que un time lapse no lo
/// cambia). Necesario para intercambios con NPC.
/// </summary>
public sealed class OriginalTrainer
{
	public int TrainerId { get; set; }
	public string SecretTrainerId { get; set; } = "";
}

public sealed class PokerusState
{
	public int Strain { get; set; }
	public int DaysLeft { get; set; }
	public bool Cured { get; set; }
}
