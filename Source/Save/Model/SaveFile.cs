using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace Belium.Save.Model;

/// <summary>
/// La partida activa (<c>user://Saved/partida.dat</c>). Estructura descrita en Docs/sistema_guardado.md §3.
/// Solo IDs y estado que cambia; lo fijo (especies, objetos, eventos) se lee de los datos del juego.
/// En JSON las propiedades van en snake_case (<see cref="SaveJson"/>).
/// </summary>
public sealed class SaveFile
{
	public const int CurrentFormatVersion = 1;
	/// <summary>Cajas que caben en la partida. Se empieza con <see cref="InitialBoxes"/> abiertas.</summary>
	public const int BoxCount = 32;
	public const int InitialBoxes = 16;
	/// <summary>Plazas por caja: las 6×5 que muestra el submenú (BoxLayout.SlotCount).</summary>
	public const int BoxSlots = 30;
	public const int MaxMoney = 999_999_999;

	public int FormatVersion { get; set; } = CurrentFormatVersion;
	public string GameVersion { get; set; } = "";
	public string CreatedAtUtc { get; set; } = "";
	public string UpdatedAtUtc { get; set; } = "";
	public long PlayTimeSeconds { get; set; }
	/// <summary>Uno de los 6 de <see cref="PlayableCharacters"/>; cambia con un time lapse, siempre dentro de su historia.</summary>
	public string PlayerCharacter { get; set; } = "";
	/// <summary><c>cynthia</c>, <c>belium</c> o <c>lucas_dawn</c>; fijo durante toda la partida.</summary>
	public string StoryId { get; set; } = "";
	public WorldState World { get; set; } = new();
	public CharacterState Character { get; set; } = new();
	public StoryProgress Story { get; set; } = new();
	/// <summary>Submenú de Opciones: Juego y Música. Se guardan al elegirlas, sin guardar el resto de la partida.</summary>
	public GameOptions Options { get; set; } = new();
}

public sealed class WorldState
{
	public CalendarState Calendar { get; set; } = new();
	/// <summary>Pronóstico de 7 días y frentes de todas las zonas (WeatherState.cs).</summary>
	public WeatherState Weather { get; set; } = new();
}

/// <summary>Semanas de 7 días sin meses; estaciones de 28 días (§6). El día de la semana se calcula, no se guarda.</summary>
public sealed class CalendarState
{
	public int Year { get; set; } = 1;
	public string Season { get; set; } = "spring";
	public int Day { get; set; } = 1;
	public int Minute { get; set; } = 480;
	/// <summary>
	/// Día absoluto en que empezó la historia (la nieve ya está puesta si empieza en invierno). null = aún sin fijar.
	/// </summary>
	public int? StartDay { get; set; }
}

public sealed class CharacterState
{
	public const int MaxHp = 100;

	/// <summary>8 dígitos (<see cref="TrainerIds"/>), generado al crear la partida.</summary>
	public int TrainerId { get; set; }
	/// <summary>256 bits en hex (64 caracteres en minúscula), generado al crear la partida.</summary>
	public string SecretTrainerId { get; set; } = "";
	public Location Location { get; set; } = new();
	public string HealPoint { get; set; } = "";
	public int Money { get; set; }
	/// <summary>Vida del personaje, de 0 a <see cref="MaxHp"/>.</summary>
	public int Hp { get; set; } = MaxHp;
	public List<PokemonInstance> Party { get; set; } = new();
	/// <summary>
	/// <c>uid</c> del Pokémon del equipo que sigue al jugador (Docs/integración_pokemon.md §6.1), o "" para ninguno.
	/// Si está debilitado deja de seguir, pero el uid se conserva y vuelve a seguir al curarse.
	/// </summary>
	public string Follower { get; set; } = "";
	/// <summary>
	/// Líneas evolutivas cuyos Pokémon siguen al jugador volando: el id de la primera especie de cada una (<c>pm0396</c>). Las que no
	/// están caminan. Docs/seguidor_volador.md.
	/// </summary>
	public List<string> FlyingLines { get; set; } = new();
	/// <summary>Siempre <see cref="SaveFile.BoxCount"/>; las que pasan de <see cref="UnlockedBoxes"/> aún no se pueden usar.</summary>
	public List<PcBox> Boxes { get; set; } = new();
	public int UnlockedBoxes { get; set; } = SaveFile.InitialBoxes;
	public DaycareState Daycare { get; set; } = new();
	public BagState Bag { get; set; } = new();
	public PokedexState Pokedex { get; set; } = new();
	/// <summary>Las 8 medallas de Sinnoh en su orden (<see cref="GymMedals"/>), también las que aún no tiene.</summary>
	public List<MedalState> Medals { get; set; } = new();
	/// <summary>Puntos de Prestigio. Provisional: la regla para ganarlos se define con el sistema de batallas.</summary>
	public int Prestige { get; set; }
}

/// <summary>Una medalla de gimnasio: si se tiene, cuándo se ganó, cuánto dio y con qué equipo.</summary>
public sealed class MedalState
{
	/// <summary>Id de <see cref="GymMedals"/> (<c>coal</c>, <c>forest</c>…). El nombre visible sale de ahí.</summary>
	public string Id { get; set; } = "";
	public bool Obtained { get; set; }
	/// <summary>Fecha del juego. <c>null</c> si aún no se tiene.</summary>
	public MedalDate ObtainedAt { get; set; }
	/// <summary>Puntos de Prestigio que dio.</summary>
	public int Points { get; set; }
	/// <summary>
	/// El equipo que venció al líder, tal como era ese día: es una copia, así que no cambia si luego un Pokémon evoluciona,
	/// sube de nivel o se libera.
	/// </summary>
	public List<MedalTeamMember> Team { get; set; } = new();
}

/// <summary>Un momento del calendario del juego, con los mismos campos que <see cref="CalendarState"/>.</summary>
public sealed class MedalDate
{
	public int Year { get; set; } = 1;
	public string Season { get; set; } = "";
	public int Day { get; set; } = 1;
	public int Minute { get; set; }
}

public sealed class MedalTeamMember
{
	/// <summary>El mismo <c>uid</c> que en el equipo o las cajas.</summary>
	public string Uid { get; set; } = "";
	public string Species { get; set; } = "";
	public int Form { get; set; }
	public string Nickname { get; set; } = "";
	public string Gender { get; set; } = "";
	public bool Shiny { get; set; }
	public int Level { get; set; } = 1;
}

/// <summary>
/// Dónde está el jugador. <c>position</c> es la posición de mundo en metros (x, y, z) sobre la cuadrícula de
/// 1 m de MovementGrid3D; al cargar, x/z se ajustan a la casilla y la altura se recalcula con el suelo.
/// </summary>
public sealed class Location
{
	public string MapId { get; set; } = "";
	public string ZoneId { get; set; } = "";
	public string SubregionId { get; set; } = "";
	public double[] Position { get; set; } = { 0, 0, 0 };
	public string Facing { get; set; } = "down";
}

public sealed class PcBox
{
	public string Name { get; set; } = "";
	/// <summary><see cref="SaveFile.BoxSlots"/> plazas; una vacía es <c>null</c> para que cada Pokémon conserve su sitio.</summary>
	public List<PokemonInstance> Slots { get; set; } = new();
}

public sealed class DaycareState
{
	public List<PokemonInstance> Slots { get; set; } = new();
	public bool EggReady { get; set; }
	public int Steps { get; set; }
}

public sealed class BagState
{
	public List<ItemStack> Medicine { get; set; } = new();
	public List<ItemStack> Balls { get; set; } = new();
	public List<ItemStack> KeyItems { get; set; } = new();
	public List<ItemStack> Consumables { get; set; } = new();
}

public sealed class ItemStack
{
	public string Id { get; set; } = "";
	public int Qty { get; set; }
}

public sealed class PokedexState
{
	public List<string> Seen { get; set; } = new();
	public List<string> Caught { get; set; } = new();
}

public sealed class StoryProgress
{
	public string ChapterId { get; set; } = "";
	public Dictionary<string, EventState> Events { get; set; } = new();
	public JsonObject Flags { get; set; } = new();
	public List<string> VisitedZones { get; set; } = new();
	public JsonObject Dialogues { get; set; } = new();
}

public sealed class EventState
{
	public string State { get; set; } = "";
	public string Choice { get; set; }
}
